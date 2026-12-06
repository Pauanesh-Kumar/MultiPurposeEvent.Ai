namespace MultiPurposeEvent.Application.Abstractions;

public sealed record EventSummary(Guid Id, string Title, string Category, string Venue, DateTimeOffset StartsAt);

public sealed record FeedbackStats(
    int Count,
    double AverageScore,
    IReadOnlyDictionary<string, int> Sentiments,
    IReadOnlyList<string> TopTopics);

public sealed record KnowledgeHit(Guid? EventId, string Source, string Text, double Distance);

public sealed record EmbeddedChunk(string Text, ReadOnlyMemory<float> Vector);

public sealed record Citation(string Source, Guid? EventId);

public sealed record LocalSentiment(string Label, double Confidence);

/// <summary>Honest evaluation: accuracy must beat the majority-class baseline to be worth anything.</summary>
public sealed record ModelMetrics(int TrainRows, int TestRows, double Accuracy, double MajorityBaseline);

public sealed class NotFoundException(string message) : Exception(message);

public sealed class AiResponseException(string message) : Exception(message);
