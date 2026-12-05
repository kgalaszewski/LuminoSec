using System.Text.Json;
using System.Text.Json.Serialization;
using Amazon.BedrockRuntime;
using Amazon.BedrockRuntime.Model;
using LuminoSec.Api.Rag;

namespace LuminoSec.Api.Ai;

internal sealed class TitanEmbeddingClient(
    IAmazonBedrockRuntime bedrockRuntime,
    EmbeddingOptions options,
    ILogger<TitanEmbeddingClient> logger) : IEmbeddingClient
{
    // Must match the vector(N) column in the database.
    internal const int Dimensions = DocumentChunk.EmbeddingDimensions;

    public async Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        var requestBody = JsonSerializer.SerializeToUtf8Bytes(new TitanEmbeddingRequest(
            InputText: text,
            Dimensions: Dimensions,
            // Unit-length vectors — the right fit for cosine distance (our HNSW
            // index uses vector_cosine_ops).
            Normalize: true));

        try
        {
            var response = await bedrockRuntime.InvokeModelAsync(
                new InvokeModelRequest
                {
                    ModelId = options.ModelId,
                    ContentType = "application/json",
                    Accept = "application/json",
                    Body = new MemoryStream(requestBody)
                },
                cancellationToken);

            var result = await JsonSerializer.DeserializeAsync<TitanEmbeddingResponse>(
                response.Body, cancellationToken: cancellationToken);

            var embedding = result?.Embedding
                ?? throw new InvalidOperationException($"Model {options.ModelId} returned no embedding.");

            // Fail fast here rather than later on a database insert/query.
            if (embedding.Length != Dimensions)
            {
                throw new InvalidOperationException(
                    $"Model {options.ModelId} returned {embedding.Length} dimensions, expected {Dimensions}.");
            }

            logger.LogDebug(
                "Embedded {Characters} characters ({Tokens} tokens) with {ModelId}",
                text.Length, result.InputTextTokenCount, options.ModelId);

            return embedding;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Deliberately not logging the input text — it may contain user data.
            logger.LogError(ex, "Embedding request failed for model {ModelId}", options.ModelId);
            throw;
        }
    }

    private sealed record TitanEmbeddingRequest(
        [property: JsonPropertyName("inputText")] string InputText,
        [property: JsonPropertyName("dimensions")] int Dimensions,
        [property: JsonPropertyName("normalize")] bool Normalize);

    private sealed record TitanEmbeddingResponse(
        [property: JsonPropertyName("embedding")] float[]? Embedding,
        [property: JsonPropertyName("inputTextTokenCount")] int InputTextTokenCount);
}
