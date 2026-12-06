using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MultiPurposeEvent.Infrastructure.Persistence;

namespace MultiPurposeEvent.Infrastructure.Ai;

public sealed class ConversationCleanupService(IServiceScopeFactory scopes, ILogger<ConversationCleanupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var deleted = await DeleteExpiredAsync(db, DateTimeOffset.UtcNow, stoppingToken);
                if (deleted > 0) logger.LogInformation("Deleted {Count} expired conversations.", deleted);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to delete expired conversations; cleanup will retry.");
            }
        }
    }

    public static Task<int> DeleteExpiredAsync(AppDbContext db, DateTimeOffset now, CancellationToken ct)
        => db.Database.ExecuteSqlAsync($"""
            DELETE FROM "Conversations" WHERE "Id" IN
            (SELECT "Id" FROM "Conversations" WHERE "ExpiresAt" <= {now} ORDER BY "ExpiresAt" LIMIT 5000)
            """, ct);
}
