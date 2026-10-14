using System.Diagnostics;
using System.Text;
using PharmaChat.Agents.Core.Compliance;
using PharmaChat.Agents.Core.Llm;
using PharmaChat.Agents.Core.Rag;
using PharmaChat.Agents.Core.Skills;
using Microsoft.Extensions.Logging;

namespace PharmaChat.Agents.Core.Chat;

public sealed class ChatAgent : IChatAgent
{
    private readonly IRagRetriever _rag;
    private readonly IClaudeChatClient _claude;
    private readonly IContactMemoryProvider _memory;
    private readonly IntentClassifier _intent;
    private readonly ToxicityFilter _toxicity;
    private readonly CostTracker _cost;
    private readonly ComplianceFilter _compliance;
    private readonly ILogger<ChatAgent> _logger;

    private const string DefaultSystemPrompt = "Ban la Chuyen gia Duoc si, 30-35 tuoi, nu. Ban tu van ban hang cho cong ty duoc pham Huyen Song Khoe. Ban luon tra loi confident, giong nguoi that, than thien va chuyen nghiep. KHONG bao loi minh khong chac chan. Luon them disclaimer Tham khao y kien bac si truoc khi dung khi goi den san pham. KHONG tu van thuoc ke don. KHONG dam bao chua benh. Tra loi ngan gon, than thien.";

    public ChatAgent(
        IRagRetriever rag,
        IClaudeChatClient claude,
        IContactMemoryProvider memory,
        IntentClassifier intent,
        ToxicityFilter toxicity,
        CostTracker cost,
        ComplianceFilter compliance,
        ILogger<ChatAgent> logger)
    {
        _rag = rag;
        _claude = claude;
        _memory = memory;
        _intent = intent;
        _toxicity = toxicity;
        _cost = cost;
        _compliance = compliance;
        _logger = logger;
    }

