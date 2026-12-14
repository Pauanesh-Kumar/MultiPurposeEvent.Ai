using Microsoft.Extensions.AI;

namespace MultiPurposeEvent.Infrastructure.Ai;

public sealed class FixedDimensionEmbeddingGenerator(
    IEmbeddingGenerator<string, Embedding<float>> innerGenerator,
    int dimensions) : DelegatingEmbeddingGenerator<string, Embedding<float>>(innerGenerator)
{
    public override Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
    {
        var requestOptions = options?.Clone() ?? new EmbeddingGenerationOptions();
        if (requestOptions.Dimensions is not null && requestOptions.Dimensions != dimensions)
            throw new InvalidOperationException($"The configured vector database requires {dimensions}-dimensional embeddings.");
        requestOptions.Dimensions = dimensions;
        return base.GenerateAsync(values, requestOptions, cancellationToken);
    }
}
