using System.Text.Json;
using System.Text.RegularExpressions;

namespace LuminoSec.Api.Rag.Evaluation;

// One evaluation query with the human judgement of what retrieval should return.
// See data/rag/eval/asvs-golden.json.
internal sealed record GoldenCase(
    string Id,
    string Query,
    IReadOnlyList<string> Expected,
    IReadOnlyList<string> Forbidden,
    bool OffTopic,
    string? Note);

internal static partial class GoldenSet
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    internal static IReadOnlyList<GoldenCase> Load(string path) => Parse(File.ReadAllText(path));

    // Fails loudly on a malformed file: a typo in an id would otherwise silently
    // turn into "never found" and look like a retrieval problem.
    internal static IReadOnlyList<GoldenCase> Parse(string json)
    {
        var file = JsonSerializer.Deserialize<GoldenSetFile>(json, JsonOptions)
            ?? throw new InvalidOperationException("Golden set is empty.");

        var cases = (file.Cases ?? []).Select(c => new GoldenCase(
            c.Id ?? throw new InvalidOperationException("Golden case without id."),
            string.IsNullOrWhiteSpace(c.Query) ? throw new InvalidOperationException($"Golden case '{c.Id}': query is empty.") : c.Query,
            c.Expected ?? [],
            c.Forbidden ?? [],
            c.OffTopic,
            c.Note)).ToList();

        if (cases.Count == 0)
        {
            throw new InvalidOperationException("Golden set has no cases.");
        }

        if (cases.GroupBy(c => c.Id).FirstOrDefault(g => g.Count() > 1) is { } duplicate)
        {
            throw new InvalidOperationException($"Duplicate golden case id '{duplicate.Key}'.");
        }

        foreach (var c in cases)
        {
            if (c.OffTopic && (c.Expected.Count > 0 || c.Forbidden.Count > 0))
            {
                throw new InvalidOperationException($"Golden case '{c.Id}': an off-topic case cannot have expected or forbidden ids.");
            }

            if (!c.OffTopic && c.Expected.Count == 0)
            {
                throw new InvalidOperationException($"Golden case '{c.Id}': expected ids are required (or mark it offTopic).");
            }

            if (c.Expected.Concat(c.Forbidden).FirstOrDefault(id => !RequirementIdRegex().IsMatch(id)) is { } invalid)
            {
                throw new InvalidOperationException($"Golden case '{c.Id}': '{invalid}' is not a requirement id like 8.2.2.");
            }

            if (c.Expected.Intersect(c.Forbidden).FirstOrDefault() is { } both)
            {
                throw new InvalidOperationException($"Golden case '{c.Id}': '{both}' is both expected and forbidden.");
            }
        }

        return cases;
    }

    [GeneratedRegex(@"^\d+\.\d+\.\d+$")]
    private static partial Regex RequirementIdRegex();

    private sealed record GoldenSetFile(List<GoldenCaseDto>? Cases);

    private sealed record GoldenCaseDto(
        string? Id,
        string? Query,
        List<string>? Expected,
        List<string>? Forbidden,
        bool OffTopic,
        string? Note);
}
