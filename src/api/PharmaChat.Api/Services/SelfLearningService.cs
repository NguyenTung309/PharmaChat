using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using PharmaChat.Api.Persistence;
using PharmaChat.Domain.KnowledgeBase;
using PharmaChat.Infrastructure.Kb;
using PharmaChat.Agents.Core.Skills;
using PharmaChat.Agents.Core.Llm;
using PharmaChat.Infrastructure.Configuration;
using PharmaChat.Infrastructure.Usage;
using PharmaChat.Domain.Agents;

namespace PharmaChat.Api.Services;

public sealed class SelfLearningService
{
    private readonly AppDbContext _db;
    private readonly IHttpClientFactory _httpFactory;
    private readonly LlmOptions _llm;
    private readonly ILogger<SelfLearningService> _logger;
    private readonly IKbModuleRepository _moduleRepo;
    private readonly IRepository<KbVersion> _versionRepo;
    private readonly KbDeployService _kbDeploy;
    private readonly IAiUsageRecorder _usage;

    public SelfLearningService(
        AppDbContext db,
        IHttpClientFactory httpFactory,
        IConfiguration config,
        ILogger<SelfLearningService> logger,
        IKbModuleRepository moduleRepo,
        IRepository<KbVersion> versionRepo,
        KbDeployService kbDeploy, IAiUsageRecorder usage, AiRuntimeConfiguration? runtime = null)
    {
        _db = db;
        _httpFactory = httpFactory;
        _llm = LlmOptions.FromRuntime(runtime ?? AiRuntimeOptionsResolver.Resolve(config));
        _logger = logger;
        _moduleRepo = moduleRepo;
        _versionRepo = versionRepo;
        _kbDeploy = kbDeploy;
        _usage = usage;
    }

    public async Task<List<KbSuggestion>> AnalyzeAsync(Guid tenantId, CancellationToken ct = default)
    {
        var since = DateTimeOffset.UtcNow.AddHours(-12);
        var messages = await _db.Messages
            .Where(m => m.TenantId == tenantId && m.Direction == "in" && m.SenderType == "contact" && m.SentAt >= since)
            .Select(m => m.Content)
            .ToListAsync(ct);

        if (messages.Count < 3)
        {
            _logger.LogInformation("Not enough messages ({Count}) for analysis", messages.Count);
            return [];
        }

        var existingQuestions = await _db.KbSuggestions
            .Where(s => s.TenantId == tenantId)
            .Select(s => s.Question.ToLower())
            .ToListAsync(ct);

        var suggestions = await AnalyzeWithLlmAsync(tenantId, messages, existingQuestions, ct);

        var newSuggestions = suggestions
            .Where(s => s.Frequency >= 3 && !existingQuestions.Contains(s.Question.ToLower()))
            .ToList();

        if (newSuggestions.Count > 0)
        {
            _db.KbSuggestions.AddRange(newSuggestions);
            await _db.SaveChangesAsync(ct);
        }

        _logger.LogInformation("Created {Count} suggestions from {Messages} messages", newSuggestions.Count, messages.Count);
        return newSuggestions;
    }

