using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.AI;
using MultiPurposeEvent.Application.Abstractions;
using MultiPurposeEvent.Application.Features;

namespace MultiPurposeEvent.Infrastructure.Persistence;

public sealed class QuestionSourceRetriever(
    AppDbContext db,
    IEmbeddingGenerator<string, Embedding<float>> embedder) : IQuestionSourceRetriever
{
    public async Task<IReadOnlyList<QuestionSource>> RetrieveAsync(string question, IReadOnlyList<QuestionSource> sources, CancellationToken cancellationToken)
    {
        if (sources.Count == 0) return [];
        var inputs = new[] { question }.Concat(sources.Select(source => source.Title + "\n" + source.Text)).ToArray();
        var embeddings = await embedder.GenerateAsync(inputs, cancellationToken: cancellationToken);
        if (embeddings.Count != inputs.Length || embeddings.Any(item => item.Vector.Length != AppDbContext.EmbeddingDimensions || item.Vector.ToArray().Any(value => !float.IsFinite(value))))
            throw new InvalidOperationException("The embedding model returned invalid vectors or an unexpected dimension.");

        await db.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.Database.ExecuteSqlRawAsync("CREATE TEMP TABLE question_vectors (id integer PRIMARY KEY, embedding vector(1536) NOT NULL) ON COMMIT DROP", cancellationToken);
            var connection = db.Database.GetDbConnection();
            foreach (var (source, embedding) in sources.Zip(embeddings.Skip(1)))
            {
                await using var insert = connection.CreateCommand();
                insert.Transaction = db.Database.CurrentTransaction!.GetDbTransaction();
                insert.CommandText = "INSERT INTO question_vectors (id, embedding) VALUES (@id, CAST(@embedding AS vector))";
                var id = insert.CreateParameter(); id.ParameterName = "id"; id.Value = source.Id; insert.Parameters.Add(id);
                var vector = insert.CreateParameter(); vector.ParameterName = "embedding"; vector.Value = FormatVector(embedding.Vector); insert.Parameters.Add(vector);
                await insert.ExecuteNonQueryAsync(cancellationToken);
            }

            var selected = new List<int>();
            await using (var search = connection.CreateCommand())
            {
                search.Transaction = db.Database.CurrentTransaction!.GetDbTransaction();
                search.CommandText = "SELECT id FROM question_vectors WHERE embedding <=> CAST(@query AS vector) <= 0.6 ORDER BY embedding <=> CAST(@query AS vector), id LIMIT 5";
                var vector = search.CreateParameter(); vector.ParameterName = "query"; vector.Value = FormatVector(embeddings[0].Vector); search.Parameters.Add(vector);
                await using var reader = await search.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken)) selected.Add(reader.GetInt32(0));
            }
            await transaction.CommitAsync(cancellationToken);
            var byId = sources.ToDictionary(source => source.Id);
            return selected.Select(id => byId[id]).ToArray();
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    private static string FormatVector(ReadOnlyMemory<float> vector) =>
        "[" + string.Join(",", vector.ToArray().Select(value => value.ToString("R", CultureInfo.InvariantCulture))) + "]";
}
