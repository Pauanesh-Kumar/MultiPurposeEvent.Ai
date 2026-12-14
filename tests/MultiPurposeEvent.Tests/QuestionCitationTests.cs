using Microsoft.Extensions.AI;
using MultiPurposeEvent.Application.Abstractions;
using MultiPurposeEvent.Application.Features;
using Xunit;

namespace MultiPurposeEvent.Tests;

public sealed class QuestionCitationTests
{
    [Fact]
    public async Task UnknownCitation_IsRetriedWithoutAcceptingInventedSources()
    {
        var chat = new SequenceChat("False source [42]", "General answer without a citation.");
        var result = await new PublicQuestionHandler(chat, new EmptyRetriever()).Handle(new("question", []), default);
        Assert.Equal("General answer without a citation.", result.Answer);
        Assert.Empty(result.SourceIds);
        Assert.Equal(2, chat.Calls);
    }

    [Fact]
    public async Task PersistentUnknownCitation_IsRejected()
    {
        var chat = new SequenceChat("False [42]", "Again [42]");
        await Assert.ThrowsAsync<AiResponseException>(() => new PublicQuestionHandler(chat, new EmptyRetriever()).Handle(new("question", []), default));
        Assert.Equal(2, chat.Calls);
    }

    private sealed class EmptyRetriever : IQuestionSourceRetriever
    {
        public Task<IReadOnlyList<QuestionSource>> RetrieveAsync(string question, IReadOnlyList<QuestionSource> sources, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<QuestionSource>>([]);
    }

    private sealed class SequenceChat(params string[] replies) : IChatClient
    {
        public int Calls { get; private set; }
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
            => Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, replies[Calls++])));
        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }
}
