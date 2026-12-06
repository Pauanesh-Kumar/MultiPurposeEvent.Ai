using MultiPurposeEvent.Application.Abstractions;
using MultiPurposeEvent.Domain;

namespace MultiPurposeEvent.Application.Common;

/// <summary>Deterministic numbers. The LLM writes words; code does the counting.</summary>
public static class FeedbackAnalytics
{
    public static FeedbackStats Compute(IReadOnlyList<Feedback> items)
    {
        var sentiments = Enum.GetValues<Sentiment>()
            .ToDictionary(s => s.ToString(), s => items.Count(f => f.Sentiment == s));

        var topics = items
            .SelectMany(f => f.Topics.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .GroupBy(t => t, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count())
            .Take(8)
            .Select(g => g.Key)
            .ToList();

        var average = items.Count == 0 ? 0 : Math.Round(items.Average(f => f.SentimentScore), 2);
        return new FeedbackStats(items.Count, average, sentiments, topics);
    }
}
