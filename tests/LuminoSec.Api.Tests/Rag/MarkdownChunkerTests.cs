using LuminoSec.Api.Rag.Ingestion;

namespace LuminoSec.Api.Tests.Rag;

public class MarkdownChunkerTests
{
    private const string Source = "OWASP ASVS 5.0";

    private const string RequirementSection = """
        # V8 Authorization

        ## V8.2 General Authorization Design

        Implementing granular authorization controls ensures that consumers can access only what has been explicitly granted to them.

        | # | Description | Level |
        | :---: | :--- | :---: |
        | **8.2.1** | Verify that the application ensures that function-level access is restricted to consumers with explicit permissions. | 1 |
        | **8.2.2** | Verify that data-specific access is restricted to mitigate [IDOR](https://example.com/idor) and BOLA. | 2 |
        """;

    [Fact]
    public void Chunk_CreatesOneChunkPerRequirement()
    {
        var chunks = MarkdownChunker.Chunk(Source, RequirementSection);

        Assert.Equal(2, chunks.Count);
        Assert.Equal("V8 Authorization > V8.2 General Authorization Design > 8.2.1", chunks[0].Section);
        Assert.Equal("V8 Authorization > V8.2 General Authorization Design > 8.2.2", chunks[1].Section);
        Assert.All(chunks, c => Assert.Equal(Source, c.Source));
    }

    [Fact]
    public void Chunk_PrependsContextualHeaderAndSectionSummary()
    {
        var chunk = MarkdownChunker.Chunk(Source, RequirementSection)[0];

        var lines = chunk.Content.Split('\n');
        Assert.Equal("OWASP ASVS 5.0 > V8 Authorization > V8.2 General Authorization Design", lines[0].TrimEnd());
        Assert.StartsWith("Section summary: Implementing granular authorization controls", lines[1]);
        Assert.StartsWith("Requirement 8.2.1 (Level 1): Verify that the application ensures", lines[2]);
    }

    [Fact]
    public void Chunk_KeepsWholeRequirementTextAndStripsLinkUrls()
    {
        var chunk = MarkdownChunker.Chunk(Source, RequirementSection)[1];

        Assert.EndsWith("Requirement 8.2.2 (Level 2): Verify that data-specific access is restricted to mitigate IDOR and BOLA.", chunk.Content);
        Assert.DoesNotContain("https://", chunk.Content);
        Assert.DoesNotContain("| # | Description", chunk.Content);
    }

    [Fact]
    public void Chunk_CreatesOneChunkPerGlossaryEntry()
    {
        const string markdown = """
            # Appendix A: Glossary

            * **Allowlist** – A list of permitted data or operations.
            * **Anti-forgery token** – A mechanism by which one or more tokens are passed in a request.
            """;

        var chunks = MarkdownChunker.Chunk(Source, markdown);

        Assert.Equal(2, chunks.Count);
        Assert.Equal("Appendix A: Glossary > Allowlist", chunks[0].Section);
        Assert.EndsWith("Allowlist: A list of permitted data or operations.", chunks[0].Content);
    }

    [Fact]
    public void Chunk_EmitsProseSectionsAndSkipsReferences()
    {
        const string markdown = """
            # V8 Authorization

            ## Control Objective

            Authorization ensures that access is granted only to permitted consumers (users, servers, and other clients) following the Principle of Least Privilege.

            ## References

            * [OWASP Authorization Cheat Sheet](https://cheatsheetseries.owasp.org/)
            """;

        var chunks = MarkdownChunker.Chunk(Source, markdown);

        var chunk = Assert.Single(chunks);
        Assert.Equal("V8 Authorization > Control Objective", chunk.Section);
        Assert.Contains("Principle of Least Privilege", chunk.Content);
    }

