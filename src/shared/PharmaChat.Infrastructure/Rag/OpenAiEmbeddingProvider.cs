using Microsoft.Extensions.Logging;
using OpenAI;
using OpenAI.Embeddings;

namespace PharmaChat.Infrastructure.Rag;

public sealed class EmbeddingOptions
{
    public const string SectionName = "Embedding";
    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = "text-embedding-3-large";
    public int Dimension { get; set; } = 3072;
}

public sealed class OpenAiEmbeddingProvider : IEmbeddingProvider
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

        _client = new EmbeddingClient(_options.Model, _options.ApiKey);
    }

    public async Task<ReadOnlyMemory<float>> EmbedAsync(string text, CancellationToken ct = default)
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
