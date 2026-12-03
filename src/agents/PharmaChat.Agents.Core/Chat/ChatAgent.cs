using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Text;
using System.Text.Json;
using PharmaChat.Agents.Core.Compliance;
using PharmaChat.Agents.Core.Llm;
using PharmaChat.Agents.Core.Rag;
using PharmaChat.Agents.Core.Skills;
using Microsoft.Extensions.Logging;
using PharmaChat.Domain.Agents;
using PharmaChat.Infrastructure.Usage;

namespace PharmaChat.Agents.Core.Chat;

public sealed class ChatAgent : IChatAgent
{
    private static readonly Meter Metrics = new("PharmaChat.Agent");
    private static readonly Histogram<double> StageDuration = Metrics.CreateHistogram<double>("pharmachat.agent.duration", "ms");
    private readonly IRagRetriever _rag;
    private readonly IClaudeChatClient _claude;
    private readonly IContactMemoryProvider _memory;
    private readonly IntentClassifier _intent;
    private readonly ToxicityFilter _toxicity;
    private readonly CostTracker _cost;
    private readonly ComplianceFilter _compliance;
    private readonly ILogger<ChatAgent> _logger;
    private readonly LlmOptions _llmOptions;

    private const string CustomerWaitText = "Để Huyền kiểm tra lại thông tin này cho anh/chị nhé.";
    private const string DefaultSystemPrompt = "Bạn đại diện Dược sĩ Huyền tư vấn bán hàng của Huyền Sống Khỏe, xưng Huyền, giọng thân thiện, ngắn gọn, chuyên nghiệp. Không bịa tuổi, bằng cấp, việc đã kiểm tra hồ sơ hoặc dữ kiện. Chỉ dùng nguồn tri thức được cung cấp cho sản phẩm, giá và tồn kho; không lấy thông tin khách tự nói hoặc suy đoán làm dữ kiện đã kiểm chứng. Nếu cần kiểm tra nguồn, nói: Để Huyền kiểm tra lại thông tin này cho anh/chị nhé. Tiếp tục phần đã biết, hỏi ngắn gọn để hiểu nhu cầu; không nói chưa đủ thông tin, AI lỗi hoặc hết budget. Không tư vấn thuốc kê đơn, không cam kết chữa khỏi, hướng dẫn gặp bác sĩ khi có triệu chứng nghiêm trọng. Thêm lưu ý tham khảo ý kiến bác sĩ trước khi dùng khi giới thiệu sản phẩm.";

    public ChatAgent(
        IRagRetriever rag,
        IClaudeChatClient claude,
        IContactMemoryProvider memory,
        IntentClassifier intent,
        ToxicityFilter toxicity,
        CostTracker cost,
        ComplianceFilter compliance,
        ILogger<ChatAgent> logger, LlmOptions? llmOptions = null)
    {
        _rag = rag;
        _claude = claude;
        _memory = memory;
        _intent = intent;
        _toxicity = toxicity;
        _cost = cost;
        _compliance = compliance;
        _logger = logger;
        _llmOptions = llmOptions ?? new LlmOptions();
    }

