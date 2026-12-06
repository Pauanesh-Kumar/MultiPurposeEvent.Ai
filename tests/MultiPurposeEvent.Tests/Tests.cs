using MultiPurposeEvent.Application.Abstractions;
using MultiPurposeEvent.Application.Common;
using MultiPurposeEvent.Application.Features;
using MultiPurposeEvent.Domain;
using Xunit;

namespace MultiPurposeEvent.Tests;

public class TextChunkerTests
{
    [Fact]
    public void Split_KeepsEveryChunkWithinTheLimit_AndLosesNoText()
    {
        var text = string.Join(' ', Enumerable.Range(1, 400).Select(i => $"Sentence number {i}."));

        var chunks = TextChunker.Split(text, maxChars: 300, overlap: 50).ToList();

        Assert.All(chunks, c => Assert.True(c.Length <= 300));
        Assert.Contains("Sentence number 1.", chunks[0]);
        Assert.Contains("Sentence number 400.", chunks[^1]);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(10, -1)]
    [InlineData(10, 10)]
    [InlineData(10, 11)]
    public void Split_RejectsInvalidChunkSettings(int maxChars, int overlap)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TextChunker.Split("some text", maxChars, overlap).ToList());
    }
}

public class FeedbackAnalyticsTests
{
    [Fact]
    public void Compute_CountsSentimentsAndRanksTopics()
    {
        var items = new List<Feedback>
        {
            new() { Sentiment = Sentiment.Positive, SentimentScore = 0.8, Topics = "speakers,food" },
            new() { Sentiment = Sentiment.Negative, SentimentScore = -0.6, Topics = "parking" },
            new() { Sentiment = Sentiment.Positive, SentimentScore = 0.6, Topics = "Speakers" }
        };

        var stats = FeedbackAnalytics.Compute(items);

        Assert.Equal(3, stats.Count);
        Assert.Equal(2, stats.Sentiments["Positive"]);
        Assert.Equal(0.27, stats.AverageScore);
        Assert.Equal("speakers", stats.TopTopics[0], ignoreCase: true);
    }
}

public class SubmitFeedbackHandlerTests
{
    private static readonly EventInfo Event = new() { Id = Guid.NewGuid(), Title = "Tech Summit" };

    [Fact]
    public async Task Handle_SavesFeedbackWithSentimentFromTheModel()
    {
        const string json = """{"sentiment":"Positive","score":0.9,"topics":["speakers"],"summary":"Loved the speakers."}""";
        var repo = new FakeFeedbackRepository();
        var handler = new SubmitFeedbackHandler(new FakeChatClient(json), repo, new FakeCatalog(Event));

        var result = await handler.Handle(new SubmitFeedbackCommand(Event.Id, null, "Great speakers!"), CancellationToken.None);

        Assert.Equal("Positive", result.Sentiment);
        Assert.Single(repo.Saved);
        Assert.Equal(Sentiment.Positive, repo.Saved[0].Sentiment);
        Assert.Equal(repo.Saved[0].Topics, string.Join(',', result.Topics));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"sentiment\":\"Positive\",\"topics\":[],\"summary\":\"Summary\"}")]
    [InlineData("{\"sentiment\":\"Unknown\",\"score\":0,\"topics\":[],\"summary\":\"Summary\"}")]
    [InlineData("{\"sentiment\":\"Positive\",\"score\":2,\"topics\":[],\"summary\":\"Summary\"}")]
    [InlineData("{\"sentiment\":\"Positive\",\"score\":0.9,\"topics\":null,\"summary\":\"Summary\"}")]
    [InlineData("{\"sentiment\":\"Positive\",\"score\":0.9,\"topics\":[],\"summary\":\"\"}")]
    public async Task Handle_RejectsInvalidAnalysisWithoutSaving(string json)
    {
        var repo = new FakeFeedbackRepository();
        var handler = new SubmitFeedbackHandler(new FakeChatClient(json), repo, new FakeCatalog(Event));

        await Assert.ThrowsAsync<AiResponseException>(() =>
            handler.Handle(new SubmitFeedbackCommand(Event.Id, null, "text"), CancellationToken.None));
        Assert.Empty(repo.Saved);
    }

    [Fact]
    public async Task Handle_ThrowsNotFound_WhenTheEventDoesNotExist()
    {
        var handler = new SubmitFeedbackHandler(new FakeChatClient("{}"), new FakeFeedbackRepository(), new FakeCatalog(null));

        await Assert.ThrowsAsync<NotFoundException>(() =>
            handler.Handle(new SubmitFeedbackCommand(Guid.NewGuid(), null, "text"), CancellationToken.None));
    }
}
