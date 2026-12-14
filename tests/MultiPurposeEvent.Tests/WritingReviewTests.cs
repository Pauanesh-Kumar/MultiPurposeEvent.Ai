using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MultiPurposeEvent.Application.Features;
using Xunit;

namespace MultiPurposeEvent.Tests;

public sealed class WritingReviewTests : IClassFixture<JwtAuthorizationTests.ApiFactory>
{
    private readonly JwtAuthorizationTests.ApiFactory _factory;

    public WritingReviewTests(JwtAuthorizationTests.ApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Review_RequiresKey_ValidatesInput_AndReturnsSuggestion()
    {
        using var factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Auth:Mode"] = "Hybrid",
                ["Auth:ApiKeys:0"] = "test-service-key"
            }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IChatClient>();
                services.AddSingleton<IChatClient>(new FakeChatClient("Consider a shorter sentence."));
            });
        });
        using var client = factory.CreateClient();
        var denied = await client.PostAsJsonAsync("/api/writing/review", new { text = "A draft" });
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);

        client.DefaultRequestHeaders.Add("X-Api-Key", "test-service-key");
        var invalid = await client.PostAsJsonAsync("/api/writing/review", new { text = new string('a', 20001) });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var response = await client.PostAsJsonAsync("/api/writing/review", new { text = "A draft" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Consider a shorter sentence.", (await response.Content.ReadFromJsonAsync<WritingReviewResult>())?.Suggestion);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/agent/chat", new { message = "hello" })).StatusCode);
    }

    [Fact]
    public async Task Review_RejectsEmptyModelOutput()
    {
        var handler = new ReviewWritingHandler(new FakeChatClient("  "));
        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.Handle(new ReviewWritingCommand("draft"), default));
    }
}
