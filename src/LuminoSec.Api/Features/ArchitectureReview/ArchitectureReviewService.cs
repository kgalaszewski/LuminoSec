using LuminoSec.Api.Ai;
using LuminoSec.Api.Rag.Retrieval;
using LuminoSec.Api.Rules;
using LuminoSec.Api.Scoring;

namespace LuminoSec.Api.Features.ArchitectureReview;

internal sealed class ArchitectureReviewService(
    ILlmClient llmClient,
    IDocumentRetriever documentRetriever,
    IRulesEngine rulesEngine,
    ISecurityScorer securityScorer,
    ILogger<ArchitectureReviewService> logger) : IArchitectureReviewService
{
    private const string FallbackAiSummary = "AI analysis is temporarily unavailable. Please try again later.";

    public async Task<ArchitectureReviewResult> AnalyzeAsync(
        ArchitectureReviewRequest request,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Analyzing architecture description ({Length} characters)", request.ArchitectureDescription.Length);

        var context = await RetrieveContextAsync(request.ArchitectureDescription, cancellationToken);
        var prompt = ArchitectureReviewPromptBuilder.Build(request.ArchitectureDescription, context);

        string aiSummary;
        IReadOnlyList<RuleFinding> findings;
        IReadOnlyList<ReviewSource> sources;
        int score;
        string rating;
        try
        {
            aiSummary = await llmClient.InvokeAsync(prompt, cancellationToken);
            findings = rulesEngine.Evaluate(request.ArchitectureDescription);
            score = securityScorer.Score(findings);
            rating = securityScorer.Rate(score);
            sources = context
                .Select(c => new ReviewSource(c.RequirementId, c.Section, Math.Round(c.Distance, 3)))
                .ToList();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Architecture analysis failed — returning a fallback result");
            aiSummary = FallbackAiSummary;
            findings = [];
            sources = [];
            score = 0;
            rating = securityScorer.Rate(score);
        }

        logger.LogInformation(
            "Analysis complete: score {Score} ({Rating}), {FindingCount} findings, {SourceCount} sources",
            score, rating, findings.Count, sources.Count);

        return new ArchitectureReviewResult(
            score,
            rating,
            aiSummary,
            findings.Select(f => $"[{f.Severity}] {f.RuleId}: {f.Message}").ToList(),
            sources);
    }

    // RAG only enriches the analysis — it must never break it. If embedding or the
    // database fails, the review continues without reference material.
    private async Task<IReadOnlyList<RetrievedChunk>> RetrieveContextAsync(string description, CancellationToken cancellationToken)
    {
        try
        {
            return await documentRetriever.SearchAsync(description, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Knowledge base retrieval failed — continuing without RAG context");
            return [];
        }
    }
}
