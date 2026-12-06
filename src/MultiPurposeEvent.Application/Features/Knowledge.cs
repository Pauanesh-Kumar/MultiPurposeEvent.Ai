using MediatR;
using Microsoft.Extensions.AI;
using MultiPurposeEvent.Application.Abstractions;
using MultiPurposeEvent.Application.Common;

namespace MultiPurposeEvent.Application.Features;

/// <summary>Ingestion: event text, chunk, embed, store in the vector database.</summary>
public sealed record IngestEventKnowledgeCommand(Guid EventId) : IRequest<int>;

public sealed class IngestEventKnowledgeHandler(
    IEventCatalog events,
    IEmbeddingGenerator<string, Embedding<float>> embedder,
    IKnowledgeStore store) : IRequestHandler<IngestEventKnowledgeCommand, int>
{
    public async Task<int> Handle(IngestEventKnowledgeCommand cmd, CancellationToken ct)
    {
        var ev = await events.GetAsync(cmd.EventId, ct) ?? throw new NotFoundException($"Event {cmd.EventId} not found.");

        var text = $"""
            {ev.Title}
            Category: {ev.Category}
            Venue: {ev.Venue}
            Starts: {ev.StartsAt:f}
            Capacity: {ev.Capacity}

            {ev.Description}
            """;

        var chunks = TextChunker.Split(text).ToList();
        var embeddings = await embedder.GenerateAsync(chunks, cancellationToken: ct);
        var items = chunks.Zip(embeddings, (t, e) => new EmbeddedChunk(t, e.Vector)).ToList();

        await store.ReplaceForEventAsync(ev.Id, "event-details", items, ct);
        return items.Count;
    }
}
