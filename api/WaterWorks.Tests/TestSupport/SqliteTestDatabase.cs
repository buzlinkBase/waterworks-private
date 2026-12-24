using BuzlinkRepository;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using WaterWorks.Infrastructure;

namespace WaterWorks.Tests.TestSupport;

/// <summary>
/// An in-memory SQLite database, for what in-memory EF can't do: real transactions and rollbacks.
/// It lives as long as this object. Set <see cref="FailOnSave"/> to make a coming save fail.
/// </summary>
public sealed class SqliteTestDatabase : TestDatabase, IDisposable
{
    private readonly string _connection = $"Data Source=file:{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
    private readonly SqliteConnection _keepAlive;
    private readonly FailingSave _failing = new();

    public SqliteTestDatabase()
    {
        _keepAlive = new SqliteConnection(_connection);
        _keepAlive.Open();
        using var context = Create(new FakeTenantProvider(Guid.Empty));
        context.Database.EnsureCreated();
    }

    /// <summary>1: the next save fails, 2: the one after it. Saves after the failed one work again.</summary>
    public int FailOnSave { set => _failing.Countdown = value; }

    public override WaterWorksContext Create(ITenantProvider tenant)
    {
        var options = new DbContextOptionsBuilder<WaterWorksContext>()
            .UseSqlite(_connection)
            .AddWaterWorksInterceptors(tenant)
            .AddInterceptors(_failing)
            .Options;
        return new WaterWorksContext(options, tenant);
    }

    public void Dispose() => _keepAlive.Dispose();

    public sealed class SaveFailedException() : Exception("The database went away.");

    private sealed class FailingSave : SaveChangesInterceptor
    {
        public int Countdown { get; set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken token = default) =>
            Countdown > 0 && --Countdown == 0 ? throw new SaveFailedException() : ValueTask.FromResult(result);
    }
}
