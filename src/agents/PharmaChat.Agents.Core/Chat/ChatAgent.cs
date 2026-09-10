using System.Diagnostics;
using PharmaChat.Agents.Core.Llm;
using PharmaChat.Agents.Core.Rag;
using PharmaChat.Agents.Core.Skills;
using Microsoft.Extensions.Logging;

namespace PharmaChat.Agents.Core.Chat;

public sealed class ChatAgent : IChatAgent
{
    private readonly IRagRetriever _rag;
    private readonly IClaudeChatClient _claude;
    private readonly IntentClassifier _intent;
    private readonly ToxicityFilter _toxicity;
    private readonly CostTracker _cost;
    private readonly ILogger<ChatAgent> _logger;

    private const string DefaultSystemPrompt = @"Ban la Chuyen gia Duoc si, 30-35 tuoi, nu. Ban tu van ban hang cho cong ty duoc pham Huyen Song Khoe. Ban luon tra loi confident, giong nguoi that, than thien va chuyen nghiep. KHONG bao loi minh khong chac chan. Luon them disclaimer Tham khao y kien bac si truoc khi dung khi goi den san pham. KHONG tu van thuoc ke don. KHONG dam bao chua benh. Tra loi ngan gon, than thien.";

    private const string ComplianceDisclaimer = "\n\nLuu y: Tham khao y kien bac si truoc khi dung.";

    public ChatAgent(
        IRagRetriever rag,
        IClaudeChatClient claude,
        IntentClassifier intent,
        ToxicityFilter toxicity,
        CostTracker cost,
        ILogger<ChatAgent> logger)
    {
        _rag = rag;
        _claude = claude;
        _intent = intent;
        _toxicity = toxicity;
        _cost = cost;
        _logger = logger;
    }

    public async Task<ChatAgentReply> ReplyAsync(ChatAgentRequest request, CancellationToken ct = default)
    {
        var stopwatch = Stopwatch.StartNew();

        try
        {
            if (_cost.IsCostCapReached(request.TenantId))
            {
                stopwatch.Stop();
                return CreateReply(
                    text: @"AI da dat han muc chi phi. Vui long thu lai sau.",
                    intent: "cost_cap", blocked: true, blockReason: "cost_cap_exceeded",
                    latency: stopwatch.ElapsedMilliseconds);
            }

            var toxicityResult = _toxicity.Check(request.UserText);
            if (toxicityResult.IsBlocked)
            {
                stopwatch.Stop();
                return CreateReply(
                    text: @"Xin loi, minh khong the tra loi noi dung nay. Vui long hoi noi dung khac.",
                    intent: "blocked", blocked: true, blockReason: $"toxicity:{toxicityResult.MatchedPattern}",
                    latency: stopwatch.ElapsedMilliseconds);
            }

            var intent = _intent.Classify(request.UserText);

            var chunks = await _rag.RetrieveAsync(
                new RagRequest(request.TenantId, request.KbModuleCode, request.UserText, TopK: 5, request.KbModuleCodes),
                ct).ConfigureAwait(false);

            var contextBuilder = new System.Text.StringBuilder();
            contextBuilder.AppendLine(DefaultSystemPrompt);

            if (chunks.Count > 0)
            {
                contextBuilder.AppendLine();
                contextBuilder.AppendLine("--- KHO TRI THUC ---");
                foreach (var chunk in chunks)
                {
                    contextBuilder.AppendLine($"[{chunk.ModuleCode}] {chunk.Snippet}");
                }
            }

            if (request.ContactFacts is { Count: > 0 })
            {
                contextBuilder.AppendLine();
                contextBuilder.AppendLine("--- THONG TIN KHACH HANG ---");
                foreach (var fact in request.ContactFacts)
                {
                    contextBuilder.AppendLine($"- {fact}");
                }
            }

            if (request.CustomSystemPrompt is not null)
            {
                contextBuilder.AppendLine();
                contextBuilder.AppendLine(request.CustomSystemPrompt);
            }

            var llmReply = await _claude.CompleteAsync(
                contextBuilder.ToString(),
                request.History.ToList(),
                request.UserText,
                ct).ConfigureAwait(false);

            var replyText = llmReply.Text;
            var needsDisclaimer = !replyText.Contains("Tham khao y kien bac si") &&
                                  (intent == "product_inquiry" || intent == "price_inquiry" || intent == "symptom");

            if (needsDisclaimer)
            {
                replyText += ComplianceDisclaimer;
            }

            _cost.RecordCost(request.TenantId, llmReply.UsdCost);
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
                text: @"Xin loi, co loi xay ra. Vui long thu lai sau.",
                intent: "error", blocked: true, blockReason: "exception",
                latency: stopwatch.ElapsedMilliseconds);
        }
    }

    public async IAsyncEnumerable<ChatAgentStreamChunk> StreamReplyAsync(ChatAgentRequest request, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        var reply = await ReplyAsync(request, ct);
        yield return new ChatAgentStreamChunk(reply.Text, true, reply);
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
        long latency = 0)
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
            BlockReason: blockReason);
    }
}
