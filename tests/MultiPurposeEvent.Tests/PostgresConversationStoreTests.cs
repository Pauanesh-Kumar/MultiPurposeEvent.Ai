using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using MultiPurposeEvent.Application.Abstractions;
using MultiPurposeEvent.Infrastructure.Ai;
using MultiPurposeEvent.Infrastructure.Persistence;
using Xunit;

namespace MultiPurposeEvent.Tests;

[Collection("PostgreSQL integration")]
public sealed class PostgresConversationStoreTests
{
    private static AppDbContext CreateContext()
    {
        var connection = Environment.GetEnvironmentVariable("MPE_TEST_POSTGRES")
            ?? throw new InvalidOperationException("MPE_TEST_POSTGRES is required.");
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connection, npgsql => npgsql.UseVector())
            .Options;
        return new AppDbContext(options);
    }

    [PostgresFact]
    public async Task Conversation_PersistsAcrossContexts_AndRejectsOtherUsers()
    {
        var id = Guid.NewGuid();
        var user = Guid.NewGuid();
        await using var db = CreateContext();
        await db.Database.MigrateAsync();
        try
        {
            await new PostgresConversationStore(db).SaveAsync(id, user, null,
                [new ChatMessage(ChatRole.User, "private"), new ChatMessage(ChatRole.Assistant, "answer")], CancellationToken.None);
            await using var otherContext = CreateContext();
            var store = new PostgresConversationStore(otherContext);
            var snapshot = await store.GetAsync(id, user, CancellationToken.None);
            Assert.NotNull(snapshot.Version);
            Assert.Equal(new[] { "private", "answer" }, snapshot.Messages.Select(m => m.Text));
            await Assert.ThrowsAsync<NotFoundException>(() => store.GetAsync(id, Guid.NewGuid(), CancellationToken.None));
            await Assert.ThrowsAsync<NotFoundException>(() => store.GetAsync(id, null, CancellationToken.None));
            await Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveAsync(id, Guid.NewGuid(), snapshot.Version,
                [new ChatMessage(ChatRole.User, "wrong user")], CancellationToken.None));
        }
        finally
        {
            await db.Conversations.Where(c => c.Id == id).ExecuteDeleteAsync();
        }
    }

    [PostgresFact]
    public async Task ConcurrentUpdates_OnlyOneVersionSucceeds()
    {
        var id = Guid.NewGuid();
        var user = Guid.NewGuid();
        await using var db = CreateContext();
        await db.Database.MigrateAsync();
        try
        {
            var store = new PostgresConversationStore(db);
            await store.SaveAsync(id, user, null, [new ChatMessage(ChatRole.User, "initial")], CancellationToken.None);
            var version = (await store.GetAsync(id, user, CancellationToken.None)).Version;

            async Task<bool> Update(string text)
            {
                await using var context = CreateContext();
                try
                {
                    await new PostgresConversationStore(context).SaveAsync(id, user, version,
                        [new ChatMessage(ChatRole.User, text)], CancellationToken.None);
                    return true;
                }
                catch (InvalidOperationException ex) when (ex.Message == "Conversation changed or expired; reload it and retry.")
                {
                    return false;
                }
            }

            var results = await Task.WhenAll(Update("first"), Update("second"));
            Assert.Single(results, success => success);
            var saved = await store.GetAsync(id, user, CancellationToken.None);
            Assert.Contains(Assert.Single(saved.Messages).Text, new[] { "first", "second" });
            Assert.NotEqual(version, saved.Version);
            await Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveAsync(id, user, null,
                [new ChatMessage(ChatRole.User, "duplicate")], CancellationToken.None));
        }
        finally
        {
            await db.Conversations.Where(c => c.Id == id).ExecuteDeleteAsync();
        }
    }

    [PostgresFact]
    public async Task ExpiredConversation_CannotBeReadOrUpdated()
    {
        var id = Guid.NewGuid();
        var user = Guid.NewGuid();
        await using var db = CreateContext();
        await db.Database.MigrateAsync();
        try
        {
            var store = new PostgresConversationStore(db);
            await store.SaveAsync(id, user, null, [new ChatMessage(ChatRole.User, "initial")], CancellationToken.None);
            var snapshot = await store.GetAsync(id, user, CancellationToken.None);
            await db.Conversations.Where(c => c.Id == id).ExecuteUpdateAsync(s =>
                s.SetProperty(c => c.ExpiresAt, DateTimeOffset.UtcNow.AddMinutes(-1)));
            await Assert.ThrowsAsync<NotFoundException>(() => store.GetAsync(id, user, CancellationToken.None));
            await Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveAsync(id, user, snapshot.Version,
                [new ChatMessage(ChatRole.User, "late")], CancellationToken.None));
        }
        finally
        {
            await db.Conversations.Where(c => c.Id == id).ExecuteDeleteAsync();
        }
    }

    [PostgresFact]
    public async Task Cleanup_DeletesExpiredButRetainsActiveConversations()
    {
        var expired = Guid.NewGuid();
        var active = Guid.NewGuid();
        await using var db = CreateContext();
        await db.Database.MigrateAsync();
        try
        {
            var store = new PostgresConversationStore(db);
            await store.SaveAsync(expired, null, null, [new ChatMessage(ChatRole.User, "expired")], CancellationToken.None);
            await store.SaveAsync(active, null, null, [new ChatMessage(ChatRole.User, "active")], CancellationToken.None);
            var now = DateTimeOffset.UtcNow;
            await db.Conversations.Where(c => c.Id == expired).ExecuteUpdateAsync(s =>
                s.SetProperty(c => c.ExpiresAt, now.AddMinutes(-1)));
            await ConversationCleanupService.DeleteExpiredAsync(db, now, CancellationToken.None);
            Assert.False(await db.Conversations.AnyAsync(c => c.Id == expired));
            Assert.True(await db.Conversations.AnyAsync(c => c.Id == active));
        }
        finally
        {
            await db.Conversations.Where(c => c.Id == expired || c.Id == active).ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task Save_RejectsOversizedHistoryAndMessages()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql("Host=localhost;Database=unused").Options;
        await using var db = new AppDbContext(options);
        var store = new PostgresConversationStore(db);
        var tooMany = Enumerable.Range(0, PostgresConversationStore.MaxMessages + 1)
            .Select(_ => new ChatMessage(ChatRole.User, "x")).ToList();
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveAsync(Guid.NewGuid(), null, null, tooMany, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveAsync(Guid.NewGuid(), null, null,
            [new ChatMessage(ChatRole.User, new string('x', PostgresConversationStore.MaxMessageLength + 1))], CancellationToken.None));
    }
}