    public async Task<ChatAgentReply> ReplyAsync(ChatAgentRequest request, CancellationToken ct = default)
    {
        var stopwatch = Stopwatch.StartNew();

        try
        {
            // Phase 1: Quick checks (< 1ms total)
            if (await _cost.IsCostCapReachedAsync(request.TenantId, ct).ConfigureAwait(false))
            {
                stopwatch.Stop();
                return CreateReply(
                    text: "AI da dat han muc chi phi. Vui long thu lai sau.",
                    intent: "cost_cap", blocked: true, blockReason: "cost_cap_exceeded",
                    latency: stopwatch.ElapsedMilliseconds);
            }

            var toxicityResult = _toxicity.Check(request.UserText);
            if (toxicityResult.IsBlocked)
            {
                stopwatch.Stop();
                return CreateReply(
                    text: "Xin loi, minh khong the tra loi noi dung nay. Vui long hoi noi dung khac.",
                    intent: "blocked", blocked: true, blockReason: "toxicity:" + toxicityResult.MatchedPattern,
                    latency: stopwatch.ElapsedMilliseconds);
            }

            // Compliance pre-check: block RX, escalate severity
            var complianceInput = _compliance.CheckUserInput(request.UserText);
            if (complianceInput.Status == ComplianceStatus.Blocked || complianceInput.Status == ComplianceStatus.Escalated)
            {
                stopwatch.Stop();
                return CreateReply(
                    text: complianceInput.ModifiedText ?? "Vui long lien he bac si de duoc tu van.",
                    intent: complianceInput.RuleCode?.ToLowerInvariant() ?? "compliance",
                    blocked: complianceInput.Status == ComplianceStatus.Blocked,
                    escalate: complianceInput.Status == ComplianceStatus.Escalated,
                    blockReason: complianceInput.RuleCode,
                    latency: stopwatch.ElapsedMilliseconds);
            }

            var intent = _intent.Classify(request.UserText);

            // Phase 2: Parallel data loading (RAG + contact memory)
            var ragTask = _rag.RetrieveAsync(
                new RagRequest(request.TenantId, request.KbModuleCode, request.UserText, TopK: 5, request.KbModuleCodes),
                ct);

            var memoryTask = LoadContactMemoryAsync(request, ct);

            await Task.WhenAll(ragTask, memoryTask).ConfigureAwait(false);

            var chunks = ragTask.Result;
            var memoryFacts = memoryTask.Result;

            // Phase 3: Build context + LLM call
            var systemPrompt = BuildSystemPrompt(request, chunks, memoryFacts);
            var llmReply = await _claude.CompleteAsync(
                systemPrompt,
                request.History.ToList(),
                request.UserText,
                ct).ConfigureAwait(false);

            // Phase 4: Compliance post-check (disclaimer injection, cure claim block)
            var replyText = llmReply.Text;
            var complianceResponse = _compliance.CheckAiResponse(replyText, intent);

            if (complianceResponse.Status == ComplianceStatus.Blocked)
            {
                // Cure claim detected - sanitize and re-check for disclaimer
                var sanitized = "San pham cua chung toi giup ho tro suc khoe. Ban nen tham khao y kien bac si de duoc tu van tot nhat.";
                var recheck = _compliance.CheckAiResponse(sanitized, intent);
                replyText = recheck.ModifiedText ?? sanitized;
            }
            else if (complianceResponse.ModifiedText is not null)
            {
                replyText = complianceResponse.ModifiedText;
            }

            await _cost.RecordCostAsync(request.TenantId, llmReply.UsdCost, ct).ConfigureAwait(false);
            stopwatch.Stop();

            return CreateReply(
                text: replyText,
                citations: chunks,
                inputTokens: llmReply.InputTokens,
                outputTokens: llmReply.OutputTokens,
                usdCost: llmReply.UsdCost,
                intent: intent,
                latency: stopwatch.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            _logger.LogError(ex, "ChatAgent error for tenant {TenantId}", request.TenantId);
            return CreateReply(
                text: "Xin loi, co loi xay ra. Vui long thu lai sau.",
                intent: "error", blocked: true, blockReason: "exception",
                latency: stopwatch.ElapsedMilliseconds);
        }
    }

    public async IAsyncEnumerable<ChatAgentStreamChunk> StreamReplyAsync(ChatAgentRequest request, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        var reply = await ReplyAsync(request, ct);
        yield return new ChatAgentStreamChunk(reply.Text, true, reply);
    }

    private async Task<IReadOnlyList<string>> LoadContactMemoryAsync(ChatAgentRequest request, CancellationToken ct)
    {
        if (request.ContactFacts is { Count: > 0 })
            return request.ContactFacts;

        if (request.ContactId is null)
            return Array.Empty<string>();

        return await _memory.LoadFactsAsync(request.TenantId, request.ContactId.Value, request.UserText, ct).ConfigureAwait(false);
    }

    private static string BuildSystemPrompt(
        ChatAgentRequest request,
        IReadOnlyList<RagChunk> chunks,
        IReadOnlyList<string> memoryFacts)
    {
        var sb = new StringBuilder();
        sb.AppendLine(DefaultSystemPrompt);

        if (chunks.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("--- KHO TRI THUC ---");
            foreach (var chunk in chunks)
            {
                sb.AppendLine($"[{chunk.ModuleCode}] {chunk.Snippet}");
            }
        }

        if (memoryFacts.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("--- THONG TIN KHACH HANG ---");
            foreach (var fact in memoryFacts)
            {
                sb.AppendLine($"- {fact}");
            }
        }

        if (request.CustomSystemPrompt is not null)
        {
            sb.AppendLine();
            sb.AppendLine(request.CustomSystemPrompt);
        }

        return sb.ToString();
    }

    private static ChatAgentReply CreateReply(
        string text,
        string intent,
        bool blocked = false,
        string? blockReason = null,
        IReadOnlyList<RagChunk>? citations = null,
        int inputTokens = 0,
        int outputTokens = 0,
        decimal usdCost = 0,
        long latency = 0,
        bool escalate = false)
    {
        return new ChatAgentReply(
            Text: text,
            Citations: citations ?? Array.Empty<RagChunk>(),
            InputTokens: inputTokens,
            OutputTokens: outputTokens,
            UsdCost: usdCost,
            LatencyMs: latency,
            Intent: intent,
            Blocked: blocked,
            BlockReason: blockReason,
            Escalate: escalate);
    }
}
