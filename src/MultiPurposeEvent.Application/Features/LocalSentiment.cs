using MediatR;
using MultiPurposeEvent.Application.Abstractions;

namespace MultiPurposeEvent.Application.Features;

public sealed record AnalyseSentimentLocalQuery(string Text) : IRequest<LocalSentiment>;

public sealed class AnalyseSentimentLocalHandler(ISentimentClassifier classifier)
    : IRequestHandler<AnalyseSentimentLocalQuery, LocalSentiment>
{
    public Task<LocalSentiment> Handle(AnalyseSentimentLocalQuery q, CancellationToken ct)
        => Task.FromResult(classifier.Predict(q.Text)
            ?? throw new InvalidOperationException("The local sentiment model is not trained yet. Call the admin train endpoint first."));
}

public sealed record TrainSentimentModelCommand : IRequest<ModelMetrics>;

public sealed class TrainSentimentModelHandler(ISentimentClassifier classifier)
    : IRequestHandler<TrainSentimentModelCommand, ModelMetrics>
{
    public Task<ModelMetrics> Handle(TrainSentimentModelCommand c, CancellationToken ct) => classifier.TrainAsync(ct);
}
