using Microsoft.EntityFrameworkCore;
using MultiPurposeEvent.Application.Abstractions;
using MultiPurposeEvent.Domain;
using Pgvector;
using Pgvector.EntityFrameworkCore;

namespace MultiPurposeEvent.Infrastructure.Persistence;

public sealed class EventCatalog(AppDbContext db) : IEventCatalog
{
    public Task<EventInfo?> GetAsync(Guid id, CancellationToken ct)
        => db.Events.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct);

    public async Task<IReadOnlyList<EventInfo>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
        => await db.Events.AsNoTracking().Where(e => ids.Contains(e.Id)).ToListAsync(ct);

    public async Task<IReadOnlyList<EventInfo>> SearchAsync(string? text, string? category, int take, CancellationToken ct)
    {
        var q = db.Events.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(text))
        {
            // Escape LIKE wildcards so user input cannot widen the search.
            var safe = text.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
            q = q.Where(e => EF.Functions.ILike(e.Title, $"%{safe}%") || EF.Functions.ILike(e.Description, $"%{safe}%"));
        }

        if (!string.IsNullOrWhiteSpace(category))
            q = q.Where(e => e.Category == category);

        return await q.OrderBy(e => e.StartsAt).Take(take).ToListAsync(ct);
    }
}

public sealed class FeedbackRepository(AppDbContext db) : IFeedbackRepository
{
    public async Task AddAsync(Feedback feedback, CancellationToken ct)
    {
        db.Feedbacks.Add(feedback);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<Feedback>> ForEventAsync(Guid eventId, int take, CancellationToken ct)
        => await db.Feedbacks.AsNoTracking()
            .Where(f => f.EventId == eventId)
            .OrderByDescending(f => f.CreatedAt)
            .Take(take)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Feedback>> LabelledAsync(int take, CancellationToken ct)
        => await db.Feedbacks.AsNoTracking()
            .OrderByDescending(f => f.CreatedAt)
            .Take(take)
            .ToListAsync(ct);
}

public sealed class InteractionRepository(AppDbContext db) : IInteractionRepository
{
    public async Task AddAsync(Interaction interaction, CancellationToken ct)
    {
        db.Interactions.Add(interaction);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<Interaction>> AllAsync(CancellationToken ct)
        => await db.Interactions.AsNoTracking().ToListAsync(ct);

    public async Task<IReadOnlyList<Guid>> SeenEventIdsAsync(Guid userId, CancellationToken ct)
        => await db.Interactions.AsNoTracking().Where(i => i.UserId == userId)
            .Select(i => i.EventId).Distinct().ToListAsync(ct);

    public async Task<IReadOnlyList<Guid>> PopularEventIdsAsync(int take, CancellationToken ct)
        => await db.Interactions.AsNoTracking()
            .GroupBy(i => i.EventId)
            .OrderByDescending(g => g.Count())
            .Take(take)
            .Select(g => g.Key)
            .ToListAsync(ct);
}

public sealed class PgVectorKnowledgeStore(AppDbContext db) : IKnowledgeStore
{
    public async Task ReplaceForEventAsync(Guid eventId, string source, IReadOnlyList<EmbeddedChunk> items, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var lockKey = $"{eventId:D}:{source}";
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))", ct);
        await db.Chunks.Where(c => c.EventId == eventId && c.Source == source).ExecuteDeleteAsync(ct);

        db.Chunks.AddRange(items.Select(i => new ChunkRow
        {
            EventId = eventId,
            Source = source,
            Text = i.Text,
            Embedding = new Vector(i.Vector)
        }));
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task<IReadOnlyList<KnowledgeHit>> SearchAsync(ReadOnlyMemory<float> query, Guid? eventId, int topK, CancellationToken ct)
    {
        var q = new Vector(query);
        var rows = db.Chunks.AsNoTracking().AsQueryable();
        if (eventId is not null) rows = rows.Where(c => c.EventId == eventId);

        return await rows
            .OrderBy(c => c.Embedding.CosineDistance(q))
            .Take(topK)
            .Select(c => new KnowledgeHit(c.EventId, c.Source, c.Text, c.Embedding.CosineDistance(q)))
            .ToListAsync(ct);
    }
}
