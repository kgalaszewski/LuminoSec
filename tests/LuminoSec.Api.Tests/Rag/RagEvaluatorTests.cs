using LuminoSec.Api.Rag.Evaluation;
using LuminoSec.Api.Rag.Ingestion;
using LuminoSec.Api.Rag.Retrieval;

namespace LuminoSec.Api.Tests.Rag;

public class RagEvaluatorTests
{
    private static GoldenCase Case(string[] expected, string[]? forbidden = null) =>
        new("case", "query", expected, forbidden ?? [], OffTopic: false, Note: null);

    private static GoldenCase OffTopic() => new("off", "pizza", [], [], OffTopic: true, Note: null);

    private static RetrievedChunk Chunk(string section) => new(section, "content", 0.5);

    [Fact]
    public void Evaluate_CountsFoundMissedAndFirstHitPosition()
    {
        var result = RagEvaluator.Evaluate(
            Case(["8.2.2", "8.2.1"]),
            [Chunk("V8 > V8.3 > 8.3.1"), Chunk("Appendix A: Glossary > IDOR"), Chunk("V8 > V8.2 > 8.2.2")]);

        Assert.Equal(["8.2.2"], result.Found);
        Assert.Equal(["8.2.1"], result.Missed);
        Assert.Equal(3, result.FirstHitRank); // the glossary chunk without an id still takes position 2
        Assert.Equal(0.5, result.Recall);
        Assert.Equal(["8.3.1", null, "8.2.2"], result.RetrievedIds);
    }

    [Fact]
    public void Evaluate_ReportsForbiddenIdsAsNoise()
    {
        var result = RagEvaluator.Evaluate(Case(["8.2.2"], forbidden: ["11.4.2"]), [Chunk("V11 > 11.4.2")]);

        Assert.False(result.Hit);
        Assert.True(result.Noisy);
        Assert.Null(result.FirstHitRank);
    }

    [Fact]
    public void Evaluate_OffTopicIsOkOnlyWithoutAnySources()
    {
        Assert.True(RagEvaluator.Evaluate(OffTopic(), []).OffTopicOk);
        Assert.False(RagEvaluator.Evaluate(OffTopic(), [Chunk("Appendix A: Glossary > Cookie")]).OffTopicOk);
    }

    [Fact]
    public void Summarize_ComputesMetricsOverOnTopicCasesOnly()
    {
        var results = new[]
        {
            RagEvaluator.Evaluate(Case(["1.1.1"]), [Chunk("x > 1.1.1")]),                      // recall 1, RR 1
            RagEvaluator.Evaluate(Case(["2.2.2", "3.3.3"]), [Chunk("x > 9.9.9"), Chunk("x > 2.2.2")]), // recall 0.5, RR 0.5
            RagEvaluator.Evaluate(Case(["4.4.4"], forbidden: ["9.9.9"]), [Chunk("x > 9.9.9")]),       // recall 0, noisy
            RagEvaluator.Evaluate(OffTopic(), []),
            RagEvaluator.Evaluate(OffTopic(), [Chunk("x > 1.1.1")])
        };

        var summary = RagEvaluator.Summarize(results);

        Assert.Equal(3, summary.OnTopicCases);
        Assert.Equal(2.0 / 3, summary.HitRate, precision: 6);
        Assert.Equal(0.5, summary.MeanRecall, precision: 6);
        Assert.Equal(0.5, summary.MeanReciprocalRank, precision: 6);
        Assert.Equal(1, summary.NoisyCases);
        Assert.Equal(2, summary.OffTopicCases);
        Assert.Equal(1, summary.OffTopicOk);
    }

    [Theory]
    [InlineData("""{ "cases": [] }""", "no cases")]
    [InlineData("""{ "cases": [ { "id": "a", "query": "q", "expected": [] } ] }""", "expected ids are required")]
    [InlineData("""{ "cases": [ { "id": "a", "query": "q", "expected": ["8.2"] } ] }""", "not a requirement id")]
    [InlineData("""{ "cases": [ { "id": "a", "query": "q", "offTopic": true, "expected": ["8.2.2"] } ] }""", "off-topic case cannot")]
    [InlineData("""{ "cases": [ { "id": "a", "query": "q", "expected": ["8.2.2"], "forbidden": ["8.2.2"] } ] }""", "both expected and forbidden")]
    [InlineData("""{ "cases": [ { "id": "a", "query": "q", "expected": ["8.2.2"] }, { "id": "a", "query": "q", "expected": ["8.2.2"] } ] }""", "Duplicate")]
    public void Parse_RejectsMalformedGoldenSet(string json, string expectedMessage)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => GoldenSet.Parse(json));

        Assert.Contains(expectedMessage, ex.Message);
    }

    // Guards the committed golden set: every id must exist in the pinned ASVS copy,
    // otherwise a typo would look like a retrieval miss forever.
    [Fact]
    public void RealGoldenSet_IsValidAndReferencesOnlyExistingRequirements()
    {
        var root = RepositoryRoot.Find();
        var cases = GoldenSet.Load(Path.Combine(root, "data", "rag", "eval", "asvs-golden.json"));

        var existingIds = Directory.GetFiles(Path.Combine(root, "data", "rag", "asvs"), "0x*.md")
            .SelectMany(f => MarkdownChunker.Chunk("OWASP ASVS 5.0", File.ReadAllText(f)))
            .Select(c => new RetrievedChunk(c.Section, c.Content, 0).RequirementId)
            .OfType<string>()
            .ToHashSet();

        Assert.True(cases.Count >= 15);
        Assert.Contains(cases, c => c.OffTopic);
        Assert.All(cases.SelectMany(c => c.Expected.Concat(c.Forbidden)), id => Assert.Contains(id, existingIds));
    }
}
