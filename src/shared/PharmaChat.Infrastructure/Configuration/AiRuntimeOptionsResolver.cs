using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace PharmaChat.Infrastructure.Configuration;

public static class AiRuntimeOptionsResolver
{
    public static void ApplyEnvironmentAliases()
    {
        var aliases = new Dictionary<string, string>
        {
            ["LLM_PROVIDER"] = "Llm__Provider", ["LLM_MODEL"] = "Llm__Model",
            ["LLM_API_KEY"] = "Llm__ApiKey", ["LLM_BASE_URL"] = "Llm__BaseUrl",
            ["LLM_INPUT_COST_PER_TOKEN"] = "Llm__InputCostPerToken",
            ["LLM_OUTPUT_COST_PER_TOKEN"] = "Llm__OutputCostPerToken",
            ["LLM_CACHED_INPUT_COST_PER_TOKEN"] = "Llm__CachedInputCostPerToken",
            ["LLM_MAX_INPUT_TOKENS"] = "Llm__MaxInputTokens", ["LLM_MAX_OUTPUT_TOKENS"] = "Llm__MaxOutputTokens",
            ["EMBEDDING_PROVIDER"] = "Embedding__Provider", ["EMBEDDING_MODEL"] = "Embedding__Model",
            ["EMBEDDING_API_KEY"] = "Embedding__ApiKey", ["EMBEDDING_BASE_URL"] = "Embedding__BaseUrl",
            ["EMBEDDING_DIMENSION"] = "Embedding__Dimension",
            ["EMBEDDING_INPUT_COST_PER_TOKEN"] = "Embedding__InputCostPerToken"
        };
        foreach (var (alias, canonical) in aliases)
            if (Environment.GetEnvironmentVariable(canonical) is null && Environment.GetEnvironmentVariable(alias) is { } value)
                Environment.SetEnvironmentVariable(canonical, value);
    }

