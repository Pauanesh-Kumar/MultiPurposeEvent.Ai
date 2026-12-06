using System.ComponentModel;
using MediatR;
using ModelContextProtocol.Server;
using MultiPurposeEvent.Application.Abstractions;
using MultiPurposeEvent.Application.Features;

namespace MultiPurposeEvent.Mcp;

/// <summary>
/// The MCP (Model Context Protocol) tools this service exposes to any AI client.
/// Rules: read-only, small, typed, validated. No admin, write or training tools are exposed here on purpose.
/// Every tool reuses the same Mediator handlers as the REST API (DRY).
/// </summary>
[McpServerToolType]
public sealed class EventMcpTools(ISender sender, IEventCatalog events)
{
    [McpServerTool(Name = "search_events", Title = "Search events", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("Find upcoming events by keyword. Returns id, title, category, venue and start time.")]
    public async Task<IReadOnlyList<EventSummary>> SearchEvents(
        [Description("Keyword to search for. Use an empty string for all upcoming events.")] string text,
        [Description("Maximum number of results, 1 to 10.")] int take = 5,
        CancellationToken ct = default)
    {
        if (text.Length > 200) throw new ArgumentException("text is limited to 200 characters.");
        var found = await events.SearchAsync(text, null, Math.Clamp(take, 1, 10), ct);
        return found.Select(e => new EventSummary(e.Id, e.Title, e.Category, e.Venue, e.StartsAt)).ToList();
    }

    [McpServerTool(Name = "get_event_details", Title = "Get event details", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("Get the full details of one event by its id.")]
    public async Task<AgentEvent> GetEventDetails([Description("The event id (GUID).")] Guid eventId, CancellationToken ct = default)
    {
        var e = await events.GetAsync(eventId, ct) ?? throw new NotFoundException($"Event {eventId} not found.");
        return new AgentEvent(e.Id, e.Title, e.Category, e.Venue, e.StartsAt, e.Capacity);
    }

    [McpServerTool(Name = "get_feedback_summary", Title = "Get feedback summary", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("Sentiment statistics for an event: count, average score, positive/neutral/negative counts and top topics.")]
    public Task<FeedbackStats> GetFeedbackSummary([Description("The event id (GUID).")] Guid eventId, CancellationToken ct = default)
        => sender.Send(new GetFeedbackSummaryQuery(eventId), ct);

    [McpServerTool(Name = "ask_event_question", Title = "Ask about events (RAG)", ReadOnly = true, Idempotent = false, Destructive = false, OpenWorld = false)]
    [Description("Answer a question using only stored event information, with source citations. Says so when the answer is not known.")]
    public Task<AnswerResult> AskEventQuestion(
        [Description("The question, up to 1000 characters.")] string question,
        [Description("Optional event id to restrict the answer to one event.")] Guid? eventId = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(question) || question.Length > 1000)
            throw new ArgumentException("question is required and limited to 1000 characters.");
        return sender.Send(new AskQuestionQuery(question, eventId), ct);
    }

    [McpServerTool(Name = "classify_sentiment_local", Title = "Classify sentiment (local ML.NET)", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("Classify the sentiment of a short text with the local ML.NET model: free and fast. Returns label and confidence.")]
    public Task<LocalSentiment> ClassifySentimentLocal([Description("Text up to 2000 characters.")] string text, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 2000)
            throw new ArgumentException("text is required and limited to 2000 characters.");
        return sender.Send(new AnalyseSentimentLocalQuery(text), ct);
    }
}
