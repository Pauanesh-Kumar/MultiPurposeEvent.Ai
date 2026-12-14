using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MultiPurposeEvent.Application.Abstractions;
using Xunit;

namespace MultiPurposeEvent.Tests;

public sealed class SentimentApiContractTests : IClassFixture<JwtAuthorizationTests.ApiFactory>
{
    private readonly JwtAuthorizationTests.ApiFactory _factory;

    public SentimentApiContractTests(JwtAuthorizationTests.ApiFactory factory) => _factory = factory;

    private sealed class FakeClassifier(LocalSentiment? prediction) : ISentimentClassifier
    {
        public Task<ModelMetrics> TrainAsync(CancellationToken ct) => throw new NotSupportedException();
        public LocalSentiment? Predict(string text) => prediction;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ApiKeySentiment_ReturnsExpectedWireContract(bool trained)
    {
        using var factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Auth:Mode"] = "ApiKey",
                ["Auth:ApiKeys:0"] = "test-service-key"
            }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ISentimentClassifier>();
                services.AddScoped<ISentimentClassifier>(_ => new FakeClassifier(trained ? new LocalSentiment("Positive", 0.9) : null));
            });
        });
        using var client = factory.CreateClient();
        var unauthorized = await client.PostAsJsonAsync("/api/ml/sentiment", new { text = "good" });
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);

        client.DefaultRequestHeaders.Add("X-Api-Key", "test-service-key");
        var response = await client.PostAsJsonAsync("/api/ml/sentiment", new { text = "good" });
        Assert.Equal(trained ? HttpStatusCode.OK : HttpStatusCode.Conflict, response.StatusCode);
        if (trained)
        {
            var prediction = await response.Content.ReadFromJsonAsync<LocalSentiment>();
            Assert.NotNull(prediction);
            Assert.Equal("Positive", prediction.Label);
            Assert.Equal(0.9, prediction.Confidence);
        }
        else
        {
            var content = await response.Content.ReadAsStringAsync();
            Assert.Contains("not trained", content);
        }
    }

    [Fact]
    public async Task HybridMode_ServiceKeyPermitsSentimentButNotUserRoutes_WhileJwtAuthenticatesUser()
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
                services.RemoveAll<ISentimentClassifier>();
                services.AddScoped<ISentimentClassifier>(_ => new FakeClassifier(new LocalSentiment("Positive", 0.9)));
            });
        });
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/ml/sentiment", new { text = "good" })).StatusCode);
        client.DefaultRequestHeaders.Add("X-Api-Key", "test-service-key");
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/ml/sentiment", new { text = "good" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/agent/chat", new { message = "hello" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync("/api/admin/recommender/train", null)).StatusCode);

        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _factory.Token());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync("/api/admin/recommender/train", null)).StatusCode);
    }
}