    private async Task<List<KbSuggestion>> AnalyzeWithLlmAsync(
        Guid tenantId, List<string> messages, List<string> existingQuestions, CancellationToken ct)
    {
        if (!_llm.IsConfigured)
        {
            _logger.LogWarning("LLM configuration incomplete, falling back to frequency analysis");
            return FallbackFrequencyAnalysis(tenantId, messages, existingQuestions);
        }

        var messageList = string.Join("\n", messages.Select((m, i) => $"{i + 1}. {m}"));

        var prompt = $@"Ban la chuyen gia duoc pham. Phan tich cac tin nhan tu khach hang duoi day.
Nhom cac cau hoi co noi dung tuong tu. Dem tan suat.
Chi goi y them vao KB neu cau hoi xuat hien it nhat 3 lan.
Chi tra ve JSON array, khong them text khac.

Danh sach tin nhan:
{messageList}

Tra ve JSON array (toi da 10 phan tu):
[
  {{
    ""question"": ""Cau hoi mau"",
    ""suggestedAnswer"": ""Cau tra loi goi y"",
    ""frequency"": so_lan_xuat_hien,
    ""moduleCode"": ""faq""
  }}
]";

        try
        {
            var pricing = _llm;
            const string system = "Ban la chuyen gia duoc pham. Chi tra ve JSON.";
            if (LlmOptions.InputTokenBound(system, [], prompt) > pricing.MaxInputTokens)
                return FallbackFrequencyAnalysis(tenantId, messages, existingQuestions);
            var client = _httpFactory.CreateClient("openai");
            var requestBody = new
            {
                model = pricing.Model,
                messages = new[]
                {
                    new { role = "system", content = system },
                    new { role = "user", content = prompt }
                },
                temperature = 0.3,
                max_tokens = pricing.MaxOutputTokens
            };

            var start = pricing.CreateUsageStart(new AiUsageContext(tenantId, Guid.NewGuid(), "self_learning"), "api");
            var completion = await AiUsageCall.RunAsync(_usage, start, async token =>
            {
                using var response = await client.PostAsJsonAsync("chat/completions", requestBody, token);
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("Learning provider returned HTTP {StatusCode}", response.StatusCode);
                    return ((OpenAICompletion?)null, new AiUsageCompletion("failed", "unknown", ErrorCode: "provider_error"));
                }
                var body = await response.Content.ReadAsStringAsync(token);
                var result = JsonSerializer.Deserialize<OpenAICompletion>(body);
                return (result, AiUsageCall.Price(start, result?.Usage?.PromptTokens, result?.Usage?.CompletionTokens,
                    result?.Usage?.InputDetails?.CachedTokens, result?.Id));
            }, ct);
            if (completion is null) return FallbackFrequencyAnalysis(tenantId, messages, existingQuestions);
            var content = completion?.Choices?.FirstOrDefault()?.Message?.Content ?? "[]";

            content = content.Trim();
            if (content.StartsWith("```"))
            {
                content = content.Split('\n', 2).Last().TrimEnd('`').Trim();
            }

            var llmSuggestions = JsonSerializer.Deserialize<List<LlmSuggestion>>(content) ?? [];

            return llmSuggestions.Select(s => KbSuggestion.Create(
                tenantId,
                s.ModuleCode ?? "faq",
                s.Question,
                s.SuggestedAnswer,
                s.Frequency)).ToList();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception)
        {
            _logger.LogWarning("LLM analysis unavailable, falling back to frequency analysis");
            return FallbackFrequencyAnalysis(tenantId, messages, existingQuestions);
        }
    }

    private List<KbSuggestion> FallbackFrequencyAnalysis(Guid tenantId, List<string> messages, List<string> existingQuestions)
    {
        return messages
            .GroupBy(m => NormalizeQuestion(m))
            .Where(g => g.Key.Length > 5 && g.Count() >= 3 && !existingQuestions.Contains(g.Key.ToLower()))
            .OrderByDescending(g => g.Count())
            .Take(10)
            .Select(g => KbSuggestion.Create(
                tenantId,
                "faq",
                g.First(),
                $"[Can admin viet cau tra loi cho: {g.First()}]",
                g.Count()))
            .ToList();
    }

    public async Task<List<KbSuggestion>> GetSuggestionsAsync(Guid tenantId, string? status = null, CancellationToken ct = default)
    {
        var query = _db.KbSuggestions.Where(s => s.TenantId == tenantId);
        if (!string.IsNullOrEmpty(status))
            query = query.Where(s => s.Status == status);
        return await query.OrderByDescending(s => s.CreatedAt).ToListAsync(ct);
    }

    public async Task<bool> ApproveAsync(Guid suggestionId, Guid userId, CancellationToken ct = default)
    {
        // FirstOrDefaultAsync (not FindAsync) so the tenant query filter applies:
        // a suggestion from another tenant must not be visible/approvable.
        var suggestion = await _db.KbSuggestions.FirstOrDefaultAsync(s => s.Id == suggestionId, ct);
        if (suggestion is null || suggestion.Status != "pending") return false;

        suggestion.Approve(userId);
        await _db.SaveChangesAsync(ct);

        try
        {
            await CreateKbDraftFromSuggestionAsync(suggestion, userId, ct);
        }
        catch (Exception ex)
        {
            // KB draft creation must not block approval itself; log so operator can retry manually.
            _logger.LogError(ex, "Failed to create KB draft for approved suggestion {SuggestionId}", suggestion.Id);
        }

        return true;
    }

    /// <summary>
    /// Adds the approved suggestion's content to the target KB module as a new
    /// draft version, then embeds it into Qdrant. Creates the module if missing.
    /// Draft (not deployed) so admin can edit content via the normal KB screen
    /// before the vectors go live for RAG retrieval.
    /// </summary>
    private async Task CreateKbDraftFromSuggestionAsync(KbSuggestion suggestion, Guid userId, CancellationToken ct)
    {
        var module = await _moduleRepo.GetByCodeAsync(suggestion.ModuleCode);
        if (module is null)
        {
            module = KbModule.Create(suggestion.TenantId, suggestion.ModuleCode, suggestion.ModuleCode, "Tu self-learning");
            await _moduleRepo.AddAsync(module);
            await _moduleRepo.SaveChangesAsync();
        }

        var contentMd = $"## {suggestion.Question}\n\n{suggestion.SuggestedAnswer}";
        var draft = await new KbVersionWriter(_db).CreateAsync(suggestion.TenantId, module.Id, contentMd, userId, ct);

        try
        {
            await _kbDeploy.EmbedAndUpsertAsync(draft.Id, contentMd, module.Code, suggestion.TenantId, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Embed failed for suggestion draft {DraftId}; will be embedded on deploy", draft.Id);
        }

        _logger.LogInformation("Created KB draft v{Version} (module {Module}) from suggestion {SuggestionId}",
            draft.Version, module.Code, suggestion.Id);
    }

    public async Task<bool> UpdateAsync(
        Guid suggestionId,
        string question,
        string suggestedAnswer,
        string moduleCode,
        CancellationToken ct = default)
    {
        // FirstOrDefaultAsync (not FindAsync) so the tenant query filter applies.
        var suggestion = await _db.KbSuggestions.FirstOrDefaultAsync(s => s.Id == suggestionId, ct);
        if (suggestion is null || suggestion.Status != "pending") return false;
        if (string.IsNullOrWhiteSpace(question) || string.IsNullOrWhiteSpace(suggestedAnswer)) return false;

        suggestion.UpdateContent(question.Trim(), suggestedAnswer.Trim(), string.IsNullOrWhiteSpace(moduleCode) ? suggestion.ModuleCode : moduleCode.Trim());
        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> RejectAsync(Guid suggestionId, Guid userId, CancellationToken ct = default)
    {
        // FirstOrDefaultAsync (not FindAsync) so the tenant query filter applies.
        var suggestion = await _db.KbSuggestions.FirstOrDefaultAsync(s => s.Id == suggestionId, ct);
        if (suggestion is null || suggestion.Status != "pending") return false;
        suggestion.Reject(userId);
        await _db.SaveChangesAsync(ct);
        return true;
    }

    private static string NormalizeQuestion(string text)
    {
        return text.Trim().ToLowerInvariant().Replace("?", "").Replace(".", "").Replace("!", "");
    }

    private sealed class OpenAICompletion
    {
        [JsonPropertyName("id")]
        public string? Id { get; set; }
        [JsonPropertyName("usage")]
        public OpenAIUsage? Usage { get; set; }
        [JsonPropertyName("choices")]
        public List<OpenAIChoice>? Choices { get; set; }
    }

    private sealed class OpenAIUsage
    {
        [JsonPropertyName("prompt_tokens")]
        public long? PromptTokens { get; set; }
        [JsonPropertyName("completion_tokens")]
        public long? CompletionTokens { get; set; }
        [JsonPropertyName("prompt_tokens_details")]
        public OpenAIInputDetails? InputDetails { get; set; }
    }

    private sealed class OpenAIInputDetails
    {
        [JsonPropertyName("cached_tokens")]
        public long? CachedTokens { get; set; }
    }

    private sealed class OpenAIChoice
    {
        [JsonPropertyName("message")]
        public OpenAIMessage? Message { get; set; }
    }

    private sealed class OpenAIMessage
    {
        [JsonPropertyName("content")]
        public string? Content { get; set; }
    }

    private sealed class LlmSuggestion
    {
        [JsonPropertyName("question")]
        public string Question { get; set; } = "";
        [JsonPropertyName("suggestedAnswer")]
        public string SuggestedAnswer { get; set; } = "";
        [JsonPropertyName("frequency")]
        public int Frequency { get; set; }
        [JsonPropertyName("moduleCode")]
        public string? ModuleCode { get; set; }
    }
}


