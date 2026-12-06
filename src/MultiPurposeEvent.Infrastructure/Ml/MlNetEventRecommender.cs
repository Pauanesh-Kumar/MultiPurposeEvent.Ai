using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Trainers;
using Microsoft.Extensions.Configuration;
using MultiPurposeEvent.Application.Abstractions;

namespace MultiPurposeEvent.Infrastructure.Ml;

/// <summary>Input row. Column is named Label so the trainer's output column can be named Score.</summary>
public sealed class RatingRow
{
    public string UserId { get; set; } = "";
    public string EventId { get; set; } = "";
    public float Label { get; set; }
}

public sealed class RatingScore
{
    public float Score { get; set; }
}

/// <summary>Owns one trained model (file on disk + in-memory copy). One singleton per model.</summary>
public abstract class MlModelStore(string path)
{
    private readonly object _gate = new();
    private ITransformer? _model;

    public MLContext Ml { get; } = new(seed: 1);

    public ITransformer? Get()
    {
        lock (_gate)
        {
            if (_model is null && File.Exists(path)) _model = Ml.Model.Load(path, out _);
            return _model;
        }
    }

    public void Set(ITransformer model, DataViewSchema inputSchema)
    {
        lock (_gate)
        {
            Ml.Model.Save(model, inputSchema, path);
            _model = model;
        }
    }
}

public sealed class RecommenderModelStore(IConfiguration cfg)
    : MlModelStore(cfg["Ml:ModelPath"] ?? "recommender.zip");

public sealed class SentimentModelStore(IConfiguration cfg)
    : MlModelStore(cfg["Ml:SentimentModelPath"] ?? "sentiment.zip");

public sealed class MlNetEventRecommender(
    RecommenderModelStore store,
    IInteractionRepository interactions,
    IEventCatalog catalog) : IEventRecommender
{
    private const int MinInteractions = 20;

    public async Task TrainAsync(CancellationToken ct)
    {
        var all = await interactions.AllAsync(ct);
        if (all.Count < MinInteractions)
            throw new InvalidOperationException($"Need at least {MinInteractions} interactions to train; found {all.Count}.");

        var ml = store.Ml;
        var data = ml.Data.LoadFromEnumerable(all.Select(i => new RatingRow
        {
            UserId = i.UserId.ToString(),
            EventId = i.EventId.ToString(),
            Label = i.Score
        }));

        var pipeline = ml.Transforms.Conversion.MapValueToKey("UserKey", nameof(RatingRow.UserId))
            .Append(ml.Transforms.Conversion.MapValueToKey("EventKey", nameof(RatingRow.EventId)))
            .Append(ml.Recommendation().Trainers.MatrixFactorization(new MatrixFactorizationTrainer.Options
            {
                MatrixColumnIndexColumnName = "UserKey",
                MatrixRowIndexColumnName = "EventKey",
                LabelColumnName = nameof(RatingRow.Label),
                NumberOfIterations = 20,
                ApproximationRank = 32
            }));

        var model = await Task.Run(() => pipeline.Fit(data), ct);
        store.Set(model, data.Schema);
    }

    public async Task<IReadOnlyList<Guid>> RecommendAsync(Guid userId, int count, CancellationToken ct)
    {
        var seen = (await interactions.SeenEventIdsAsync(userId, ct)).ToHashSet();
        var candidates = (await catalog.SearchAsync(null, null, 200, ct))
            .Where(e => e.StartsAt >= DateTimeOffset.UtcNow && !seen.Contains(e.Id))
            .ToList();

        var model = store.Get();
        if (model is not null)
        {
            // PredictionEngine is not thread-safe: create one per call (use PredictionEnginePool at scale).
            var engine = store.Ml.Model.CreatePredictionEngine<RatingRow, RatingScore>(model);
            var scored = candidates
                .Select(e => (e.Id, engine.Predict(new RatingRow { UserId = userId.ToString(), EventId = e.Id.ToString() }).Score))
                .Where(x => !float.IsNaN(x.Score))
                .OrderByDescending(x => x.Score)
                .Take(count)
                .Select(x => x.Id)
                .ToList();

            if (scored.Count > 0) return scored;
        }

        // Cold start (no model, or an unknown user): fall back to the most popular upcoming events.
        var popular = await interactions.PopularEventIdsAsync(50, ct);
        var upcoming = candidates.Select(e => e.Id).ToHashSet();
        return popular.Where(upcoming.Contains).Take(count)
            .Concat(candidates.Select(e => e.Id)).Distinct().Take(count).ToList();
    }
}
