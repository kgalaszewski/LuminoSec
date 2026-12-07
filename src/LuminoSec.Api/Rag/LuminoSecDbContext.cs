using Microsoft.EntityFrameworkCore;

namespace LuminoSec.Api.Rag;

internal sealed class LuminoSecDbContext(DbContextOptions<LuminoSecDbContext> options) : DbContext(options)
{
    public DbSet<DocumentChunk> DocumentChunks => Set<DocumentChunk>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasPostgresExtension("vector");

        modelBuilder.Entity<DocumentChunk>(chunk =>
        {
            chunk.ToTable("document_chunks");

            chunk.Property(c => c.Source).HasMaxLength(256);
            chunk.Property(c => c.Section).HasMaxLength(512);
            chunk.Property(c => c.ContentHash).HasMaxLength(64).IsFixedLength();
            chunk.Property(c => c.Embedding).HasColumnType($"vector({DocumentChunk.EmbeddingDimensions})");

            chunk.HasIndex(c => c.ContentHash).IsUnique();

            // Approximate nearest-neighbour index for cosine distance (`<=>`),
            // matching the normalized Titan embeddings we store.
            chunk.HasIndex(c => c.Embedding)
                .HasMethod("hnsw")
                .HasOperators("vector_cosine_ops");

            // Keyword side of hybrid search: to_tsvector('english', "Content") as a
            // generated column + GIN (inverted) index: lexeme -> rows containing it.
            chunk.HasGeneratedTsVectorColumn(c => c.SearchVector, "english", c => new { c.Content })
                .HasIndex(c => c.SearchVector)
                .HasMethod("GIN");
        });
    }
}
