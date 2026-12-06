using System.Runtime.CompilerServices;
using MediatR;
using Microsoft.Extensions.AI;
using MultiPurposeEvent.Application.Abstractions;
using MultiPurposeEvent.Application.Common;

namespace MultiPurposeEvent.Application.Features;

// ---------- RAG question and answer ----------
public sealed record AskQuestionQuery(string Question, Guid? EventId) : IRequest<AnswerResult>;

public sealed record AnswerResult(string Answer, IReadOnlyList<Citation> Citations);

public sealed class AskQuestionHandler(IChatClient chat, RagService rag)
    : IRequestHandler<AskQuestionQuery, AnswerResult>
{
    public async Task<AnswerResult> Handle(AskQuestionQuery q, CancellationToken ct)
    {
        var (messages, citations) = await rag.PrepareAsync(q.Question, q.EventId, ct);
        var response = await chat.GetResponseAsync(messages, new ChatOptions { Temperature = 0.1f }, ct);
        return new AnswerResult(response.Text, citations);
    }
}

// ---------- Same, but streamed token by token (Server-Sent Events) ----------
public sealed record AskStreamQuery(string Question, Guid? EventId) : IStreamRequest<string>;

public sealed class AskStreamHandler(IChatClient chat, RagService rag)
    : IStreamRequestHandler<AskStreamQuery, string>
{
    public async IAsyncEnumerable<string> Handle(AskStreamQuery q, [EnumeratorCancellation] CancellationToken ct)
    {
        var (messages, _) = await rag.PrepareAsync(q.Question, q.EventId, ct);
        await foreach (var update in chat.GetStreamingResponseAsync(messages, new ChatOptions { Temperature = 0.1f }, ct))
        {
            if (!string.IsNullOrEmpty(update.Text)) yield return update.Text;
        }
    }
}
