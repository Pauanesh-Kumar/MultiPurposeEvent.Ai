using Microsoft.Extensions.AI;
using MultiPurposeEvent.Application.Features;
using MultiPurposeEvent.Domain;

namespace MultiPurposeEvent.Application.Abstractions;

// Ports = interfaces the Application layer needs. Infrastructure implements them.

public interface IEventCatalog
{
    Task<EventInfo?> GetAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<EventInfo>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct);
    Task<IReadOnlyList<EventInfo>> SearchAsync(string? text, string? category, int take, CancellationToken ct);
}

public interface IFeedbackRepository
{
    Task AddAsync(Feedback feedback, CancellationToken ct);
    Task<IReadOnlyList<Feedback>> ForEventAsync(Guid eventId, int take, CancellationToken ct);
    Task<IReadOnlyList<Feedback>> LabelledAsync(int take, CancellationToken ct);
}

public interface IInteractionRepository
{
    Task AddAsync(Interaction interaction, CancellationToken ct);
    Task<IReadOnlyList<Interaction>> AllAsync(CancellationToken ct);
    Task<IReadOnlyList<Guid>> SeenEventIdsAsync(Guid userId, CancellationToken ct);
    Task<IReadOnlyList<Guid>> PopularEventIdsAsync(int take, CancellationToken ct);
}

public interface IKnowledgeStore
{
    Task ReplaceForEventAsync(Guid eventId, string source, IReadOnlyList<EmbeddedChunk> items, CancellationToken ct);
    Task<IReadOnlyList<KnowledgeHit>> SearchAsync(ReadOnlyMemory<float> query, Guid? eventId, int topK, CancellationToken ct);
}

public interface IEventRecommender
{
    Task TrainAsync(CancellationToken ct);
    Task<IReadOnlyList<Guid>> RecommendAsync(Guid userId, int count, CancellationToken ct);
}

public sealed record ConversationSnapshot(List<ChatMessage> Messages, Guid? Version);

public interface IConversationStore
{
    Task<ConversationSnapshot> GetAsync(Guid conversationId, Guid? userId, CancellationToken ct);
    Task SaveAsync(Guid conversationId, Guid? userId, Guid? expectedVersion, IReadOnlyList<ChatMessage> messages, CancellationToken ct);
}

/// <summary>Tools from external MCP (Model Context Protocol) servers, already filtered by an allowlist.</summary>
public interface IExternalToolProvider
{
    Task<IReadOnlyList<AITool>> GetToolsAsync(CancellationToken ct);
}

/// <summary>Local (free, offline) sentiment model trained with ML.NET on LLM-labelled feedback.</summary>
public interface ISentimentClassifier
{
    Task<ModelMetrics> TrainAsync(CancellationToken ct);
    LocalSentiment? Predict(string text);
}

/// <summary>Second agent engine built on Semantic Kernel (the first uses Microsoft.Extensions.AI).</summary>
public interface IEventAssistant
{
    Task<AgentReply> ChatAsync(string message, Guid? conversationId, Guid? userId, CancellationToken ct);
}
