using System.ComponentModel;
using MediatR;
using Microsoft.Extensions.AI;
using MultiPurposeEvent.Application.Abstractions;
using MultiPurposeEvent.Application.Common;
using MultiPurposeEvent.Domain;

namespace MultiPurposeEvent.Application.Features;

// ---------- The agent: an LLM + instructions + tools + memory ----------
public sealed record AgentChatCommand(string Message, Guid? ConversationId, Guid? UserId) : IRequest<AgentReply>;

public sealed record AgentReply(Guid ConversationId, string Reply, IReadOnlyList<string> ToolsUsed);

public sealed class AgentChatHandler(
    IChatClient chat,
    IConversationStore conversations,
    IEventCatalog events,
    IFeedbackRepository feedback,
    IEventRecommender recommender,
    IExternalToolProvider externalTools,
    RagService rag) : IRequestHandler<AgentChatCommand, AgentReply>
{
    private const int MaxHistory = 20;

    public async Task<AgentReply> Handle(AgentChatCommand cmd, CancellationToken ct)
    {
        var id = cmd.ConversationId ?? Guid.NewGuid();
        var snapshot = cmd.ConversationId is null
            ? new ConversationSnapshot([], null)
            : await conversations.GetAsync(id, cmd.UserId, ct);
        var history = snapshot.Messages;
        history.Add(new ChatMessage(ChatRole.User, cmd.Message));

        // UserId is bound here (from the authenticated request), never chosen by the model.
        var tools = new EventAgentTools(events, feedback, recommender, rag, cmd.UserId);
        var toolList = new List<AITool>
        {
            AIFunctionFactory.Create(tools.SearchEvents, "search_events", "Find upcoming events by keyword."),
            AIFunctionFactory.Create(tools.GetEventDetails, "get_event_details", "Get full details of one event."),
            AIFunctionFactory.Create(tools.GetFeedbackStats, "get_feedback_stats", "Get sentiment statistics for an event."),
            AIFunctionFactory.Create(tools.SearchKnowledge, "search_knowledge", "Search event FAQs and descriptions for facts."),
            AIFunctionFactory.Create(tools.RecommendEvents, "recommend_events", "Recommend events for the current user.")
        };
        // Allow-listed tools from external MCP servers (empty unless configured).
        toolList.AddRange(await externalTools.GetToolsAsync(ct));

        var options = new ChatOptions { Temperature = 0.2f, Tools = toolList };

        var messages = new List<ChatMessage> { new(ChatRole.System, Prompts.Agent) };
        messages.AddRange(history);

        // FunctionInvokingChatClient (registered in Infrastructure) runs the tool loop for us.
        var response = await chat.GetResponseAsync(messages, options, ct);

        var used = response.Messages.SelectMany(m => m.Contents)
            .OfType<FunctionCallContent>().Select(c => c.Name).Distinct().ToList();

        history.Add(new ChatMessage(ChatRole.Assistant, response.Text));
        await conversations.SaveAsync(id, cmd.UserId, snapshot.Version, history.TakeLast(MaxHistory).ToList(), ct);

        return new AgentReply(id, response.Text, used);
    }
}

public sealed record AgentEvent(Guid Id, string Title, string Category, string Venue, DateTimeOffset StartsAt, int Capacity);

public sealed record KnowledgeSnippet(string Source, string Text);

/// <summary>Read-only tools. Keep them small, typed and safe: the model chooses when to call them.</summary>
public sealed class EventAgentTools(
    IEventCatalog events,
    IFeedbackRepository feedback,
    IEventRecommender recommender,
    RagService rag,
    Guid? userId)
{
    public async Task<IReadOnlyList<EventSummary>> SearchEvents(
        [Description("Keyword to search in titles and descriptions")] string text,
        [Description("Maximum results, 1 to 10")] int take,
        CancellationToken ct)
    {
        var found = await events.SearchAsync(text, null, Math.Clamp(take, 1, 10), ct);
        return found.Select(e => new EventSummary(e.Id, e.Title, e.Category, e.Venue, e.StartsAt)).ToList();
    }

    public async Task<AgentEvent?> GetEventDetails(
        [Description("The event id (GUID)")] Guid eventId, CancellationToken ct)
    {
        var e = await events.GetAsync(eventId, ct);
        return e is null ? null : new AgentEvent(e.Id, e.Title, e.Category, e.Venue, e.StartsAt, e.Capacity);
    }

    public async Task<FeedbackStats> GetFeedbackStats(
        [Description("The event id (GUID)")] Guid eventId, CancellationToken ct)
        => FeedbackAnalytics.Compute(await feedback.ForEventAsync(eventId, 1000, ct));

    public async Task<IReadOnlyList<KnowledgeSnippet>> SearchKnowledge(
        [Description("A question or keywords")] string question,
        [Description("Optional event id to narrow the search")] Guid? eventId,
        CancellationToken ct)
    {
        var hits = await rag.RetrieveAsync(question, eventId, 4, ct);
        return hits.Select(h => new KnowledgeSnippet(h.Source, h.Text)).ToList();
    }

    public async Task<IReadOnlyList<EventSummary>> RecommendEvents(
        [Description("How many events, 1 to 10")] int count, CancellationToken ct)
    {
        if (userId is null) return [];
        var ids = await recommender.RecommendAsync(userId.Value, Math.Clamp(count, 1, 10), ct);
        var found = await events.GetManyAsync(ids, ct);
        return found.Select(e => new EventSummary(e.Id, e.Title, e.Category, e.Venue, e.StartsAt)).ToList();
    }
}
