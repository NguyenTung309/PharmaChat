using System.Text.Json.Serialization;

namespace PharmaChat.Infrastructure.Configuration;

public sealed class AiProviderConfiguration
{
    public string Provider { get; init; } = "";
    public string Model { get; init; } = "";
    [JsonIgnore] public string BaseUrl { get; init; } = "";
    [JsonIgnore] public string ApiKey { get; init; } = "";
    public int Dimension { get; init; }
    public int MaxInputTokens { get; init; } = 32768;
    public int MaxOutputTokens { get; init; } = 2048;
    public decimal? InputCostPerToken { get; init; }
    public decimal? OutputCostPerToken { get; init; }
    public decimal? CachedInputCostPerToken { get; init; }
    public bool UsesSharedKey { get; init; }
    public IReadOnlyList<string> Errors { get; init; } = [];
    public bool IsReady => Errors.Count == 0;
    public bool KeyConfigured => !string.IsNullOrWhiteSpace(ApiKey);
    public override string ToString() => $"{Provider}/{Model}";
}

public sealed class AiRuntimeConfiguration
{
    public AiProviderConfiguration Llm { get; init; } = new();
    public IReadOnlyDictionary<string, AiProviderConfiguration> EmbeddingProfiles { get; init; }
        = new Dictionary<string, AiProviderConfiguration>();
    public string? CandidateProfileId { get; init; }
    public string ConfigRevision { get; init; } = "";
    public string PricingRevision { get; init; } = "";
    public decimal MonthlyCapUsd { get; init; } = 200m;
    public decimal AlertThreshold { get; init; } = .8m;
    public IReadOnlyDictionary<string, decimal> TenantCaps { get; init; } = new Dictionary<string, decimal>();
    public IReadOnlyList<string> Errors { get; init; } = [];
    public bool IsReady => Errors.Count == 0 && Llm.IsReady && EmbeddingProfiles.Values.All(p => p.IsReady);
    public string BudgetScope => "llm";
}

// Explicit allowlist: never serialize credential-bearing configuration as a status DTO.
public sealed record AiProviderStatus(string Provider, string Model, bool KeyConfigured,
    string CredentialSource, int? Dimension, decimal? InputCostPerToken,
    decimal? OutputCostPerToken, int? MaxInputTokens, int? MaxOutputTokens,
    string Status, IReadOnlyList<string> Errors, decimal? CachedInputCostPerToken = null, string? VectorRevision = null);

public sealed record AiRuntimeStatus(string Status, string ConfigRevision, string PricingRevision,
    AiProviderStatus Llm, IReadOnlyDictionary<string, AiProviderStatus> EmbeddingProfiles,
    string? CandidateProfileId, IReadOnlyList<string> Errors)
{
    public static AiRuntimeStatus From(AiRuntimeConfiguration config) => new(
        config.IsReady ? "ready" : "incomplete", config.ConfigRevision, config.PricingRevision,
        Map(config.Llm, false), config.EmbeddingProfiles.ToDictionary(p => p.Key, p => Map(p.Value, true)),
        config.CandidateProfileId, config.Errors);

    private static AiProviderStatus Map(AiProviderConfiguration provider, bool embedding) => new(
        provider.Provider, provider.Model, provider.KeyConfigured,
        !provider.KeyConfigured ? "missing" : provider.UsesSharedKey ? "llm_shared" : "dedicated",
        embedding ? provider.Dimension : null, provider.InputCostPerToken,
        embedding ? null : provider.OutputCostPerToken,
        embedding ? null : provider.MaxInputTokens, embedding ? null : provider.MaxOutputTokens,
        provider.IsReady ? "ready" : "incomplete", provider.Errors, embedding ? null : provider.CachedInputCostPerToken,
        embedding ? Rag.EmbeddingIdentity.Fingerprint(provider) : null);
}
