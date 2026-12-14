using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MultiPurposeEvent.Application.Abstractions;
using MultiPurposeEvent.Application.Features;
using Xunit;

namespace MultiPurposeEvent.Tests;

public sealed class PublicQuestionsTests : IClassFixture<JwtAuthorizationTests.ApiFactory>
{
    private readonly JwtAuthorizationTests.ApiFactory _factory;
    public PublicQuestionsTests(JwtAuthorizationTests.ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Answer_RequiresServiceKeyAndValidatesSources()
    {
        using var factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Auth:Mode"] = "Hybrid", ["Auth:ApiKeys:0"] = "test-service-key"
            }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IChatClient>();
                services.AddSingleton<IChatClient>(new FakeChatClient("General answer and source [7]."));
                services.RemoveAll<IQuestionSourceRetriever>();
                services.AddSingleton<IQuestionSourceRetriever>(new FakeRetriever());
            });
        });
        using var client = factory.CreateClient();
        var payload = new { question = "Rain?", sources = new[] { new { id = 7, title = "Rain", text = "Rain poem" } } };
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/questions/answer", payload)).StatusCode);
        client.DefaultRequestHeaders.Add("X-Api-Key", "test-service-key");
        var response = await client.PostAsJsonAsync("/api/questions/answer", payload);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("General answer and source [7].", (await response.Content.ReadFromJsonAsync<PublicQuestionResult>())?.Answer);
        var invalid = await client.PostAsJsonAsync("/api/questions/answer", new { question = "q", sources = Enumerable.Range(1, 51).Select(id => new { id, title = "t", text = "x" }) });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/agent/chat", new { message = "hello" })).StatusCode);
    }

    private sealed class FakeRetriever : IQuestionSourceRetriever
    {
        public Task<IReadOnlyList<QuestionSource>> RetrieveAsync(string question, IReadOnlyList<QuestionSource> sources, CancellationToken cancellationToken)
            => Task.FromResult(sources);
    }
}
