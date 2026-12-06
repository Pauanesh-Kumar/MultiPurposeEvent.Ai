using System.ComponentModel;
using Microsoft.Extensions.AI;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using Microsoft.SemanticKernel.Connectors.OpenAI;
using MultiPurposeEvent.Application.Abstractions;
using MultiPurposeEvent.Application.Common;
using MultiPurposeEvent.Application.Features;

namespace MultiPurposeEvent.Infrastructure.Ai;

/// <summary>
/// Semantic Kernel plugin. It only delegates to EventAgentTools, so the business logic stays in one place (DRY)
/// and the same tools serve both engines: Microsoft.Extensions.AI and Semantic Kernel.
/// </summary>
public sealed class SkEventPlugin(EventAgentTools tools)
{
    [KernelFunction("search_events"), Description("Find upcoming events by keyword.")]
    public Task<IReadOnlyList<EventSummary>> SearchEvents(
        [Description("Keyword to search in titles and descriptions")] string text,
        [Description("Maximum results, 1 to 10")] int take,
        CancellationToken ct) => tools.SearchEvents(text, take, ct);

    [KernelFunction("get_event_details"), Description("Get full details of one event.")]
    public Task<AgentEvent?> GetEventDetails([Description("The event id (GUID)")] Guid eventId, CancellationToken ct)
        => tools.GetEventDetails(eventId, ct);

    [KernelFunction("get_feedback_stats"), Description("Get sentiment statistics for an event.")]
    public Task<FeedbackStats> GetFeedbackStats([Description("The event id (GUID)")] Guid eventId, CancellationToken ct)
        => tools.GetFeedbackStats(eventId, ct);

    [KernelFunction("search_knowledge"), Description("Search event FAQs and descriptions for facts.")]
    public Task<IReadOnlyList<KnowledgeSnippet>> SearchKnowledge(
        [Description("A question or keywords")] string question,
        [Description("Optional event id to narrow the search")] Guid? eventId,
        CancellationToken ct) => tools.SearchKnowledge(question, eventId, ct);

    [KernelFunction("recommend_events"), Description("Recommend events for the current user.")]
    public Task<IReadOnlyList<EventSummary>> RecommendEvents([Description("How many events, 1 to 10")] int count, CancellationToken ct)
        => tools.RecommendEvents(count, ct);
}

public sealed class SemanticKernelAssistant(
    IServiceProvider services,
    IChatCompletionService chat,
    IConversationStore conversations,
    IEventCatalog events,
    IFeedbackRepository feedback,
    IEventRecommender recommender,
    RagService rag) : IEventAssistant
{
    public async Task<AgentReply> ChatAsync(string message, Guid? conversationId, Guid? userId, CancellationToken ct)
    {
        var id = conversationId ?? Guid.NewGuid();

        // A Kernel is cheap to create: one per request so the plugin can carry this request's user id.
        var kernel = new Kernel(services);
        kernel.Plugins.AddFromObject(new SkEventPlugin(new EventAgentTools(events, feedback, recommender, rag, userId)), "events");

        var snapshot = conversationId is null
            ? new ConversationSnapshot([], null)
            : await conversations.GetAsync(id, userId, ct);
        var previous = snapshot.Messages;
        var history = new ChatHistory(Prompts.Agent);
        foreach (var m in previous)
        {
            if (m.Role == ChatRole.User) history.AddUserMessage(m.Text);
            else if (m.Role == ChatRole.Assistant) history.AddAssistantMessage(m.Text);
        }
        history.AddUserMessage(message);

        var settings = new OpenAIPromptExecutionSettings
        {
            Temperature = 0.2,
            FunctionChoiceBehavior = FunctionChoiceBehavior.Auto()   // the model decides which plugin function to call
        };

        var result = await chat.GetChatMessageContentAsync(history, settings, kernel, ct);
        var reply = result.Content ?? "";

        var used = history.SelectMany(m => m.Items)
            .OfType<Microsoft.SemanticKernel.FunctionCallContent>()
            .Select(c => c.FunctionName ?? "")
            .Where(n => n.Length > 0).Distinct().ToList();

        previous.Add(new ChatMessage(ChatRole.User, message));
        previous.Add(new ChatMessage(ChatRole.Assistant, reply));
        await conversations.SaveAsync(id, userId, snapshot.Version, previous.TakeLast(20).ToList(), ct);

        return new AgentReply(id, reply, used);
    }
}
