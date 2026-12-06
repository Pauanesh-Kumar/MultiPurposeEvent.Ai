namespace MultiPurposeEvent.Domain;

public enum Sentiment { Negative = 0, Neutral = 1, Positive = 2 }

/// <summary>Replace with (or map from) your existing MultiPurposeEvent Event entity / read model.</summary>
public sealed class EventInfo
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Venue { get; set; } = "";
    public string Category { get; set; } = "";
    public DateTimeOffset StartsAt { get; set; }
    public int Capacity { get; set; }
}

public sealed class Feedback
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid EventId { get; set; }
    public Guid? UserId { get; set; }
    public string Text { get; set; } = "";
    public Sentiment Sentiment { get; set; }
    public double SentimentScore { get; set; }      // -1.0 .. 1.0
    public string Summary { get; set; } = "";
    public string Topics { get; set; } = "";        // comma-separated
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>A booking (Score = 1) or a rating (Score = 1..5) used to train the recommender.</summary>
public sealed class Interaction
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid EventId { get; set; }
    public float Score { get; set; }
    public DateTimeOffset At { get; set; } = DateTimeOffset.UtcNow;
}
