using Microsoft.Extensions.Logging;
using OpenAI;
using OpenAI.Embeddings;
using System.ClientModel;

namespace PharmaChat.Infrastructure.Rag;

public sealed class EmbeddingOptions
{
    public const string SectionName = "Embedding";
    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = "text-embedding-3-large";
    public int Dimension { get; set; } = 3072;
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>
    /// Fallback BaseUrl from OpenAI config when Embedding:BaseUrl is empty.
    /// Set by Program.cs after loading both config sections.
    /// </summary>
    public string? OpenAiBaseUrlFallback { get; set; }
}

public class OpenAiEmbeddingProvider : IEmbeddingProvider
{
    private readonly EmbeddingOptions _options;
    private readonly EmbeddingClient _client;
    private readonly ILogger<OpenAiEmbeddingProvider> _logger;

    public int Dimension => _options.Dimension;

    public OpenAiEmbeddingProvider(EmbeddingOptions options, ILogger<OpenAiEmbeddingProvider> logger)
    {
        _options = options;
        _logger = logger;

        if (string.IsNullOrWhiteSpace(_options.ApiKey))
            throw new InvalidOperationException("Embedding:ApiKey not configured.");

        var baseUrl = !string.IsNullOrWhiteSpace(_options.BaseUrl)
            ? _options.BaseUrl
            : _options.OpenAiBaseUrlFallback;

        if (!string.IsNullOrWhiteSpace(baseUrl))
        {
            var clientOptions = new OpenAIClientOptions { Endpoint = new Uri(baseUrl) };
            var openaiClient = new OpenAIClient(new ApiKeyCredential(_options.ApiKey), clientOptions);
            _client = openaiClient.GetEmbeddingClient(_options.Model);
            _logger.LogInformation("Embedding client using custom endpoint {BaseUrl}", baseUrl);
        }
        else
        {
            _client = new EmbeddingClient(_options.Model, _options.ApiKey);
        }
    }

    public virtual async Task<ReadOnlyMemory<float>> EmbedAsync(string text, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        var result = await _client.GenerateEmbeddingAsync(text, new EmbeddingGenerationOptions
        {
            Dimensions = _options.Dimension,
        }, ct).ConfigureAwait(false);

        var embedding = result.Value.ToFloats();
        _logger.LogDebug("Embedded {CharCount} chars -> {Dim}-dim vector", text.Length, embedding.Length);

        return embedding.ToArray();
    }
}

public interface IEmbeddingProvider
{
    int Dimension { get; }
    Task<ReadOnlyMemory<float>> EmbedAsync(string text, CancellationToken ct = default);
}
