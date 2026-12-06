using Microsoft.Extensions.AI;
using MultiPurposeEvent.Application.Abstractions;

namespace MultiPurposeEvent.Application.Common;

/// <summary>Retrieval step of RAG (Retrieval-Augmented Generation): embed, search, build the prompt.</summary>
public sealed class RagService(IEmbeddingGenerator<string, Embedding<float>> embedder, IKnowledgeStore store)
{
    private const double MaxCosineDistance = 0.6;

    public async Task<IReadOnlyList<KnowledgeHit>> RetrieveAsync(string question, Guid? eventId, int topK, CancellationToken ct)
    {
        var vector = await embedder.GenerateVectorAsync(question, cancellationToken: ct);
        var hits = await store.SearchAsync(vector, eventId, topK, ct);
        return hits.Where(h => h.Distance <= MaxCosineDistance).ToList();
    }

    public async Task<(List<ChatMessage> Messages, IReadOnlyList<Citation> Citations)> PrepareAsync(
        string question, Guid? eventId, CancellationToken ct)
    {
        var hits = await RetrieveAsync(question, eventId, topK: 5, ct);

        var context = hits.Count == 0
            ? "(no relevant context found)"
            : string.Join("\n---\n", hits.Select((h, i) => $"[{i + 1}] ({h.Source}) {h.Text}"));

        var messages = new List<ChatMessage>
        {
            new(ChatRole.System, Prompts.Rag),
            new(ChatRole.User, $"<context>\n{context}\n</context>\n<question>\n{question}\n</question>")
        };

        var citations = hits.Select(h => new Citation(h.Source, h.EventId)).Distinct().ToList();
        return (messages, citations);
    }
}
