using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MultiPurposeEvent.Infrastructure;
using MultiPurposeEvent.Infrastructure.Ai;
using Xunit;

namespace MultiPurposeEvent.Tests;

public sealed class LocalModelProviderTests
{
    [Fact]
    public async Task EmbeddingDimensions_AreSetWithoutMutatingCallerOptions()
    {
        var inner = new RecordingGenerator();
        using var generator = new FixedDimensionEmbeddingGenerator(inner, 1536);
        var options = new EmbeddingGenerationOptions { ModelId = "test" };
        await generator.GenerateAsync(["text"], options);
        Assert.Null(options.Dimensions);
        Assert.Equal(1536, inner.Options?.Dimensions);
        Assert.Equal("test", inner.Options?.ModelId);
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await generator.GenerateAsync(["text"], new EmbeddingGenerationOptions { Dimensions = 768 }));
    }

    [Theory]
    [InlineData("https://example.com/v1/")]
    [InlineData("http://example.com/v1/")]
    [InlineData("http://127.0.0.1:11434/")]
    public void OllamaProvider_RejectsNonLocalOrIncorrectEndpoint(string endpoint)
    {
        var configuration = Configuration(endpoint);
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddInfrastructure(configuration));
    }

    [Fact]
    public void OllamaProvider_RegistersChatAndEmbeddingServices()
    {
        using var services = new ServiceCollection().AddLogging().AddInfrastructure(Configuration("http://127.0.0.1:11434/v1/")).BuildServiceProvider();
        Assert.NotNull(services.GetRequiredService<IChatClient>());
        Assert.NotNull(services.GetRequiredService<IEmbeddingGenerator<string, Embedding<float>>>());
    }

    private static IConfiguration Configuration(string endpoint) => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["Ai:Provider"] = "Ollama", ["Ai:Endpoint"] = endpoint,
        ["Ai:ChatDeployment"] = "local-chat", ["Ai:EmbeddingDeployment"] = "local-embedding"
    }).Build();

    private sealed class RecordingGenerator : IEmbeddingGenerator<string, Embedding<float>>
    {
        public EmbeddingGenerationOptions? Options { get; private set; }
        public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
        {
            Options = options;
            return Task.FromResult(new GeneratedEmbeddings<Embedding<float>>());
        }
        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }
}
