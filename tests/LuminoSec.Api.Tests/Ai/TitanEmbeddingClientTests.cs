using System.Text;
using System.Text.Json;
using Amazon.BedrockRuntime;
using Amazon.BedrockRuntime.Model;
using LuminoSec.Api.Ai;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace LuminoSec.Api.Tests.Ai;

public class TitanEmbeddingClientTests
{
    private readonly IAmazonBedrockRuntime _bedrockRuntime = Substitute.For<IAmazonBedrockRuntime>();
    private readonly EmbeddingOptions _options = new() { ModelId = "amazon.titan-embed-text-v2:0" };

    private TitanEmbeddingClient CreateSut() =>
        new(_bedrockRuntime, _options, NullLogger<TitanEmbeddingClient>.Instance);

    private void SetupResponse(int dimensions)
    {
        var embedding = Enumerable.Range(0, dimensions).Select(i => i / 10_000f).ToArray();
        var json = JsonSerializer.Serialize(new { embedding, inputTextTokenCount = 5 });
        _bedrockRuntime
            .InvokeModelAsync(Arg.Any<InvokeModelRequest>(), Arg.Any<CancellationToken>())
            .Returns(_ => new InvokeModelResponse { Body = new MemoryStream(Encoding.UTF8.GetBytes(json)) });
    }

    [Fact]
    public async Task EmbedAsync_ReturnsVectorFromBedrockResponse()
    {
        // Arrange
        SetupResponse(TitanEmbeddingClient.Dimensions);

        // Act
        var result = await CreateSut().EmbedAsync("SQL injection in login form");

        // Assert
        Assert.Equal(TitanEmbeddingClient.Dimensions, result.Length);
        Assert.Equal(0.0001f, result[1]);
    }

    [Fact]
    public async Task EmbedAsync_SendsTitanRequestWithConfiguredModelDimensionsAndNormalization()
    {
        // Arrange
        SetupResponse(TitanEmbeddingClient.Dimensions);
        InvokeModelRequest? captured = null;
        _bedrockRuntime
            .When(x => x.InvokeModelAsync(Arg.Any<InvokeModelRequest>(), Arg.Any<CancellationToken>()))
            .Do(call => captured = call.Arg<InvokeModelRequest>());

        // Act
        await CreateSut().EmbedAsync("some text");

        // Assert
        Assert.NotNull(captured);
        Assert.Equal("amazon.titan-embed-text-v2:0", captured.ModelId);
        captured.Body.Position = 0;
        using var body = JsonDocument.Parse(captured.Body);
        Assert.Equal("some text", body.RootElement.GetProperty("inputText").GetString());
        Assert.Equal(1024, body.RootElement.GetProperty("dimensions").GetInt32());
        Assert.True(body.RootElement.GetProperty("normalize").GetBoolean());
    }

    [Fact]
    public async Task EmbedAsync_ThrowsWhenModelReturnsUnexpectedDimensions()
    {
        // Arrange
        SetupResponse(768);

        // Act & Assert
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateSut().EmbedAsync("some text"));
        Assert.Contains("768", ex.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task EmbedAsync_RejectsEmptyTextWithoutCallingBedrock(string text)
    {
        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(() => CreateSut().EmbedAsync(text));
        await _bedrockRuntime.DidNotReceiveWithAnyArgs().InvokeModelAsync(default!, default);
    }

    [Fact]
    public async Task EmbedAsync_RethrowsWhenBedrockCallFails()
    {
        // Arrange
        _bedrockRuntime
            .InvokeModelAsync(Arg.Any<InvokeModelRequest>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new AmazonBedrockRuntimeException("AccessDenied"));

        // Act & Assert
        await Assert.ThrowsAsync<AmazonBedrockRuntimeException>(() => CreateSut().EmbedAsync("some text"));
    }
}
