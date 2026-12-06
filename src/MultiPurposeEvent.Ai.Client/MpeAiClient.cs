using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace MultiPurposeEvent.Ai.Client;

// Contracts are copied here on purpose: consumers must not depend on the service's internal projects.
public sealed record FeedbackResult(Guid Id, string Sentiment, double Score, IReadOnlyList<string> Topics, string Summary);
public sealed record Citation(string Source, Guid? EventId);
public sealed record AnswerResult(string Answer, IReadOnlyList<Citation> Citations);
public sealed record AgentReply(Guid ConversationId, string Reply, IReadOnlyList<string> ToolsUsed);
public sealed record LocalSentiment(string Label, double Confidence);
public sealed record EventSummary(Guid Id, string Title, string Category, string Venue, DateTimeOffset StartsAt);

public sealed class MpeAiClientOptions
{
    public Uri BaseAddress { get; set; } = new("http://localhost:5000");
    public string? ApiKey { get; set; }
}

public interface IMpeAiClient
{
    Task<FeedbackResult> SubmitFeedbackAsync(Guid eventId, string text, Guid? userId = null, CancellationToken ct = default);
    Task<AnswerResult> AskAsync(string question, Guid? eventId = null, CancellationToken ct = default);
    Task<AgentReply> ChatAsync(string message, Guid? conversationId = null, CancellationToken ct = default);
    Task<LocalSentiment> ClassifySentimentAsync(string text, CancellationToken ct = default);
    Task<IReadOnlyList<EventSummary>> GetRecommendationsAsync(Guid userId, int count = 5, CancellationToken ct = default);
}

public sealed class MpeAiClient(HttpClient http) : IMpeAiClient
{
    public Task<FeedbackResult> SubmitFeedbackAsync(Guid eventId, string text, Guid? userId = null, CancellationToken ct = default)
        => PostAsync<FeedbackResult>("api/feedback", new { eventId, userId, text }, ct);

    public Task<AnswerResult> AskAsync(string question, Guid? eventId = null, CancellationToken ct = default)
        => PostAsync<AnswerResult>("api/ask", new { question, eventId }, ct);

    public Task<AgentReply> ChatAsync(string message, Guid? conversationId = null, CancellationToken ct = default)
        => PostAsync<AgentReply>("api/agent/chat", new { message, conversationId }, ct);

    public Task<LocalSentiment> ClassifySentimentAsync(string text, CancellationToken ct = default)
        => PostAsync<LocalSentiment>("api/ml/sentiment", new { text }, ct);

    public async Task<IReadOnlyList<EventSummary>> GetRecommendationsAsync(Guid userId, int count = 5, CancellationToken ct = default)
        => await http.GetFromJsonAsync<List<EventSummary>>($"api/users/{userId}/recommendations?count={count}", ct) ?? [];

    private async Task<T> PostAsync<T>(string url, object body, CancellationToken ct)
    {
        using var response = await http.PostAsJsonAsync(url, body, ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>(ct))!;
    }
}

public static class MpeAiClientExtensions
{
    /// <summary>services.AddMpeAiClient(o => { o.BaseAddress = new("https://ai.mycompany.com"); o.ApiKey = "..."; });</summary>
    public static IServiceCollection AddMpeAiClient(this IServiceCollection services, Action<MpeAiClientOptions> configure)
    {
        services.Configure(configure);
        services.AddHttpClient<IMpeAiClient, MpeAiClient>((sp, http) =>
        {
            var o = sp.GetRequiredService<IOptions<MpeAiClientOptions>>().Value;
            http.BaseAddress = o.BaseAddress;
            http.Timeout = TimeSpan.FromSeconds(60);
            if (!string.IsNullOrEmpty(o.ApiKey)) http.DefaultRequestHeaders.Add("X-Api-Key", o.ApiKey);
        });
        return services;
    }
}
