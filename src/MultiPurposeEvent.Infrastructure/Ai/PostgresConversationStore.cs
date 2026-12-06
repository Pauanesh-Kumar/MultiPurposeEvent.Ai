using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using MultiPurposeEvent.Application.Abstractions;
using MultiPurposeEvent.Infrastructure.Persistence;

namespace MultiPurposeEvent.Infrastructure.Ai;

public sealed class PostgresConversationStore(AppDbContext db) : IConversationStore
{
    public const int MaxMessages = 20;
    public const int MaxMessageLength = 8000;
    public static readonly TimeSpan Retention = TimeSpan.FromDays(7);

    private sealed record StoredMessage(string Role, string Text);

    public async Task<ConversationSnapshot> GetAsync(Guid conversationId, Guid? userId, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var row = await db.Conversations.AsNoTracking().SingleOrDefaultAsync(
            c => c.Id == conversationId && c.UserId == userId && c.ExpiresAt > now, ct)
            ?? throw new NotFoundException("Conversation not found or expired.");
        var stored = JsonSerializer.Deserialize<List<StoredMessage>>(row.MessagesJson)
            ?? throw new InvalidOperationException("Stored conversation data is invalid.");
        if (stored.Count > MaxMessages || stored.Any(m => m.Text is null || m.Text.Length > MaxMessageLength ||
            (m.Role != "user" && m.Role != "assistant")))
            throw new InvalidOperationException("Stored conversation data is invalid.");
        return new ConversationSnapshot(stored.Select(m => new ChatMessage(
            m.Role == "user" ? ChatRole.User : ChatRole.Assistant, m.Text)).ToList(), row.Version);
    }

    public async Task SaveAsync(Guid conversationId, Guid? userId, Guid? expectedVersion, IReadOnlyList<ChatMessage> messages, CancellationToken ct)
    {
        if (messages.Count > MaxMessages || messages.Any(m =>
            (m.Role != ChatRole.User && m.Role != ChatRole.Assistant) || m.Text is null || m.Text.Length > MaxMessageLength))
            throw new InvalidOperationException("Conversation exceeds the supported message limits.");

        var json = JsonSerializer.Serialize(messages.Select(m => new StoredMessage(
            m.Role == ChatRole.User ? "user" : "assistant", m.Text)));
        var now = DateTimeOffset.UtcNow;
        var expiresAt = now.Add(Retention);
        var version = Guid.NewGuid();
        int affected;
        if (expectedVersion is null)
        {
            affected = await db.Database.ExecuteSqlAsync($"""
                INSERT INTO "Conversations" ("Id", "UserId", "Version", "MessagesJson", "ExpiresAt")
                VALUES ({conversationId}, {userId}, {version}, {json}, {expiresAt})
                ON CONFLICT ("Id") DO NOTHING
                """, ct);
        }
        else
        {
            affected = await db.Conversations
                .Where(c => c.Id == conversationId && c.UserId == userId && c.Version == expectedVersion && c.ExpiresAt > now)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(c => c.MessagesJson, json)
                    .SetProperty(c => c.ExpiresAt, expiresAt)
                    .SetProperty(c => c.Version, version), ct);
        }

        if (affected != 1)
            throw new InvalidOperationException("Conversation changed or expired; reload it and retry.");
    }
}
