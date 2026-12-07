using System.Security.Cryptography;
using System.Text;
using LuminoSec.Api.Ai;
using Microsoft.EntityFrameworkCore;
using Pgvector;

namespace LuminoSec.Api.Rag.Ingestion;

internal sealed record SeedResult(int TotalChunks, int Inserted, int Skipped);

// Loads local markdown documents into the vector store:
// files -> MarkdownChunker -> SHA-256 -> skip already stored -> Titan embedding -> INSERT.
// Idempotent: re-running only embeds chunks whose content hash is not stored yet,
// so a second run costs nothing. Reads ONLY local files (pinned copies in the repo) —
// never downloads at runtime; see data/rag/asvs/SOURCE.md for why.
internal sealed class RagSeeder(
    LuminoSecDbContext dbContext,
    IEmbeddingClient embeddingClient,
    ILogger<RagSeeder> logger)
{
    private const int SaveBatchSize = 25;
    private const string SourceManifestFile = "SOURCE.md";

    public async Task<SeedResult> SeedAsync(string directory, string sourceName, CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(directory))
        {
            throw new DirectoryNotFoundException($"RAG source directory not found: {Path.GetFullPath(directory)}");
        }

        var files = Directory.GetFiles(directory, "*.md")
            .Where(f => !Path.GetFileName(f).Equals(SourceManifestFile, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal)
            .ToList();

        var chunks = new List<(TextChunk Chunk, string Hash)>();
        foreach (var file in files)
        {
            var markdown = await File.ReadAllTextAsync(file, cancellationToken);
            var fileChunks = MarkdownChunker.Chunk(sourceName, markdown);
            logger.LogInformation("{File}: {Count} chunks", Path.GetFileName(file), fileChunks.Count);
            chunks.AddRange(fileChunks.Select(c => (c, ComputeHash(c.Content))));
        }

        // Same text twice (e.g. repeated boilerplate) would violate the unique index.
        var unique = chunks.DistinctBy(c => c.Hash).ToList();

        var existingHashes = await dbContext.DocumentChunks
            .Select(c => c.ContentHash)
            .ToHashSetAsync(cancellationToken);

        var toInsert = unique.Where(c => !existingHashes.Contains(c.Hash)).ToList();
        logger.LogInformation(
            "{Total} chunks from {Files} files, {Existing} already stored, {New} to embed",
            unique.Count, files.Count, unique.Count - toInsert.Count, toInsert.Count);

        var inserted = 0;
        foreach (var (chunk, hash) in toInsert)
        {
            var embedding = await embeddingClient.EmbedAsync(chunk.Content, cancellationToken);

            dbContext.DocumentChunks.Add(new DocumentChunk
            {
                Source = chunk.Source,
                Section = chunk.Section,
                Content = chunk.Content,
                ContentHash = hash,
                Embedding = new Vector(embedding)
            });
            inserted++;

            // Save in batches: an interrupted run keeps its progress and the next run
            // continues where it stopped (already stored hashes are skipped).
            if (inserted % SaveBatchSize == 0)
            {
                await dbContext.SaveChangesAsync(cancellationToken);
                logger.LogInformation("Embedded and stored {Inserted}/{Total}", inserted, toInsert.Count);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return new SeedResult(unique.Count, inserted, unique.Count - inserted);
    }

    internal static string ComputeHash(string content) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));
}
