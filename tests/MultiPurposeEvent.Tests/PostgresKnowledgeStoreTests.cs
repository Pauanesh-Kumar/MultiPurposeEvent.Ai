using Microsoft.EntityFrameworkCore;
using MultiPurposeEvent.Application.Abstractions;
using MultiPurposeEvent.Infrastructure.Persistence;
using Xunit;

namespace MultiPurposeEvent.Tests;

public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("MPE_TEST_POSTGRES")))
            Skip = "Set MPE_TEST_POSTGRES to a dedicated pgvector test database to run integration tests.";
    }
}

[Collection("PostgreSQL integration")]
public sealed class PostgresKnowledgeStoreTests
{
    private static AppDbContext CreateContext()
    {
        var connection = Environment.GetEnvironmentVariable("MPE_TEST_POSTGRES")
            ?? throw new InvalidOperationException("MPE_TEST_POSTGRES is required.");
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connection, npgsql => npgsql.UseVector())
            .Options;
        return new AppDbContext(options);
    }

    private static EmbeddedChunk Chunk(string text, int dimension = AppDbContext.EmbeddingDimensions)
    {
        var vector = new float[dimension];
        vector[0] = 1;
        return new EmbeddedChunk(text, vector);
    }

    [PostgresFact]
    public async Task ReplacementFailure_RollsBackPreviousChunks()
    {
        var id = Guid.NewGuid();
        await using var db = CreateContext();
        await db.Database.MigrateAsync();
        try
        {
            await new PgVectorKnowledgeStore(db).ReplaceForEventAsync(id, "test", [Chunk("original")], CancellationToken.None);
            await using var failingDb = CreateContext();
            await Assert.ThrowsAsync<DbUpdateException>(() => new PgVectorKnowledgeStore(failingDb)
                .ReplaceForEventAsync(id, "test", [Chunk("invalid", 2)], CancellationToken.None));

            var saved = await db.Chunks.AsNoTracking().Where(c => c.EventId == id).Select(c => c.Text).ToListAsync();
            Assert.Equal(new[] { "original" }, saved);
        }
        finally
        {
            await db.Chunks.Where(c => c.EventId == id).ExecuteDeleteAsync();
        }
    }

    [PostgresFact]
    public async Task ConcurrentReplacements_KeepOneCompleteVersion()
    {
        var id = Guid.NewGuid();
        await using var db = CreateContext();
        await db.Database.MigrateAsync();
        try
        {
            async Task Replace(string prefix)
            {
                await using var context = CreateContext();
                await new PgVectorKnowledgeStore(context).ReplaceForEventAsync(id, "test",
                    [Chunk(prefix + "1"), Chunk(prefix + "2")], CancellationToken.None);
            }

            await Task.WhenAll(Replace("a"), Replace("b"));
            var saved = await db.Chunks.AsNoTracking().Where(c => c.EventId == id)
                .OrderBy(c => c.Text).Select(c => c.Text).ToListAsync();
            Assert.True(saved.SequenceEqual(new[] { "a1", "a2" }) || saved.SequenceEqual(new[] { "b1", "b2" }),
                $"Unexpected combined chunks: {string.Join(", ", saved)}");
        }
        finally
        {
            await db.Chunks.Where(c => c.EventId == id).ExecuteDeleteAsync();
        }
    }
}
