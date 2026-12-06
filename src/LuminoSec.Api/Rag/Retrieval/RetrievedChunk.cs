using System.Text.RegularExpressions;

namespace LuminoSec.Api.Rag.Retrieval;

// A chunk found for a query: its cosine distance to the query vector and its
// position in each ranking of hybrid search (null = not found by that method).
internal sealed partial record RetrievedChunk(
    string Section,
    string Content,
    double Distance,
    long? VectorRank = null,
    long? KeywordRank = null)
{
    // "V8 Authorization > V8.2 General Authorization Design > 8.2.2" -> "8.2.2";
    // null for chunks that are not a single requirement (glossary, prose).
    public string? RequirementId =>
        RequirementIdRegex().Match(Section) is { Success: true } match ? match.Groups["id"].Value : null;

    [GeneratedRegex(@"> (?<id>\d+\.\d+\.\d+)$")]
    private static partial Regex RequirementIdRegex();
}
