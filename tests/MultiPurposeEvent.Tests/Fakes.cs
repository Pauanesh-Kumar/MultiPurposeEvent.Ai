using Microsoft.Extensions.AI;
using MultiPurposeEvent.Application.Abstractions;
using MultiPurposeEvent.Domain;

namespace MultiPurposeEvent.Tests;

/// <summary>Returns a fixed reply, so handlers can be tested with no network and no cost.</summary>
internal sealed class FakeChatClient(string reply) : IChatClient
{
    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        => Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, reply)));

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        => throw new NotSupportedException();

    public object? GetService(Type serviceType, object? serviceKey = null) => null;
    public void Dispose() { }
}

internal sealed class FakeCatalog(EventInfo? ev) : IEventCatalog
{
    public Task<EventInfo?> GetAsync(Guid id, CancellationToken ct) => Task.FromResult(ev);
    public Task<IReadOnlyList<EventInfo>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<EventInfo>>(ev is null ? [] : [ev]);
    public Task<IReadOnlyList<EventInfo>> SearchAsync(string? text, string? category, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<EventInfo>>(ev is null ? [] : [ev]);
}

internal sealed class FakeFeedbackRepository : IFeedbackRepository
{
    public List<Feedback> Saved { get; } = [];
    public Task AddAsync(Feedback feedback, CancellationToken ct) { Saved.Add(feedback); return Task.CompletedTask; }
    public Task<IReadOnlyList<Feedback>> ForEventAsync(Guid eventId, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Feedback>>(Saved);
    public Task<IReadOnlyList<Feedback>> LabelledAsync(int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Feedback>>(Saved);
}
