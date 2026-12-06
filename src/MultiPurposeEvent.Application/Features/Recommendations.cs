using MediatR;
using MultiPurposeEvent.Application.Abstractions;
using MultiPurposeEvent.Domain;

namespace MultiPurposeEvent.Application.Features;

public sealed record GetRecommendationsQuery(Guid UserId, int Count) : IRequest<IReadOnlyList<EventSummary>>;

public sealed class GetRecommendationsHandler(IEventRecommender recommender, IEventCatalog events)
    : IRequestHandler<GetRecommendationsQuery, IReadOnlyList<EventSummary>>
{
    public async Task<IReadOnlyList<EventSummary>> Handle(GetRecommendationsQuery q, CancellationToken ct)
    {
        var ids = await recommender.RecommendAsync(q.UserId, Math.Clamp(q.Count, 1, 20), ct);
        var found = (await events.GetManyAsync(ids, ct)).ToDictionary(e => e.Id);
        return ids.Where(found.ContainsKey)
            .Select(id => found[id])
            .Select(e => new EventSummary(e.Id, e.Title, e.Category, e.Venue, e.StartsAt))
            .ToList();
    }
}

public sealed record RecordInteractionCommand(Guid UserId, Guid EventId, float Score) : IRequest;

public sealed class RecordInteractionHandler(IInteractionRepository repo, IEventCatalog events)
    : IRequestHandler<RecordInteractionCommand>
{
    public async Task Handle(RecordInteractionCommand c, CancellationToken ct)
    {
        _ = await events.GetAsync(c.EventId, ct) ?? throw new NotFoundException($"Event {c.EventId} not found.");
        await repo.AddAsync(new Interaction { UserId = c.UserId, EventId = c.EventId, Score = Math.Clamp(c.Score, 0, 5) }, ct);
    }
}

public sealed record TrainRecommenderCommand : IRequest;

public sealed class TrainRecommenderHandler(IEventRecommender recommender) : IRequestHandler<TrainRecommenderCommand>
{
    public Task Handle(TrainRecommenderCommand c, CancellationToken ct) => recommender.TrainAsync(ct);
}