    [Fact]
    public void Chunk_SplitsLongProseAtLineBoundariesAndRepeatsTableHeader()
    {
        var rows = string.Join('\n', Enumerable.Range(1, 60).Select(i => $"| Algorithm-{i:D2} | Reference document number {i} for this algorithm | A |"));
        var markdown = $"""
            # Appendix C: Cryptography Standards

            ## Hash Functions

            The following table lists approved hash functions and their status for general cryptographic use cases.

            | Hash function | Reference | Status |
            | ------ | ----------- |:-:|
            {rows}
            """;

        var chunks = MarkdownChunker.Chunk(Source, markdown);

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, c => Assert.True(c.Content.Length <= MarkdownChunker.MaxProseChars + 200, $"Chunk too long: {c.Content.Length}"));
        Assert.Equal($"Appendix C: Cryptography Standards > Hash Functions > part 2/{chunks.Count}", chunks[1].Section);
        Assert.Contains("| Hash function | Reference | Status |", chunks[1].Content);

        // Every table row ends up complete in exactly one chunk — nothing is cut in half.
        for (var i = 1; i <= 60; i++)
        {
            var row = $"| Algorithm-{i:D2} | Reference document number {i} for this algorithm | A |";
            Assert.Single(chunks, c => c.Content.Contains(row));
        }
    }

    [Fact]
    public void Chunk_IsDeterministic()
    {
        var first = MarkdownChunker.Chunk(Source, RequirementSection);
        var second = MarkdownChunker.Chunk(Source, RequirementSection);

        Assert.Equal(first, second);
    }

    // Guards the real, pinned ASVS copy: if upstream formatting ever changes on an
    // update, these numbers make the regression visible before anything is embedded.
    [Fact]
    public void Chunk_RealAsvsFiles_FindsEveryRequirementAndGlossaryEntry()
    {
        var directory = Path.Combine(FindRepositoryRoot(), "data", "rag", "asvs");
        var chunks = Directory.GetFiles(directory, "0x*.md")
            .SelectMany(f => MarkdownChunker.Chunk(Source, File.ReadAllText(f)))
            .ToList();

        Assert.Equal(345, chunks.Count(c => c.Content.Contains("\nRequirement ")));
        Assert.Equal(87, chunks.Count(c => c.Section.StartsWith("Appendix A: Glossary > ")));
        Assert.All(chunks, c => Assert.True(c.Section.Length <= 512, $"Section too long: {c.Section}"));
        Assert.Equal(chunks.Count, chunks.Select(c => c.Content).Distinct().Count());
    }

    // Snapshot ("golden file") test: the exact chunker output for one real chapter is
    // committed next to this test, so the split is visible without running anything
    // (input: data/rag/asvs/0x17-V8-Authorization.md -> output: Snapshots/V8-Authorization.chunks.txt).
    // Any change to the chunking logic shows up as a readable diff in the pull request.
    // To accept an intentional change, regenerate with: $env:UPDATE_SNAPSHOTS = "1"; dotnet test
    [Fact]
    public void Chunk_V8Authorization_MatchesSnapshot()
    {
        var root = FindRepositoryRoot();
        var markdown = File.ReadAllText(Path.Combine(root, "data", "rag", "asvs", "0x17-V8-Authorization.md"));
        var snapshotPath = Path.Combine(root, "tests", "LuminoSec.Api.Tests", "Rag", "Snapshots", "V8-Authorization.chunks.txt");

        var chunks = MarkdownChunker.Chunk(Source, markdown);
        var actual = string.Join("\n\n", chunks.Select((c, i) =>
            $"===== Chunk {i + 1}/{chunks.Count} | Section: {c.Section}\n{c.Content.ReplaceLineEndings("\n")}")) + "\n";

        if (Environment.GetEnvironmentVariable("UPDATE_SNAPSHOTS") == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(snapshotPath)!);
            File.WriteAllText(snapshotPath, actual);
        }

        Assert.True(File.Exists(snapshotPath), $"Snapshot missing: {snapshotPath}. Run tests with UPDATE_SNAPSHOTS=1 to create it.");
        var expected = File.ReadAllText(snapshotPath).ReplaceLineEndings("\n");
        Assert.Equal(expected, actual);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "LuminoSec.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root (LuminoSec.slnx) not found.");
    }
}
