using LuminoSec.Api.Rag.Retrieval;

namespace LuminoSec.Api.Rag.Evaluation;

// Result of one golden case. Ranks are 1-based positions in the retrieved list.
internal sealed record CaseResult(
    GoldenCase Case,
    IReadOnlyList<string?> RetrievedIds,
    IReadOnlyList<string> Found,
    IReadOnlyList<string> Missed,
    IReadOnlyList<string> ForbiddenFound,
    int? FirstHitRank)
{
    // Share of expected ids that were retrieved (1.0 = all of them).
    public double Recall => Case.Expected.Count == 0 ? 1 : (double)Found.Count / Case.Expected.Count;

    public bool Hit => Found.Count > 0;

    public bool Noisy => ForbiddenFound.Count > 0;

    // Off-topic query: the only correct answer is "no sources".
    public bool OffTopicOk => Case.OffTopic && RetrievedIds.Count == 0;
}

internal sealed record EvalSummary(
    int OnTopicCases,
    double HitRate,
    double MeanRecall,
    double MeanReciprocalRank,
    int NoisyCases,
    int OffTopicCases,
    int OffTopicOk);

// Pure metric calculation — no database, no AWS — so it is unit-tested;
// the eval-rag command only feeds it real retrieval results.
internal static class RagEvaluator
{
    internal static CaseResult Evaluate(GoldenCase goldenCase, IReadOnlyList<RetrievedChunk> retrieved)
    {
        // Glossary/prose chunks have no requirement id: they take a position
        // (they did cost a slot in the prompt) but can never be a hit.
        var ids = retrieved.Select(r => r.RequirementId).ToList();

        var found = goldenCase.Expected.Where(ids.Contains).ToList();
        var missed = goldenCase.Expected.Except(found).ToList();
        var forbidden = goldenCase.Forbidden.Where(ids.Contains).ToList();

        var firstHitIndex = ids.FindIndex(id => id is not null && goldenCase.Expected.Contains(id));

        return new CaseResult(goldenCase, ids, found, missed, forbidden, firstHitIndex < 0 ? null : firstHitIndex + 1);
    }

    internal static EvalSummary Summarize(IReadOnlyList<CaseResult> results)
    {
        var onTopic = results.Where(r => !r.Case.OffTopic).ToList();
        var offTopic = results.Where(r => r.Case.OffTopic).ToList();

        return new EvalSummary(
            OnTopicCases: onTopic.Count,
            HitRate: Average(onTopic, r => r.Hit ? 1 : 0),
            MeanRecall: Average(onTopic, r => r.Recall),
            // MRR: 1 when the first expected id is at position 1, 1/2 at position 2, 0 when missing.
            MeanReciprocalRank: Average(onTopic, r => r.FirstHitRank is { } rank ? 1.0 / rank : 0),
            NoisyCases: onTopic.Count(r => r.Noisy),
            OffTopicCases: offTopic.Count,
            OffTopicOk: offTopic.Count(r => r.OffTopicOk));
    }

    private static double Average(List<CaseResult> results, Func<CaseResult, double> value) =>
        results.Count == 0 ? 0 : results.Average(value);
}
