using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MultiPurposeEvent.Application.Abstractions;
using MultiPurposeEvent.Application.Features;
using Xunit;

namespace MultiPurposeEvent.Tests;

public sealed class ChatSentimentTests : IClassFixture<JwtAuthorizationTests.ApiFactory>
{
    private readonly JwtAuthorizationTests.ApiFactory factory;
    public ChatSentimentTests(JwtAuthorizationTests.ApiFactory factory) => this.factory = factory;

    [Theory]
    [InlineData("positive", "Positive")]
    [InlineData(" Negative ", "Negative")]
    [InlineData("Neutral", "Neutral")]
    public async Task Handler_AcceptsOnlyKnownLabels(string output, string expected)
    {
        var result = await new AnalyseChatSentimentHandler(new FakeChatClient(output)).Handle(new("sample"), default);
        Assert.Equal(expected, result.Label);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Positive or Neutral")]
    [InlineData("Unknown")]
    public async Task Handler_RejectsInvalidModelOutput(string output)
    {
        await Assert.ThrowsAsync<AiResponseException>(() => new AnalyseChatSentimentHandler(new FakeChatClient(output)).Handle(new("sample"), default));
    }

    [Fact]
    public async Task Handler_PreservesHindiAndEscapesCommentInPrompt()
    {
        const string comment = "यह कविता सुंदर है। \"उत्तम\"\nनई पंक्ति";
        using var chat = new CapturingChatClient();

        await new AnalyseChatSentimentHandler(chat).Handle(new(comment), default);

        var prompt = Assert.Single(chat.Messages, message => message.Role == ChatRole.User).Text;
        Assert.NotNull(prompt);
        Assert.Contains("यह कविता सुंदर है", prompt);
        using var json = JsonDocument.Parse(prompt);
        Assert.Equal(comment, json.RootElement.GetProperty("comment").GetString());
    }

    [Fact]
    public async Task Endpoint_RequiresServiceKeyAndReturnsOnlyLabel()
    {
        using var configured = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Auth:Mode"] = "Hybrid", ["Auth:ApiKeys:0"] = "test-service-key"
            }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IChatClient>();
                services.AddSingleton<IChatClient>(new FakeChatClient("Positive"));
            });
        });
        using var client = configured.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/sentiment/chat", new { text = "great" })).StatusCode);
        client.DefaultRequestHeaders.Add("X-Api-Key", "test-service-key");
        var response = await client.PostAsJsonAsync("/api/sentiment/chat", new { text = "great" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Positive", (await response.Content.ReadFromJsonAsync<ChatSentimentResult>())?.Label);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/sentiment/chat", new { text = "" })).StatusCode);
    }

    private sealed class CapturingChatClient : IChatClient
    {
        public IReadOnlyList<ChatMessage> Messages { get; private set; } = [];

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            Messages = messages.ToArray();
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "Positive")));
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }
}
