using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MultiPurposeEvent.Application.Abstractions;
using MultiPurposeEvent.Domain;
using MultiPurposeEvent.Infrastructure.Ml;
using Xunit;

namespace MultiPurposeEvent.Tests;

public sealed class SentimentTrainingTests : IClassFixture<JwtAuthorizationTests.ApiFactory>
{
    private readonly JwtAuthorizationTests.ApiFactory _factory;

    public SentimentTrainingTests(JwtAuthorizationTests.ApiFactory factory) => _factory = factory;

    private static FakeFeedbackRepository Data(int count, bool multipleLabels)
    {
        var repository = new FakeFeedbackRepository();
        for (var i = 0; i < count; i++)
        {
            var positive = !multipleLabels || i % 2 == 0;
            repository.Saved.Add(new Feedback
            {
                Text = positive ? "excellent wonderful enjoyable event" : "awful terrible disappointing event",
                Sentiment = positive ? Sentiment.Positive : Sentiment.Negative
            });
        }
        return repository;
    }

    [Fact]
    public async Task AdminTraining_RequiresKeys_TrainsAndReloadsModelFromIsolatedTestData()
    {
        var modelPath = Path.Combine(Path.GetTempPath(), $"mpe-sentiment-test-{Guid.NewGuid():N}.zip");
        var modelConfig = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Ml:SentimentModelPath"] = modelPath
        }).Build();
        var repository = Data(60, multipleLabels: true);
        try
        {
            using var factory = _factory.WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Auth:Mode"] = "ApiKey",
                    ["Auth:ApiKeys:0"] = "test-service-key",
                    ["Admin:ApiKey"] = "test-admin-key"
                }));
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<IFeedbackRepository>();
                    services.AddScoped<IFeedbackRepository>(_ => repository);
                    services.RemoveAll<SentimentModelStore>();
                    services.AddSingleton(new SentimentModelStore(modelConfig));
                });
            });
            using var client = factory.CreateClient();
            const string trainPath = "/api/admin/ml/sentiment/train";
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync(trainPath, null)).StatusCode);
            client.DefaultRequestHeaders.Add("X-Api-Key", "test-service-key");
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync(trainPath, null)).StatusCode);
            Assert.False(File.Exists(modelPath));

            client.DefaultRequestHeaders.Add("X-Admin-Key", "test-admin-key");
            var trained = await client.PostAsync(trainPath, null);
            Assert.Equal(HttpStatusCode.OK, trained.StatusCode);
            var metrics = await trained.Content.ReadFromJsonAsync<ModelMetrics>();
            Assert.NotNull(metrics);
            Assert.Equal(60, metrics.TrainRows + metrics.TestRows);
            Assert.True(metrics.TrainRows > 0);
            Assert.True(metrics.TestRows > 0);
            Assert.InRange(metrics.Accuracy, 0, 1);
            Assert.InRange(metrics.MajorityBaseline, 0, 1);
            Assert.True(File.Exists(modelPath));

            var response = await client.PostAsJsonAsync("/api/ml/sentiment", new { text = "excellent wonderful enjoyable event" });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var prediction = await response.Content.ReadFromJsonAsync<LocalSentiment>();
            Assert.NotNull(prediction);
            Assert.Equal("Positive", prediction.Label);
            Assert.True(double.IsFinite(prediction.Confidence));

            var reloaded = new MlNetSentimentClassifier(new SentimentModelStore(modelConfig), repository);
            Assert.Equal("Negative", reloaded.Predict("awful terrible disappointing event")?.Label);
        }
        finally
        {
            if (File.Exists(modelPath)) File.Delete(modelPath);
        }
    }

    [Theory]
    [InlineData(29, true, "Need at least 30")]
    [InlineData(30, false, "at least two different sentiment labels")]
    public async Task Training_RejectsInsufficientDataWithoutCreatingModel(int count, bool multipleLabels, string message)
    {
        var modelPath = Path.Combine(Path.GetTempPath(), $"mpe-sentiment-test-{Guid.NewGuid():N}.zip");
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Ml:SentimentModelPath"] = modelPath
        }).Build();
        var classifier = new MlNetSentimentClassifier(new SentimentModelStore(config), Data(count, multipleLabels));
        try
        {
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => classifier.TrainAsync(CancellationToken.None));
            Assert.Contains(message, error.Message);
            Assert.False(File.Exists(modelPath));
        }
        finally
        {
            if (File.Exists(modelPath)) File.Delete(modelPath);
        }
    }
}
