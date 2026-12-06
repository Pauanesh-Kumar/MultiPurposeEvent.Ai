using Microsoft.EntityFrameworkCore;
using MultiPurposeEvent.Domain;
using Pgvector;

namespace MultiPurposeEvent.Infrastructure.Persistence;

/// <summary>Persistence model for a knowledge chunk (kept out of Domain: it depends on pgvector).</summary>
public sealed class ChunkRow
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? EventId { get; set; }
    public string Source { get; set; } = "";
    public string Text { get; set; } = "";
    public Vector Embedding { get; set; } = null!;
}

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    // Must match the embedding model's dimension (text-embedding-3-small = 1536).
    public const int EmbeddingDimensions = 1536;

    public DbSet<EventInfo> Events => Set<EventInfo>();
    public DbSet<Feedback> Feedbacks => Set<Feedback>();
    public DbSet<Interaction> Interactions => Set<Interaction>();
    public DbSet<ChunkRow> Chunks => Set<ChunkRow>();
    public DbSet<ConversationRow> Conversations => Set<ConversationRow>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasPostgresExtension("vector");

        b.Entity<Feedback>().HasIndex(x => x.EventId);
        b.Entity<Interaction>().HasIndex(x => new { x.UserId, x.EventId });
        b.Entity<ConversationRow>().HasIndex(x => x.ExpiresAt);

        b.Entity<ChunkRow>(e =>
        {
            e.Property(x => x.Embedding).HasColumnType($"vector({EmbeddingDimensions})");
            e.HasIndex(x => x.Embedding).HasMethod("hnsw").HasOperators("vector_cosine_ops");
            e.HasIndex(x => x.EventId);
        });
    }
}
