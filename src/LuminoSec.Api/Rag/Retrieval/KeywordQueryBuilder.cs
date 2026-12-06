using System.Text.RegularExpressions;

namespace LuminoSec.Api.Rag.Retrieval;

// Turns free text into a PostgreSQL tsquery string with OR between words:
//   "Passwords hashed with MD5!" -> "passwords | hashed | with | md5"
// PostgreSQL then stems the words and drops stop words ('english' config).
//
// Why not plainto_tsquery / websearch_to_tsquery: they join words with AND, so a
// row must contain EVERY word — for a 200-word architecture description nothing
// matches and the keyword half of hybrid search would silently return nothing.
// With OR, ts_rank_cd does the ranking (more and closer matches = higher).
//
// Only letters and digits survive, so user input cannot inject tsquery syntax
// (&, |, !, :, quotes, parentheses) and break or alter the query.
internal static partial class KeywordQueryBuilder
{
    internal const int MaxTerms = 100;
    private const int MinTermLength = 2;

    internal static string Build(string text)
    {
        var terms = WordRegex().Matches(text)
            .Select(m => m.Value.ToLowerInvariant())
            .Where(w => w.Length >= MinTermLength)
            .Distinct()
            .Take(MaxTerms);

        return string.Join(" | ", terms);
    }

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex WordRegex();
}
