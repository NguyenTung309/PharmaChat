namespace PharmaChat.Agents.Core.Llm;

public sealed class LlmOptions
{
    public const string SectionName = "Llm";

    public string Provider { get; set; } = "vilao";
    public string Model { get; set; } = "occ/claude-fable-5-1";
    public string ApiKey { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = "https://api.vilao.ai/v1";

    /// <summary>USD charged per input token.</summary>
    public decimal InputCostPerToken { get; set; } = 0.0000105m;

    /// <summary>USD charged per output token.</summary>
    public decimal OutputCostPerToken { get; set; } = 0.0000525m;

    public int MaxInputTokens { get; set; } = 32768;
    public int MaxOutputTokens { get; set; } = 2048;
    public bool IsConfigured { get; init; } = true;
    public string ConfigRevision { get; init; } = "";
    public string PricingRevision { get; init; } = "";
    public decimal? CachedInputCostPerToken { get; init; }

    public static LlmOptions FromRuntime(PharmaChat.Infrastructure.Configuration.AiRuntimeConfiguration runtime) => new()
    {
        Provider = runtime.Llm.Provider, Model = runtime.Llm.Model, ApiKey = runtime.Llm.ApiKey,
        BaseUrl = runtime.Llm.BaseUrl, InputCostPerToken = runtime.Llm.InputCostPerToken ?? 0,
        OutputCostPerToken = runtime.Llm.OutputCostPerToken ?? 0,
        MaxInputTokens = runtime.Llm.MaxInputTokens, MaxOutputTokens = runtime.Llm.MaxOutputTokens,
        IsConfigured = runtime.Llm.IsReady && runtime.Errors.Count == 0,
        ConfigRevision = runtime.ConfigRevision, PricingRevision = runtime.PricingRevision,
        CachedInputCostPerToken = runtime.Llm.CachedInputCostPerToken
    };

    public PharmaChat.Infrastructure.Usage.AiUsageStart CreateUsageStart(PharmaChat.Domain.Agents.AiUsageContext context, string host)
    {
        var attempt = Guid.NewGuid();
        return new(context, attempt, context.AttemptNumber, "llm", Provider, Model, host, ConfigRevision, PricingRevision,
            InputCostPerToken, OutputCostPerToken, CachedInputCostPerToken, attempt.ToString("N"), MaximumRequestUsd);
    }

    public decimal MaximumRequestUsd
    {
        get
        {
            if (MaxInputTokens <= 0 || MaxOutputTokens <= 0 || InputCostPerToken < 0 || OutputCostPerToken < 0)
                throw new InvalidOperationException("Invalid LLM token limits or prices.");
            var maximum = MaxInputTokens * InputCostPerToken + MaxOutputTokens * OutputCostPerToken;
            if (maximum <= 0) throw new InvalidOperationException("Configure LLM token prices before enabling calls.");
            return decimal.Ceiling(maximum * 100_000_000m) / 100_000_000m;
        }
    }

    // UTF-8 bytes conservatively bound text tokens; allow for message framing as well.
    public static long InputTokenBound(string system, IReadOnlyList<Chat.ChatTurn> history, string user)
        => (long)System.Text.Encoding.UTF8.GetByteCount(system) + System.Text.Encoding.UTF8.GetByteCount(user)
            + history.Sum(turn => (long)System.Text.Encoding.UTF8.GetByteCount(turn.Content) + 32) + 64;
}
