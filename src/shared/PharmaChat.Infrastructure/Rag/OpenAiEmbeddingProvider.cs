using Microsoft.Extensions.Logging;
using OpenAI;
using OpenAI.Embeddings;
using System.ClientModel;
using System.ClientModel.Primitives;
using System.Collections.Concurrent;
using System.Text.Json;
using PharmaChat.Infrastructure.Configuration;
using PharmaChat.Infrastructure.Usage;

namespace PharmaChat.Infrastructure.Rag;

public sealed class EmbeddingOptions
{
    public const string SectionName = "Embedding";
    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = "text-embedding-3-large";
    public int Dimension { get; set; } = 3072;
    public string BaseUrl { get; set; } = string.Empty;
    public bool IsConfigured { get; init; } = true;

    public static EmbeddingOptions FromRuntime(Configuration.AiRuntimeConfiguration runtime)
    {
        var profile = runtime.EmbeddingProfiles["initial"];
        return new()
        {
            ApiKey = profile.ApiKey, Model = profile.Model, Dimension = profile.Dimension,
            BaseUrl = profile.BaseUrl, IsConfigured = profile.IsReady
        };
    }

    /// <summary>
    /// Fallback BaseUrl from OpenAI config when Embedding:BaseUrl is empty.
    /// Set by Program.cs after loading both config sections.
    /// </summary>
    public string? OpenAiBaseUrlFallback { get; set; }
}

/// <summary>One tracked physical request; SDK retries are disabled.</summary>
public sealed class ConfiguredEmbeddingProvider(AiRuntimeConfiguration runtime, IAiUsageRecorder recorder,
    string runtimeHost, HttpClient? transport = null) : IEmbeddingProvider
{
    private readonly ConcurrentDictionary<string, EmbeddingClient> _clients = new();
    public async Task<EmbeddingResult> EmbedAsync(EmbeddingRequest request, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Text);
        if (request.Context.TenantId == Guid.Empty || request.Context.LogicalOperationId == Guid.Empty)
            throw new ArgumentException("Embedding requires a tenant and logical operation.");
        if (!runtime.EmbeddingProfiles.TryGetValue(request.Generation.ProfileId, out var profile) || !profile.IsReady
            || EmbeddingIdentity.Fingerprint(profile) != request.Generation.ConfigRevision
            || profile.Dimension != request.Generation.Dimension)
            throw new InvalidOperationException("Embedding generation profile unavailable.");
        var client = _clients.GetOrAdd(request.Generation.ProfileId, _ =>
        {
            var options = new OpenAIClientOptions { RetryPolicy = new ClientRetryPolicy(0) };
            if(transport is not null) options.Transport=new HttpClientPipelineTransport(transport);
            if (!string.IsNullOrEmpty(profile.BaseUrl)) options.Endpoint = new Uri(profile.BaseUrl);
            return new OpenAIClient(new ApiKeyCredential(profile.ApiKey), options).GetEmbeddingClient(profile.Model);
        });
        var attempt = Guid.NewGuid();
        var start = new AiUsageStart(request.Context, attempt, request.Context.AttemptNumber, "embedding",
            profile.Provider, profile.Model, runtimeHost, runtime.ConfigRevision, runtime.PricingRevision,
            profile.InputCostPerToken, 0, EmbeddingGenerationId: request.Generation.GenerationId == Guid.Empty ? null : request.Generation.GenerationId);
        var vector = await AiUsageCall.RunAsync(recorder, start, async token =>
        {
            var response = await client.GenerateEmbeddingsAsync([request.Text],
                new EmbeddingGenerationOptions { Dimensions = profile.Dimension }, token);
            using var json = JsonDocument.Parse(response.GetRawResponse().Content.ToString());
            long? tokens = json.RootElement.TryGetProperty("usage", out var usage)
                && usage.TryGetProperty("prompt_tokens", out var input) && input.TryGetInt64(out var count) ? count : null;
            var completion=AiUsageCall.Price(start,tokens,0);
            if(completion.CostQuality=="unknown") completion=completion with { InputTokens=tokens>=0?tokens:null,OutputTokens=0 };
            return (response.Value[0].ToFloats().ToArray(),completion);
        }, ct);
        if (vector.Length != profile.Dimension || vector.Any(v => !float.IsFinite(v)))
            throw new EmbeddingDimensionException();
        return new(vector, false, attempt);
    }
}
