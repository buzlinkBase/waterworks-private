using BuzlinkRepository;
using Microsoft.EntityFrameworkCore;
using WaterWorks.Core;
using WaterWorks.Core.Applications;
using WaterWorks.Core.Registry;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Tenancy;

/// <summary>The unit of work and the interceptors, on a database with real transactions.</summary>
public sealed class UnitOfWorkTests : IDisposable
{
    private static readonly Guid Tenant = Location.DefaultTenant;
    private readonly SqliteTestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private WaterWorksContext NewContext() => _database.Create(new FakeTenantProvider(Tenant));

    private static PaymentChannel Channel(string code) => new() { Code = code, Name = code };

    /// <summary>What is really in the database, as another request would see it.</summary>
    private async Task<List<string>> CodesAsync()
    {
        await using var db = NewContext();
        return await db.PaymentChannels.OrderBy(c => c.Code).Select(c => c.Code).ToListAsync();
    }

    // ── Commit ─────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ItCommitsAnyNumberOfTimes_WithoutHoldingATransactionOpen()
    {
        using var uow = new UnitOfWorkService(NewContext());
        uow.CurrentTransaction.Should().BeNull("a page that only reads needs no transaction");

        uow.Context.Add(Channel("A"));
        (await uow.CommitChangesAsync()).Should().BeTrue();
        uow.Repository.Add(Channel("B"));
        (await uow.CommitChangesAsync()).Should().BeTrue();
        uow.Context.Add(Channel("C"));
        uow.CommitChanges().Should().BeTrue();

        uow.CurrentTransaction.Should().BeNull();
        (await CodesAsync()).Should().Equal("A", "B", "C");
    }

    [Fact]
    public async Task AFailedCommit_Throws_AndTheNextOneWorks()
    {
        using var uow = new UnitOfWorkService(NewContext());
        _database.FailOnSave = 1;
        uow.Context.Add(Channel("A"));

        var commit = () => uow.CommitChangesAsync();
        await commit.Should().ThrowAsync<SqliteTestDatabase.SaveFailedException>();
        (await CodesAsync()).Should().BeEmpty();

        await uow.CommitChangesAsync();
        (await CodesAsync()).Should().Equal("A");
    }

    [Fact]
    public async Task ATransactionStartedByHand_IsCommittedAndClosed_AndCanBeStartedAgain()
    {
        using var uow = new UnitOfWorkService(NewContext());
        foreach (var code in new[] { "A", "B" })
        {
            await uow.BeginTransactionAsync();
            uow.Context.Add(Channel(code));
            await uow.CommitChangesAsync();
            uow.CurrentTransaction.Should().BeNull();
        }
        (await CodesAsync()).Should().Equal("A", "B");

        await uow.BeginTransactionAsync();
        uow.Context.Add(Channel("C"));
        await uow.SaveChangesAsync();
        _database.FailOnSave = 1;
        uow.Context.Add(Channel("D"));
        var commit = () => uow.CommitChangesAsync();
        await commit.Should().ThrowAsync<SqliteTestDatabase.SaveFailedException>();
        (await CodesAsync()).Should().Equal("A", "B");
    }

    // ── InTransactionAsync ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task InATransaction_AnErrorLeavesNothingBehind_AndTheUnitOfWorkStaysUsable()
    {
        using var uow = new UnitOfWorkService(NewContext());
        var work = () => uow.InTransactionAsync(async () =>
        {
            uow.Context.Add(Channel("A"));
            await uow.CommitChangesAsync(); // as another service would
            uow.Context.Add(Channel("B"));
            throw new InvalidOperationException("stop");
        });

        await work.Should().ThrowAsync<InvalidOperationException>().WithMessage("stop");
        (await CodesAsync()).Should().BeEmpty("the commit inside only saved; the outermost one commits");
        uow.Context.ChangeTracker.Entries().Should().BeEmpty();
        uow.CurrentTransaction.Should().BeNull();

        uow.Context.Add(Channel("C"));
        await uow.CommitChangesAsync();
        (await CodesAsync()).Should().Equal("C");
    }

    [Fact]
    public async Task TransactionsInsideEachOther_CommitWithTheOutermost()
    {
        using var uow = new UnitOfWorkService(NewContext());
        var committed = 0;
        uow.OnCommitChanges += (_, e) => { if (e.Success) committed++; };

        var result = await uow.InTransactionAsync(async () =>
        {
            await uow.InTransactionAsync(async () =>
            {
                uow.Context.Add(Channel("A"));
                await uow.CommitChangesAsync();
            });
            uow.CurrentTransaction.Should().NotBeNull("the inner one must not close it");
            committed.Should().Be(0);
            uow.Context.Add(Channel("B")); // saved without asking
            return 7;
        });

        (result, committed).Should().Be((7, 1));
        (await CodesAsync()).Should().Equal("A", "B");
    }

    [Fact]
    public async Task AnInnerError_UndoesTheOuterWorkToo()
    {
        using var uow = new UnitOfWorkService(NewContext());
        var work = () => uow.InTransactionAsync(async () =>
        {
            uow.Context.Add(Channel("A"));
            await uow.CommitChangesAsync();
            _database.FailOnSave = 1;
            await uow.InTransactionAsync(async () =>
            {
                uow.Context.Add(Channel("B"));
                await uow.CommitChangesAsync();
            });
        });

        await work.Should().ThrowAsync<SqliteTestDatabase.SaveFailedException>();
        (await CodesAsync()).Should().BeEmpty();
    }