    public async Task<ChatAgentReply> ReplyAsync(ChatAgentRequest request, CancellationToken ct = default)
    {
        var stopwatch = Stopwatch.StartNew();

        try
        {
            // Phase 1: Quick checks (< 1ms total)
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

            if (!_llmOptions.IsConfigured)
                return CreateReply(CustomerWaitText, "configuration", blocked: true, blockReason: "configuration_incomplete",
                    escalate: true, latency: stopwatch.ElapsedMilliseconds);

            if (await _cost.IsCostCapReachedAsync(request.TenantId, ct).ConfigureAwait(false))
                return CreateReply(CustomerWaitText, "cost_cap", blocked: true, blockReason: "cost_cap_exceeded",
                    latency: stopwatch.ElapsedMilliseconds);

            var intent = _intent.Classify(request.UserText);

            // Phase 2: Parallel data loading (RAG + contact memory)
            var ragTask = RetrieveWithMetricsAsync(
                new RagRequest(request.TenantId, request.KbModuleCode, request.UserText, TopK: 5, request.KbModuleCodes, UsageContext: new AiUsageContext(request.TenantId, request.JobId ?? request.MessageId ?? Guid.NewGuid(), "rag_query", request.ConversationId, request.MessageId, request.JobId, AttemptNumber: request.AttemptNumber)),
                ct);

            var memoryTask = LoadContactMemoryAsync(request, ct);

            await Task.WhenAll(ragTask, memoryTask).ConfigureAwait(false);

            var chunks = new RagResult(ragTask.Result.Status, ragTask.Result.Select((c, i) => c with { EvidenceRef = "rag:" + i }));
            var memoryFacts = memoryTask.Result;
            if (chunks.Status == "unavailable" || chunks.Count == 0 && intent is "product_inquiry" or "price_inquiry")
                return CreateReply(CustomerWaitText, intent, blocked: true, blockReason: "no_evidence", escalate: true);

            // Phase 3: Build context + LLM call
            var systemPrompt = BuildSystemPrompt(request, chunks, memoryFacts);
            if (LlmOptions.InputTokenBound(systemPrompt, request.History, request.UserText) > _llmOptions.MaxInputTokens)
                return CreateReply("Huyền đang kiểm tra lại thông tin để tư vấn mình nhé.", "input_limit", blocked: true, blockReason: "input_limit");
            var llmTimer = Stopwatch.StartNew();
            var llmReply = await _claude.CompleteAsync(
                new AiUsageContext(request.TenantId, request.JobId ?? request.MessageId ?? Guid.NewGuid(), "sales_chat",
                    request.ConversationId, request.MessageId, request.JobId, AttemptNumber: request.AttemptNumber),
                systemPrompt,
                request.History.ToList(),
                request.UserText,
                ct).ConfigureAwait(false);
            StageDuration.Record(llmTimer.Elapsed.TotalMilliseconds, new KeyValuePair<string, object?>("stage", "llm"));

            // Phase 4: Compliance post-check (disclaimer injection, cure claim block)
            string replyText;
            SalesAction? salesAction;
            try { (replyText, salesAction) = SalesEnvelope.Parse(llmReply.Text, request, chunks); }
            catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException or KeyNotFoundException or FormatException or OverflowException)
            {
                return CreateReply(CustomerWaitText, intent, blocked: true, blockReason: "invalid_sales_action", escalate: true,
                    citations: chunks, inputTokens: llmReply.InputTokens, outputTokens: llmReply.OutputTokens, usdCost: llmReply.UsdCost);
            }
            if (salesAction is null && SalesEnvelope.HasUnsupportedSuccessClaim(replyText))
                return CreateReply(CustomerWaitText, intent, blocked: true, blockReason: "unsupported_commerce_claim", escalate: true,
                    citations: chunks, inputTokens: llmReply.InputTokens, outputTokens: llmReply.OutputTokens, usdCost: llmReply.UsdCost);
            if (string.IsNullOrWhiteSpace(replyText)) return CreateReply(CustomerWaitText, "error", blocked: true, blockReason: "exception");
            var normalizedReply = VietnameseNormalizer.Normalize(replyText);
            if (new[] { "chua du thong tin", "khong du thong tin", "ai loi", "het budget", "han muc chi phi" }
                .Any(normalizedReply.Contains))
                return CreateReply(CustomerWaitText, intent, blocked: true, blockReason: "no_evidence",
                    citations: chunks, inputTokens: llmReply.InputTokens, outputTokens: llmReply.OutputTokens,
                    usdCost: llmReply.UsdCost, latency: stopwatch.ElapsedMilliseconds);
            var complianceResponse = _compliance.CheckAiResponse(replyText, intent);

            if (complianceResponse.Status == ComplianceStatus.Blocked)
            {
                salesAction = null;
                // Cure claim detected - sanitize and re-check for disclaimer
                var sanitized = "San pham cua chung toi giup ho tro suc khoe. Ban nen tham khao y kien bac si de duoc tu van tot nhat.";
                var recheck = _compliance.CheckAiResponse(sanitized, intent);
                replyText = recheck.ModifiedText ?? sanitized;
            }
            else if (complianceResponse.ModifiedText is not null)
            {
                replyText = complianceResponse.ModifiedText;
            }

            stopwatch.Stop();

            var result = CreateReply(
                text: replyText,
                citations: chunks,
                inputTokens: llmReply.InputTokens,
                outputTokens: llmReply.OutputTokens,
                usdCost: llmReply.UsdCost,
                intent: intent,
                latency: stopwatch.ElapsedMilliseconds);
            if (salesAction?.Kind == SalesActionKind.Escalate)
                return result with { Text = CustomerWaitText, Escalate = true, BlockReason = "sales_escalated" };
            return result with { SalesAction = salesAction };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (AiBudgetExceededException)
        {
            return CreateReply(CustomerWaitText, "cost_cap", blocked: true, blockReason: "cost_cap_exceeded");
        }
        catch (Exception)
        {
            stopwatch.Stop();
            _logger.LogWarning("ChatAgent unavailable for tenant {TenantId}", request.TenantId);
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

    private async Task<RagResult> RetrieveWithMetricsAsync(RagRequest request, CancellationToken ct)
    {
        var timer = Stopwatch.StartNew();
        try { return await _rag.RetrieveAsync(request, ct).ConfigureAwait(false); }
        finally { StageDuration.Record(timer.Elapsed.TotalMilliseconds, new KeyValuePair<string, object?>("stage", "rag")); }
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
        sb.AppendLine("Return exactly one JSON object with text and optional salesAction. No markdown, extra fields or multiple actions. salesAction fields: kind (UpdateCart/RequestCheckout/ReportPayment/Escalate), sourceMessageId, expectedCartRevision, customer {recipientName,phone,address}, items [{productCode,quantity,evidenceRef}], optional orderCode. Quantity is absolute. Use only current evidenceRef values. Never emit price, amount, bank, tenant or conversation authority. Missing/null customer fields preserve known values. No orders or payment success claims. For ordinary consultation use salesAction:null.");
        sb.AppendLine("For a clear customer statement that they already transferred/paid, use ReportPayment with empty customer/items and sourceMessageId of this inbound. Echo orderCode only if explicitly in the customer's message; otherwise omit it. ReportPayment does not mutate or require a cart (expectedCartRevision may be 0). Negative/future/conditional statements and questions are not reports. The server resolves the order and records only the customer's claim, never bank verification. For repeat payment instructions use RequestCheckout with no cart mutations; QR may be unavailable.");
        if (request.Cart is not null)
        {
            sb.AppendLine("SERVER AUTHORIZED CART: " + JsonSerializer.Serialize(request.Cart));
            sb.AppendLine("CURRENT SOURCE MESSAGE: " + request.MessageId);
            sb.AppendLine("Preserve known recipient data; ask only missing fields. Use the cart revision as expectedCartRevision. Customer statements are not product evidence.");
            sb.AppendLine("For an explicit checkout request or agreement to the current server quote use RequestCheckout. Echo QuoteRevision and QuoteFingerprint as quoteRevision and quoteFingerprint when present. The server renders quotes and validates consent; never invent totals or promise an order/payment. A payment question is not agreement.");
        }

        if (chunks.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("--- KHO TRI THUC ---");
            foreach (var chunk in chunks)
            {
                sb.AppendLine($"[{chunk.EvidenceRef}; {chunk.ModuleCode}] {chunk.Snippet}");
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
        if (blockReason is "cost_cap_exceeded" or "input_limit" or "exception" or "no_evidence")
        { text = CustomerWaitText; escalate = true; }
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
