using MediatR;
using Microsoft.Extensions.AI;
using MultiPurposeEvent.Application.Abstractions;
using MultiPurposeEvent.Application.Common;
using MultiPurposeEvent.Domain;

namespace MultiPurposeEvent.Application.Features;

// ---------- Submit feedback + AI sentiment analysis ----------
public sealed record SubmitFeedbackCommand(Guid EventId, Guid? UserId, string Text) : IRequest<FeedbackResult>;

public sealed record FeedbackResult(Guid Id, string Sentiment, double Score, IReadOnlyList<string> Topics, string Summary);

/// <summary>Shape the LLM must return (structured output).</summary>
public sealed record LlmFeedbackAnalysis(string? Sentiment, double? Score, string[]? Topics, string? Summary);

public sealed class SubmitFeedbackHandler(IChatClient chat, IFeedbackRepository repo, IEventCatalog events)
    : IRequestHandler<SubmitFeedbackCommand, FeedbackResult>
{
    public async Task<FeedbackResult> Handle(SubmitFeedbackCommand cmd, CancellationToken ct)
    {
        _ = await events.GetAsync(cmd.EventId, ct) ?? throw new NotFoundException($"Event {cmd.EventId} not found.");

        var text = cmd.Text.Trim();
        var analysis = await AnalyseAsync(text, ct);

        if (!Enum.TryParse<Sentiment>(analysis.Sentiment, ignoreCase: true, out var sentiment)
            || !Enum.IsDefined(sentiment)
            || analysis.Score is not double score || !double.IsFinite(score) || score is < -1 or > 1
            || string.IsNullOrWhiteSpace(analysis.Summary)
            || analysis.Topics is null || analysis.Topics.Any(string.IsNullOrWhiteSpace))
            throw new AiResponseException("The AI provider returned an invalid feedback analysis.");

        var topics = analysis.Topics.Take(4).Select(t => t.Trim().ToLowerInvariant()).ToArray();
        var feedback = new Feedback
        {
            EventId = cmd.EventId,
            UserId = cmd.UserId,
            Text = text,
            Sentiment = sentiment,
            SentimentScore = score,
            Summary = analysis.Summary,
            Topics = string.Join(',', topics)
        };

        await repo.AddAsync(feedback, ct);
        return new FeedbackResult(feedback.Id, sentiment.ToString(), feedback.SentimentScore,
            topics, analysis.Summary);
    }

    private async Task<LlmFeedbackAnalysis> AnalyseAsync(string text, CancellationToken ct)
    {
        var response = await chat.GetResponseAsync<LlmFeedbackAnalysis>(
            [
                new ChatMessage(ChatRole.System, Prompts.FeedbackAnalysis),
                new ChatMessage(ChatRole.User, $"<feedback>\n{text}\n</feedback>")
            ],
            new ChatOptions { Temperature = 0.1f },
            cancellationToken: ct);

        return response.TryGetResult(out var result) && result is not null
            ? result
            : throw new AiResponseException("The AI provider returned an unreadable feedback analysis.");
    }
}

// ---------- Feedback summary (numbers only, no LLM call, cheap) ----------
public sealed record GetFeedbackSummaryQuery(Guid EventId) : IRequest<FeedbackStats>;

public sealed class GetFeedbackSummaryHandler(IFeedbackRepository repo, IEventCatalog events)
    : IRequestHandler<GetFeedbackSummaryQuery, FeedbackStats>
{
    public async Task<FeedbackStats> Handle(GetFeedbackSummaryQuery q, CancellationToken ct)
    {
        _ = await events.GetAsync(q.EventId, ct) ?? throw new NotFoundException($"Event {q.EventId} not found.");
        return FeedbackAnalytics.Compute(await repo.ForEventAsync(q.EventId, 1000, ct));
    }
}