    public static AiRuntimeConfiguration Resolve(IConfiguration configuration)
    {
        var localTest = configuration["Environment"] == "Test"
            || configuration["ASPNETCORE_ENVIRONMENT"] == "Test";
        var llm = ReadProvider(configuration.GetSection("Llm"), false, localTest);
        var profiles = new SortedDictionary<string, AiProviderConfiguration>(StringComparer.Ordinal)
        {
            ["initial"] = ReadProvider(configuration.GetSection("Embedding"), true, localTest, llm)
        };
        foreach (var profile in configuration.GetSection("Embedding:Profiles").GetChildren())
            profiles[profile.Key] = ReadProvider(profile, true, localTest, llm);
        var errors = new List<string>();
        var candidate = configuration["Embedding:CandidateProfileId"]?.Trim();
        if (!string.IsNullOrEmpty(candidate) && !profiles.ContainsKey(candidate)) errors.Add("candidate_profile_missing");
        var cap = Money(configuration["CostTracker:MonthlyCapUsd"], 200m, errors, "invalid_budget_cap");
        var threshold = Money(configuration["CostTracker:AlertThreshold"], .8m, errors, "invalid_alert_threshold");
        if (threshold > 1) errors.Add("invalid_alert_threshold");
        var caps = new SortedDictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var entry in configuration.GetSection("CostTracker:TenantCaps").GetChildren())
        {
            if (!Guid.TryParse(entry.Key, out var tenant)) { errors.Add("invalid_tenant_cap"); continue; }
            caps[tenant.ToString()] = Money(entry.Value, 0m, errors, "invalid_tenant_cap");
        }
        if (errors.Any(e => e.StartsWith("invalid_", StringComparison.Ordinal)))
        {
            cap = 0;
            foreach (var tenant in caps.Keys.ToArray()) caps[tenant] = 0;
        }
        var configRevision = Hash(new
        {
            llm = Identity(llm), profiles = profiles.Select(p => new { id = p.Key, identity = Identity(p.Value) }),
            candidate, cap, threshold, caps, errors
        });
        var pricingRevision = Hash(new
        {
            llm.InputCostPerToken, llm.OutputCostPerToken, llm.CachedInputCostPerToken,
            profiles = profiles.Select(p => new { id = p.Key, p.Value.InputCostPerToken })
        });
        return new AiRuntimeConfiguration
        {
            Llm = llm, EmbeddingProfiles = profiles, CandidateProfileId = string.IsNullOrEmpty(candidate) ? null : candidate,
            ConfigRevision = configRevision, PricingRevision = pricingRevision,
            MonthlyCapUsd = cap, AlertThreshold = threshold, TenantCaps = caps, Errors = errors.Distinct().ToArray()
        };
    }

    private static AiProviderConfiguration ReadProvider(IConfiguration section, bool embedding, bool localTest,
        AiProviderConfiguration? llm = null)
    {
        var errors = new List<string>();
        var provider = section["Provider"]?.Trim() ?? (embedding ? llm?.Provider : null) ?? "";
        var model = section["Model"]?.Trim() ?? "";
        var key = section["ApiKey"]?.Trim() ?? "";
        var endpoint = NormalizeEndpoint(section["BaseUrl"], localTest);
        if (embedding && string.IsNullOrWhiteSpace(section["BaseUrl"]) && provider == llm?.Provider)
            endpoint = llm.BaseUrl;
        var shared = false;
        if (embedding && string.IsNullOrWhiteSpace(key) && llm is not null)
        {
            if (provider == llm.Provider && endpoint.Length > 0 && endpoint == llm.BaseUrl)
            { key = llm.ApiKey; shared = key.Length > 0; }
            else errors.Add("shared_key_target_mismatch");
        }
        if (provider.Length == 0) errors.Add("provider_missing");
        if (model.Length == 0) errors.Add("model_missing");
        if (key.Length == 0 || key.StartsWith("YOUR_", StringComparison.Ordinal) || key.StartsWith("__", StringComparison.Ordinal))
        { key = ""; errors.Add("key_missing"); }
        if (endpoint.Length == 0) errors.Add("endpoint_invalid");
        var inputRate = Rate(section["InputCostPerToken"], errors, "input_price_missing_or_invalid");
        var outputRate = embedding ? null : Rate(section["OutputCostPerToken"], errors, "output_price_missing_or_invalid");
        var cachedRate = embedding || string.IsNullOrWhiteSpace(section["CachedInputCostPerToken"]) ? null
            : Rate(section["CachedInputCostPerToken"], errors, "cached_input_price_invalid");
        if (cachedRate > inputRate) errors.Add("cached_input_price_invalid");
        var dimension = embedding ? PositiveInt(section["Dimension"], 0, errors, "dimension_invalid") : 0;
        var maxInput = PositiveInt(section["MaxInputTokens"], 32768, errors, "input_limit_invalid");
        var maxOutput = PositiveInt(section["MaxOutputTokens"], 2048, errors, "output_limit_invalid");
        if (!embedding && inputRate == 0 && outputRate == 0) errors.Add("llm_budget_bound_invalid");
        if (!embedding && inputRate is not null && outputRate is not null
            && maxInput * inputRate + maxOutput * outputRate > 1_000_000_000m) errors.Add("llm_budget_bound_invalid");
        return new AiProviderConfiguration
        {
            Provider = provider, Model = model, ApiKey = key, BaseUrl = endpoint, Dimension = dimension, UsesSharedKey = shared,
            InputCostPerToken = inputRate, OutputCostPerToken = outputRate, CachedInputCostPerToken = cachedRate,
            MaxInputTokens = maxInput, MaxOutputTokens = maxOutput, Errors = errors.Distinct().ToArray()
        };
    }

    private static object Identity(AiProviderConfiguration provider) => new
    { provider.Provider, provider.Model, provider.BaseUrl, provider.Dimension, provider.MaxInputTokens, provider.MaxOutputTokens, provider.Errors };

    private static string Hash(object value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value)))).ToLowerInvariant();

    private static string NormalizeEndpoint(string? value, bool localTest)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.UserInfo.Length > 0
            || uri.Query.Length > 0 || uri.Fragment.Length > 0) return "";
        if (uri.Scheme != "https" && !(localTest && uri.Scheme == "http" && uri.IsLoopback)) return "";
        return uri.AbsoluteUri.TrimEnd('/');
    }

    private static decimal? Rate(string? value, List<string> errors, string error)
    {
        if (decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var price)
            && price >= 0 && price <= 1_000_000m && decimal.Round(price, 16) == price) return price;
        errors.Add(error);
        return null;
    }

    private static decimal Money(string? value, decimal fallback, List<string> errors, string error)
    {
        if (value is null) return fallback;
        if (decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            && number >= 0 && number <= 1_000_000_000m && decimal.Round(number, 8) == number) return number;
        errors.Add(error);
        return fallback;
    }

    private static int PositiveInt(string? value, int fallback, List<string> errors, string error)
    {
        if (value is null && fallback > 0) return fallback;
        if (int.TryParse(value, out var number) && number > 0 && number <= 1_000_000) return number;
        errors.Add(error);
        return fallback;
    }
}
