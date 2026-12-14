using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using MultiPurposeEvent.Application.Features;
using MultiPurposeEvent.Infrastructure.Persistence;
using Xunit;

namespace MultiPurposeEvent.Tests;

[Collection("PostgreSQL integration")]
public sealed class QuestionSourceRetrieverTests
{
    private static AppDbContext CreateContext()
    {
        var connection = Environment.GetEnvironmentVariable("MPE_TEST_POSTGRES")
            ?? throw new InvalidOperationException("MPE_TEST_POSTGRES is required.");
        return new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connection, npgsql => npgsql.UseVector()).Options);
    }

    [PostgresFact]
    public async Task Retrieve_RanksLimitsAndFiltersResults_AndDropsTemporaryTable()
    {
        await using var db = CreateContext();
        await db.Database.OpenConnectionAsync();
        var sources = Enumerable.Range(1, 7).Select(id => new QuestionSource(id, id == 7 ? "unrelated" : "match", "text")).Reverse().ToArray();
        var retriever = new QuestionSourceRetriever(db, new FakeEmbeddings());

        var result = await retriever.RetrieveAsync("query", sources, CancellationToken.None);

        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, result.Select(source => source.Id));
        await using var check = db.Database.GetDbConnection().CreateCommand();
        check.CommandText = "SELECT to_regclass('pg_temp.question_vectors') IS NULL";
        Assert.Equal(true, await check.ExecuteScalarAsync());
    }

    [PostgresFact]
    public async Task Retrieve_RollsBackAfterFailure_AndAllowsAnotherRequest()
    {
        await using var db = CreateContext();
        await db.Database.OpenConnectionAsync();
        var retriever = new QuestionSourceRetriever(db, new FakeEmbeddings());
        var source = new QuestionSource(1, "match", "text");
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => retriever.RetrieveAsync("query", [source, source], CancellationToken.None));
        var result = await retriever.RetrieveAsync("query", [source], CancellationToken.None);
        Assert.Equal(new[] { 1 }, result.Select(item => item.Id));
    }

    [PostgresFact]
    public async Task Retrieve_ConcurrentRequestsAreIsolated()
    {
        async Task<IReadOnlyList<QuestionSource>> Retrieve(int id)
        {
            await using var db = CreateContext();
            return await new QuestionSourceRetriever(db, new FakeEmbeddings())
                .RetrieveAsync("query", [new QuestionSource(id, "match", "text")], CancellationToken.None);
        }

        var results = await Task.WhenAll(Retrieve(10), Retrieve(20));
        Assert.Equal(10, Assert.Single(results[0]).Id);
        Assert.Equal(20, Assert.Single(results[1]).Id);
    }

    [Fact]
    public async Task Retrieve_EmptySources_DoesNotCallEmbedderOrDatabase()
    {
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql("Host=localhost;Database=unused").Options);
        var embedder = new FakeEmbeddings();
        var result = await new QuestionSourceRetriever(db, embedder).RetrieveAsync("query", [], CancellationToken.None);
        Assert.Empty(result);
        Assert.Equal(0, embedder.CallCount);
    }

    private sealed class FakeEmbeddings : IEmbeddingGenerator<string, Embedding<float>>
    {
        public int CallCount { get; private set; }

        public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
        {
            CallCount++;
            var embeddings = values.Select(value =>
            {
                var vector = new float[AppDbContext.EmbeddingDimensions];
                vector[value.StartsWith("unrelated", StringComparison.Ordinal) ? 1 : 0] = 1;
                return new Embedding<float>(vector);
            });
            return Task.FromResult(new GeneratedEmbeddings<Embedding<float>>(embeddings));
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }
}
