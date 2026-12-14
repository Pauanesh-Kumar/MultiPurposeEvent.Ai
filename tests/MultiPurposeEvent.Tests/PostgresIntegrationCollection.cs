using Microsoft.EntityFrameworkCore;
using MultiPurposeEvent.Infrastructure.Persistence;
using Xunit;

namespace MultiPurposeEvent.Tests;

[CollectionDefinition("PostgreSQL integration")]
public sealed class PostgresIntegrationCollection : ICollectionFixture<PostgresIntegrationFixture>;

public sealed class PostgresIntegrationFixture : IAsyncLifetime
{
    public async Task InitializeAsync()
    {
        var connection = Environment.GetEnvironmentVariable("MPE_TEST_POSTGRES");
        if (string.IsNullOrWhiteSpace(connection)) return;

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connection, npgsql => npgsql.UseVector())
            .Options;
        await using var db = new AppDbContext(options);
        await db.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;
}
