using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using LuminoSec.Api.Ai;
using LuminoSec.Api.Rag;

namespace LuminoSec.Api.Tests.Integration;

// Deterministic stand-in for Titan in integration tests ("hashing trick"):
// every word is hashed to one of the 1024 dimensions, word counts are then
// L2-normalized (like Titan with normalize=true). Texts sharing words get a small
// cosine distance, texts with no common word get distance 1.
//
// It understands no meaning (no synonyms, no stemming) — good enough to test the
// SQL, thresholds and fusion without AWS or cost. Semantic QUALITY of retrieval
// is measured separately against the real model (eval-rag).
internal sealed partial class HashingEmbeddingClient : IEmbeddingClient
{
    private int calls;

    public int Calls => calls;

    public Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref calls);

        var vector = new float[DocumentChunk.EmbeddingDimensions];
        foreach (Match word in WordRegex().Matches(text.ToLowerInvariant()))
        {
            vector[Bucket(word.Value)] += 1;
        }

        var norm = MathF.Sqrt(vector.Sum(v => v * v));
        if (norm == 0)
        {
            // Cosine distance is undefined for a zero vector — real Titan never
            // returns one, so neither do we.
            vector[0] = 1;
            return Task.FromResult(vector);
        }

        for (var i = 0; i < vector.Length; i++)
        {
            vector[i] /= norm;
        }

        return Task.FromResult(vector);
    }

    // SHA-256, not string.GetHashCode(): the latter is randomized per process,
    // and the tests must give the same vectors on every run and machine.
    private static int Bucket(string word) =>
        (int)(BinaryPrimitives.ReadUInt32LittleEndian(SHA256.HashData(Encoding.UTF8.GetBytes(word)))
              % DocumentChunk.EmbeddingDimensions);

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex WordRegex();
}
