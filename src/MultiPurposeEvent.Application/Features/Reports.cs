using MediatR;
using Microsoft.Extensions.AI;
using MultiPurposeEvent.Application.Abstractions;
using MultiPurposeEvent.Application.Common;

namespace MultiPurposeEvent.Application.Features;

public sealed record GenerateEventReportQuery(Guid EventId) : IRequest<EventReport>;

public sealed record EventReport(Guid EventId, string Title, FeedbackStats Stats, string Markdown);

public sealed class GenerateEventReportHandler(IChatClient chat, IEventCatalog events, IFeedbackRepository repo)
    : IRequestHandler<GenerateEventReportQuery, EventReport>
{
    public async Task<EventReport> Handle(GenerateEventReportQuery q, CancellationToken ct)
    {
        var ev = await events.GetAsync(q.EventId, ct) ?? throw new NotFoundException($"Event {q.EventId} not found.");
        var items = await repo.ForEventAsync(q.EventId, 500, ct);
        var stats = FeedbackAnalytics.Compute(items);

        if (items.Count == 0)
            return new EventReport(ev.Id, ev.Title, stats, "No feedback has been received yet.");

        // Send the LLM short per-feedback summaries, not raw text: cheaper, safer, less personal data.
        var digest = string.Join('\n', items.OrderByDescending(f => f.CreatedAt).Take(40)
            .Select(f => $"- [{f.Sentiment}] {f.Summary}"));

        var prompt = $"""
            Event: {ev.Title} ({ev.Category}) at {ev.Venue}
            Feedback count: {stats.Count}
            Average sentiment score (-1 to 1): {stats.AverageScore}
            Sentiment counts: {string.Join(", ", stats.Sentiments.Select(kv => $"{kv.Key}={kv.Value}"))}
            Top topics: {string.Join(", ", stats.TopTopics)}

            Feedback summaries:
            {digest}
            """;

        var response = await chat.GetResponseAsync(
            [new ChatMessage(ChatRole.System, Prompts.Report), new ChatMessage(ChatRole.User, prompt)],
            new ChatOptions { Temperature = 0.3f },
            ct);

        return new EventReport(ev.Id, ev.Title, stats, response.Text);
    }
}
