using System.Text;
using Amazon.BedrockRuntime;
using Amazon.BedrockRuntime.Model;
using LuminoSec.Api.Ai;
using LuminoSec.Api.Features.ArchitectureReview;
using LuminoSec.Api.Rag.Retrieval;
using LuminoSec.Api.Rules;
using LuminoSec.Api.Scoring;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace LuminoSec.Api.Tests.Features.ArchitectureReview;

public class ArchitectureReviewServiceTests
{
    [Fact]
    public async Task AnalyzeAsync_CombinesLlmRulesAndScoreIntoResult()
    {
        // Arrange
        var bedrockRuntime = Substitute.For<IAmazonBedrockRuntime>();
        var responseJson = """{"content":[{"type":"text","text":"mocked bedrock response"}]}""";
        bedrockRuntime
            .InvokeModelAsync(Arg.Any<InvokeModelRequest>(), Arg.Any<CancellationToken>())
            .Returns(new InvokeModelResponse
            {
                Body = new MemoryStream(Encoding.UTF8.GetBytes(responseJson))
            });
        var llmClient = new LlmClient(bedrockRuntime, new BedrockOptions { ModelId = "test-model", AnthropicVersion = "bedrock-2023-05-31", MaxTokens = 1024 }, NullLogger<LlmClient>.Instance);
        var sut = new ArchitectureReviewService(
            llmClient,
            NoContextRetriever(),
            new RulesEngine(),
            new SecurityScorer(),
            NullLogger<ArchitectureReviewService>.Instance);
        var request = new ArchitectureReviewRequest("any architecture description");

        // Act
        var result = await sut.AnalyzeAsync(request);

        // Assert
        Assert.Equal(72, result.SecurityScore);
        Assert.Equal("Needs Improvement", result.SecurityRating);
        Assert.False(string.IsNullOrWhiteSpace(result.AiSummary));
        Assert.NotEmpty(result.Findings);
    }

    [Fact]
    public async Task AnalyzeAsync_FallsBackToPlaceholderSummaryWhenLlmFails()
    {
        // Arrange
        var bedrockRuntime = Substitute.For<IAmazonBedrockRuntime>();
        bedrockRuntime
            .InvokeModelAsync(Arg.Any<InvokeModelRequest>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("boom"));
        var llmClient = new LlmClient(bedrockRuntime, new BedrockOptions { ModelId = "test-model", AnthropicVersion = "bedrock-2023-05-31", MaxTokens = 1024 }, NullLogger<LlmClient>.Instance);
        var sut = new ArchitectureReviewService(
            llmClient,
            NoContextRetriever(),
            new RulesEngine(),
            new SecurityScorer(),
            NullLogger<ArchitectureReviewService>.Instance);
        var request = new ArchitectureReviewRequest("any architecture description");

        // Act
        var result = await sut.AnalyzeAsync(request);

        // Assert
        Assert.Equal("AI analysis is temporarily unavailable. Please try again later.", result.AiSummary);
        Assert.Empty(result.Findings);
        Assert.Equal(0, result.SecurityScore);
        Assert.Equal("Critical", result.SecurityRating);
    }

    [Fact]
    public async Task AnalyzeAsync_PassesRetrievedChunksToLlmAndReturnsThemAsSources()
    {
        // Arrange
        var llmClient = Substitute.For<ILlmClient>();
        llmClient.InvokeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns("analysis");
        var retriever = Substitute.For<IDocumentRetriever>();
        retriever.SearchAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(
        [
            new RetrievedChunk("V8 Authorization > V8.2 General Authorization Design > 8.2.2", "Requirement 8.2.2: IDOR text", 0.61234),
            new RetrievedChunk("Appendix A: Glossary > JSON Web Token (JWT)", "JWT definition", 0.7)
        ]);
        var sut = new ArchitectureReviewService(llmClient, retriever, new RulesEngine(), new SecurityScorer(), NullLogger<ArchitectureReviewService>.Instance);

        // Act
        var result = await sut.AnalyzeAsync(new ArchitectureReviewRequest("orders API without object-level authorization"));

        // Assert
        await llmClient.Received(1).InvokeAsync(
            Arg.Is<string>(p => p.Contains("<context>") && p.Contains("Requirement 8.2.2: IDOR text") && p.Contains("id=\"8.2.2\"")),
            Arg.Any<CancellationToken>());
        Assert.Equal(2, result.Sources.Count);
        Assert.Equal(new ReviewSource("8.2.2", "V8 Authorization > V8.2 General Authorization Design > 8.2.2", 0.612), result.Sources[0]);
        Assert.Null(result.Sources[1].RequirementId);
    }

    [Fact]
    public async Task AnalyzeAsync_ContinuesWithoutContextWhenRetrievalFails()
    {
        // Arrange
        var llmClient = Substitute.For<ILlmClient>();
        llmClient.InvokeAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns("analysis without RAG");
        var retriever = Substitute.For<IDocumentRetriever>();
        retriever.SearchAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("database down"));
        var sut = new ArchitectureReviewService(llmClient, retriever, new RulesEngine(), new SecurityScorer(), NullLogger<ArchitectureReviewService>.Instance);

        // Act
        var result = await sut.AnalyzeAsync(new ArchitectureReviewRequest("any architecture description"));

        // Assert
        Assert.Equal("analysis without RAG", result.AiSummary);
        Assert.Empty(result.Sources);
        await llmClient.Received(1).InvokeAsync(Arg.Is<string>(p => !p.Contains("<context>")), Arg.Any<CancellationToken>());
    }

    private static IDocumentRetriever NoContextRetriever()
    {
        var retriever = Substitute.For<IDocumentRetriever>();
        retriever.SearchAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns([]);
        return retriever;
    }
}
