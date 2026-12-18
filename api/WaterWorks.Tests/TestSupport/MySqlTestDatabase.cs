using BuzlinkRepository;
using Microsoft.EntityFrameworkCore;
using WaterWorks.Infrastructure;

namespace WaterWorks.Tests.TestSupport;

/// <summary>
/// A throwaway database on a real MySQL server, migrated from the real migrations. In-memory EF differs
/// from MySQL (case rules, decimals, constraints), so the important flows are also run against this when
/// the environment variable WATERWORKS_TEST_MYSQL holds a server connection string (no database in it).
/// </summary>
public sealed class MySqlTestDatabase : TestDatabase, IAsyncDisposable
{
    public const string EnvironmentVariable = "WATERWORKS_TEST_MYSQL";
    private readonly string _connection;

    private MySqlTestDatabase(string server)
    {
        var name = $"waterworks_it_{Guid.NewGuid():N}"[..30];
        _connection = $"{server.TrimEnd(';')};database={name}";
    }

    public static string? ServerConnection => Environment.GetEnvironmentVariable(EnvironmentVariable);

    public static async Task<MySqlTestDatabase> CreateAsync()
    {
        var database = new MySqlTestDatabase(ServerConnection!);
        await using var context = database.Create(new FakeTenantProvider(Guid.Empty));
        await context.Database.MigrateAsync();
        return database;
    }

    public override WaterWorksContext Create(ITenantProvider tenant)
    {
        var options = new DbContextOptionsBuilder<WaterWorksContext>()
            .UseWaterWorksMySql(_connection)
            .AddInterceptors(new SoftDeleteInterceptor(), new ApplyTenantInterceptor(tenant))
            .Options;
        return new WaterWorksContext(options, tenant);
    }

    public async ValueTask DisposeAsync()
    {
        await using var context = Create(new FakeTenantProvider(Guid.Empty));
        await context.Database.EnsureDeletedAsync();
    }
}
