using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace LuminoSec.Api.Rag.Ingestion;

// Structure-aware chunker for OWASP ASVS-style markdown. Pure function: text in,
// chunks out — no I/O, no database, no AI — so it is deterministic and unit-testable.
//
// Rules (driven by the document's own structure, not by character counts):
//  * every requirement row  `| **8.2.2** | Verify that ... | 1 |`  -> one chunk
//  * every glossary entry   `* **Term** – definition`             -> one chunk
//  * remaining prose/tables of a heading (e.g. "Control Objective",
//    Appendix C algorithm tables)                                  -> prose chunk(s),
//    split only at line boundaries when longer than MaxProseChars
//  * "References" sections (link lists) are skipped
//
// Each chunk starts with a contextual header — "OWASP ASVS 5.0 > V8 Authorization >
// V8.2 ..." plus a short section summary — so a requirement like "Verify that the
// documentation defines ..." is still meaningful when retrieved on its own.
internal static partial class MarkdownChunker
{
    internal const int MaxProseChars = 2000;
    internal const int MaxSummaryChars = 500;
    private const int MinProseChars = 100;
    private const string PathSeparator = " > ";

    internal static IReadOnlyList<TextChunk> Chunk(string source, string markdown)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        ArgumentNullException.ThrowIfNull(markdown);

        var chunks = new List<TextChunk>();
        var headings = new string?[3]; // #, ##, ###
        var block = new Block();

        foreach (var rawLine in markdown.ReplaceLineEndings("\n").Split('\n'))
        {
            var line = rawLine.TrimEnd();
            var heading = HeadingRegex().Match(line);
            if (heading.Success)
            {
                FlushProse(source, headings, block, chunks);

                var level = heading.Groups["hashes"].Length;
                headings[level - 1] = Clean(heading.Groups["title"].Value);
                for (var i = level; i < headings.Length; i++)
                {
                    headings[i] = null;
                }

                block = new Block { Skip = headings[level - 1]!.Equals("References", StringComparison.OrdinalIgnoreCase) };
                continue;
            }

            if (block.Skip)
            {
                continue;
            }

            var requirement = RequirementRegex().Match(line);
            if (requirement.Success)
            {
                block.HasStructuredItems = true;
                var id = requirement.Groups["id"].Value;
                chunks.Add(CreateChunk(
                    source,
                    headings,
                    leaf: id,
                    summary: block.Summary,
                    body: $"Requirement {id} (Level {requirement.Groups["level"].Value}): {Clean(requirement.Groups["text"].Value)}"));
                continue;
            }

            var glossary = GlossaryRegex().Match(line);
            if (glossary.Success)
            {
                block.HasStructuredItems = true;
                var term = Clean(glossary.Groups["term"].Value);
                chunks.Add(CreateChunk(
                    source,
                    headings,
                    leaf: term,
                    summary: null,
                    body: $"{term}: {Clean(glossary.Groups["definition"].Value)}"));
                continue;
            }

            // Table header/separator rows of requirement tables carry no information.
            if (RequirementTableHeaderRegex().IsMatch(line) || (TableSeparatorRegex().IsMatch(line) && block.LastLineWasRequirementHeader))
            {
                block.LastLineWasRequirementHeader = RequirementTableHeaderRegex().IsMatch(line);
                continue;
            }

            block.LastLineWasRequirementHeader = false;
            block.AddProseLine(Clean(line));
        }