    // ── The actions that save more than once ───────────────────────────────────────────────────────

    private static async Task<Guid> InspectedAsync(Location l)
    {
        var route = await l.AddRouteAsync();
        var residential = (await l.ResidentialAsync()).Id;
        var app = await l.Applications.ApplyAsync(new ApplyRequest("Maria Santos", null, null, null, residential, route.Id, null, null), default);
        await l.Applications.InspectAsync(app.Id, new InspectRequest(true, "Ready", null, null, null), default);
        l.User.UserId = Guid.NewGuid(); // someone else approves
        return app.Id;
    }

    [Fact]
    public async Task ApprovingAConnection_ThatFailsHalfway_LeavesNoConsumer_AndCanBeRepeated()
    {
        await using var l = await Location.CreateAsync(_database);
        await l.Applications.SaveFeeAsync(null, new FeeRequest("CONN", "Connection fee", 1500m, false, null, true), default);
        var id = await InspectedAsync(l);

        _database.FailOnSave = 2; // the consumer is saved, then the fees fail
        var approve = () => l.Applications.ApproveAsync(id, default);
        await approve.Should().ThrowAsync<SqliteTestDatabase.SaveFailedException>();

        await using (var db = NewContext())
        {
            (await db.Consumers.CountAsync()).Should().Be(0);
            (await db.LedgerEntries.CountAsync()).Should().Be(0);
            (await db.ServiceApplications.SingleAsync()).ApplicationState.Should().Be(ApplicationStatus.Inspected);
        }

        (await l.Applications.ApproveAsync(id, default)).Status.Should().Be("Approved");
        await using var after = NewContext();
        (await after.Consumers.CountAsync()).Should().Be(1);
        (await after.LedgerEntries.SingleAsync()).Debit.Should().Be(1500m);
    }

    [Fact]
    public async Task InstallingAMeter_ThatFailsHalfway_LeavesNoAssignment_AndCanBeRepeated()
    {
        await using var l = await Location.CreateAsync(_database);
        var id = await InspectedAsync(l);
        await l.Applications.ApproveAsync(id, default);
        var meter = await l.Meters.SaveAsync(null, new MeterRequest("M-1", null, "1/2", null), default);

        _database.FailOnSave = 2; // the meter is assigned, then the application fails
        var install = () => l.Applications.InstallAsync(id, new InstallRequest(meter.Id, null, 0m), default);
        await install.Should().ThrowAsync<SqliteTestDatabase.SaveFailedException>();

        await using (var db = NewContext())
        {
            (await db.MeterAssignments.CountAsync()).Should().Be(0);
            (await db.ServiceApplications.SingleAsync()).ApplicationState.Should().Be(ApplicationStatus.Approved);
        }

        (await l.Applications.InstallAsync(id, new InstallRequest(meter.Id, null, 0m), default)).Status.Should().Be("Installed");
        await using var after = NewContext();
        (await after.MeterAssignments.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task CopyingADiscount_ThatFailsHalfway_LeavesNoCopy()
    {
        await using var l = await Location.CreateAsync(_database);
        var type = new DiscountType { Code = "SC", Name = "Senior citizen" };
        l.Db.DiscountTypes.Add(type);
        await l.Uow.CommitChangesAsync();

        _database.FailOnSave = 2;
        var copy = () => l.Discounts.CloneTypeAsync(type.Id, default);
        await copy.Should().ThrowAsync<SqliteTestDatabase.SaveFailedException>();

        await using var db = NewContext();
        (await db.DiscountTypes.CountAsync()).Should().Be(1);
    }

    // ── Interceptors ───────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheDatesAreFilledIn_OnInsertUpdateAndDelete()
    {
        using var uow = new UnitOfWorkService(NewContext());
        var row = Channel("A");
        uow.Context.Add(row);
        await uow.CommitChangesAsync();
        (row.TenantId, row.UpdatedAt, row.DeletedAt).Should().Be((Tenant, (DateTime?)null, (DateTime?)null));
        row.CreatedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));
        var created = row.CreatedAt;

        row.Name = "Changed";
        await uow.CommitChangesAsync();
        row.CreatedAt.Should().Be(created);
        row.UpdatedAt.Should().NotBeNull();

        uow.Repository.Remove(row);
        await uow.CommitChangesAsync();
        (await CodesAsync()).Should().BeEmpty();
        await using var db = NewContext();
        (await db.PaymentChannels.IgnoreQueryFilters().SingleAsync()).DeletedAt.Should().NotBeNull("the row is hidden, not removed");
    }

    [Fact]
    public async Task AnEntityThatOptsOutOfSoftDelete_IsReallyDeleted_ButStillGetsItsDates()
    {
        await using var l = await Location.CreateAsync(_database);
        var period = await l.Periods.CreateAsync(2026, 12, default);
        var run = new BillRun { BillingPeriodId = period.Id, GeneratedAt = DateTime.UtcNow };
        run.Should().BeAssignableTo<IDisableSoftDelete>();
        l.Db.BillRuns.Add(run);
        await l.Uow.CommitChangesAsync();
        run.CreatedAt.Should().NotBe(default);

        l.Db.BillRuns.Remove(run);
        await l.Uow.CommitChangesAsync();
        (await l.Db.BillRuns.IgnoreQueryFilters().CountAsync()).Should().Be(0);
    }
}