        FlushProse(source, headings, block, chunks);
        return chunks;
    }

    // Prose is emitted as its own chunk when the heading has no requirements/glossary
    // entries (e.g. Control Objective, Appendix C), or when a requirement section has
    // more explanatory text than fits in the one-paragraph summary.
    private static void FlushProse(string source, string?[] headings, Block block, List<TextChunk> chunks)
    {
        if (block.Skip || headings[0] is null)
        {
            return;
        }

        var paragraphs = block.Paragraphs;
        var hasMoreThanSummary = paragraphs.Count > 1;
        if (block.HasStructuredItems && !hasMoreThanSummary)
        {
            return;
        }

        var parts = SplitAtLineBoundaries(paragraphs);
        if (parts.Count == 0 || parts.Sum(p => p.Length) < MinProseChars)
        {
            return;
        }

        for (var i = 0; i < parts.Count; i++)
        {
            var leaf = parts.Count > 1 ? $"part {i + 1}/{parts.Count}" : null;
            chunks.Add(CreateChunk(source, headings, leaf, summary: null, body: parts[i]));
        }
    }

    // Splits prose into parts of at most MaxProseChars without cutting a line (a
    // markdown paragraph, bullet or table row). A table continued in a new part gets
    // its header rows repeated so the columns stay understandable.
    private static List<string> SplitAtLineBoundaries(IReadOnlyList<string> paragraphs)
    {
        var parts = new List<string>();
        var current = new StringBuilder();
        var tableHeader = new List<string>(); // header row + separator of the current table
        var tableRowIndex = -1;               // -1 = not inside a table

        foreach (var paragraph in paragraphs)
        {
            foreach (var line in paragraph.Split('\n'))
            {
                var isTableRow = line.StartsWith('|');
                tableRowIndex = isTableRow ? tableRowIndex + 1 : -1;
                if (tableRowIndex == 0)
                {
                    tableHeader.Clear();
                }

                if (tableRowIndex is 0 or 1)
                {
                    tableHeader.Add(line);
                }

                if (current.Length > 0 && current.Length + line.Length + 1 > MaxProseChars)
                {
                    parts.Add(current.ToString().Trim());
                    current.Clear();
                    if (tableRowIndex >= 2)
                    {
                        tableHeader.ForEach(h => current.AppendLine(h));
                    }
                }

                current.AppendLine(line);
            }

            tableRowIndex = -1;

            current.AppendLine();
        }

        if (current.ToString().Trim() is { Length: > 0 } last)
        {
            parts.Add(last);
        }

        return parts;
    }

    private static TextChunk CreateChunk(string source, string?[] headings, string? leaf, string? summary, string body)
    {
        var path = string.Join(PathSeparator, headings.Where(h => h is not null));
        var section = leaf is null ? path : path + PathSeparator + leaf;

        var content = new StringBuilder()
            .Append(source).Append(PathSeparator).AppendLine(path);
        if (!string.IsNullOrWhiteSpace(summary))
        {
            content.Append("Section summary: ").AppendLine(summary);
        }

        content.Append(body);
        return new TextChunk(source, section, content.ToString());
    }

    // Removes markdown noise that only dilutes embeddings: links become their text
    // (URLs are not needed for retrieval), bold markers and HTML entities are decoded.
    private static string Clean(string text)
    {
        var withoutLinks = MarkdownLinkRegex().Replace(text, "${text}");
        return WebUtility.HtmlDecode(withoutLinks.Replace("**", string.Empty)).Trim();
    }

    private static string Truncate(string text, int maxChars) =>
        text.Length <= maxChars ? text : text[..maxChars].TrimEnd() + "…";

    private sealed class Block
    {
        private readonly List<string> _paragraphs = [];
        private readonly StringBuilder _current = new();

        public bool Skip { get; init; }

        public bool HasStructuredItems { get; set; }

        public bool LastLineWasRequirementHeader { get; set; }

        // First prose paragraph of the heading — the "what is this section about".
        public string? Summary => Paragraphs.FirstOrDefault(p => !p.StartsWith('|') && !p.StartsWith('*')) is { } first
            ? Truncate(first.ReplaceLineEndings(" "), MaxSummaryChars)
            : null;

        public IReadOnlyList<string> Paragraphs
        {
            get
            {
                var all = new List<string>(_paragraphs);
                if (_current.Length > 0)
                {
                    all.Add(_current.ToString());
                }

                return all;
            }
        }

        public void AddProseLine(string line)
        {
            if (line.Length == 0)
            {
                if (_current.Length > 0)
                {
                    _paragraphs.Add(_current.ToString());
                    _current.Clear();
                }

                return;
            }

            if (_current.Length > 0)
            {
                _current.Append('\n');
            }

            _current.Append(line);
        }
    }

    [GeneratedRegex(@"^(?<hashes>#{1,3})\s+(?<title>.+)$")]
    private static partial Regex HeadingRegex();

    [GeneratedRegex(@"^\|\s*\*\*(?<id>\d+\.\d+\.\d+)\*\*\s*\|\s*(?<text>.+?)\s*\|\s*(?<level>\d)\s*\|$")]
    private static partial Regex RequirementRegex();

    [GeneratedRegex(@"^\|\s*#\s*\|\s*Description\s*\|\s*Level\s*\|$")]
    private static partial Regex RequirementTableHeaderRegex();

    [GeneratedRegex(@"^\|(\s*:?-+:?\s*\|)+$")]
    private static partial Regex TableSeparatorRegex();

    // "* **Term** – def", "* **Term** (ABBR) – def", "* **Term** or **Alias** – def",
    // "* **Term**, also called X - def": everything before the first dash followed by a
    // space is the term (upstream also has "(URI)- def", without a space before the dash).
    [GeneratedRegex(@"^[*-]\s+(?<term>\*\*[^*]+\*\*[^–—]*?)\s*[–—-]\s+(?<definition>.+)$")]
    private static partial Regex GlossaryRegex();

    [GeneratedRegex(@"\[(?<text>[^\]]*)\]\([^)]*\)")]
    private static partial Regex MarkdownLinkRegex();
}
