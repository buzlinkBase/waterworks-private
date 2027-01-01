using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using WaterWorks.Core.Common;
using WaterWorks.Core.Disconnections;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Disconnections;

/// <summary>Runs only when WATERWORKS_TEST_MYSQL is set; otherwise it does nothing.</summary>
public class MySqlDisconnectionSmokeTests
{
    [Fact]
    public async Task TheListAndTheOrder_WorkOnRealMySql()
    {
        if (MySqlTestDatabase.ServerConnection is null) return;

        await using var database = await MySqlTestDatabase.CreateAsync();
        await using var l = await Location.CreateAsync(database, Guid.Parse("66666666-0000-0000-0000-000000000006"));
        var c = await DisconnectionTests.SetUpAsync(l);

        var list = await l.Disconnections.GetCandidatesAsync(default);
        list.Should().ContainSingle().Which.AmountDue.Should().Be(378m);
        var disputes = new WaterWorks.Core.Disputes.DisputeService(l.Uow, l.User, l.Time, l.Adjustments);
        foreach (var term in new[] { "b-0000", c.Ana.AccountNo, c.Ana.Name.ToUpperInvariant(), "" })
            (await disputes.SearchBillsAsync(term, default)).Should().ContainSingle($"searched '{term}'").Which.Disputed.Should().BeFalse();
        var order = (await l.Disconnections.CreateOrdersAsync(new CreateOrdersRequest([c.Ana.Id], null), default)).Single();
        l.User.UserId = Guid.NewGuid();
        await l.Disconnections.ApproveAsync(order.Id, default);
        (await l.Disconnections.DisconnectAsync(order.Id, new DisconnectRequest(null, null, "Meter buried"), default)).Status.Should().Be("Disconnected");
    }

    [Fact]
    public async Task TwoPeopleRecordingTheSameCut_ChargeTheLastUsageOnce()
    {
        if (MySqlTestDatabase.ServerConnection is null) return;

        await using var database = await MySqlTestDatabase.CreateAsync();
        var tenant = Guid.Parse("66666666-0000-0000-0000-000000000007");
        await using var a = await Location.CreateAsync(database, tenant);
        await using var b = await Location.CreateAsync(database, tenant, setUp: false);
        var c = await DisconnectionTests.SetUpAsync(a);
        (await a.Disconnections.GetNoticesAsync(null, default)).Should().ContainSingle();
        var order = await DisconnectionProcessTests.ApprovedAsync(c);
        await a.Disconnections.RecordVisitAsync(order.Id, new VisitRequest(null, VisitResult.NobodyHome, null), default);
        (await b.Disconnections.GetCrewSheetAsync(default)).Should().ContainSingle();

        async Task<bool> Cut(Location l)
        {
            try { await l.Disconnections.DisconnectAsync(order.Id, new DisconnectRequest(null, 142.5m), default); return true; }
            catch (RuleException) { return false; }
        }
        (await Task.WhenAll(Cut(a), Cut(b))).Should().BeEquivalentTo([true, false]);

        a.Db.ChangeTracker.Clear();
        (await a.Db.LedgerEntries.Where(e => e.Reference == order.OrderNumber).SumAsync(e => e.Debit)).Should().Be(387m);
        await a.Disconnections.RequestReconnectionAsync(order.Id, default);
        (await a.Disconnections.UndoReconnectionRequestAsync(order.Id, default)).Status.Should().Be("Disconnected");
        (await CutReadings.UpToAsync(a.Db, [(await a.Db.MeterAssignments.SingleAsync()).Id], 2026 * 12 + 12, default)).Values.Should().Equal(142.5m);
    }

    [Fact]
    public async Task OrdersFromBeforeTheReasons_BecomeUnpaidBills_AndAreNotTakenForSettledReadings()
    {
        if (MySqlTestDatabase.ServerConnection is null) return;

        await using var database = await MySqlTestDatabase.CreateAsync();
        var tenant = Guid.Parse("66666666-0000-0000-0000-000000000008");
        Guid id;
        await using (var l = await Location.CreateAsync(database, tenant))
        {
            var c = await DisconnectionTests.SetUpAsync(l);
            var order = await DisconnectionProcessTests.ApprovedAsync(c);
            id = order.Id;
            var migrator = l.Db.GetService<IMigrator>();
            await migrator.MigrateAsync("PaymentAppPayments");
            await l.Db.Database.ExecuteSqlRawAsync("UPDATE DisconnectionOrders SET OrderState = 'Disconnected', DisconnectedOn = '2026-12-10', FinalReading = 140");
            await l.Db.Database.ExecuteSqlRawAsync("UPDATE Consumers SET ConsumerState = 'Disconnected'");
            await migrator.MigrateAsync();
        }

        await using var after = await Location.CreateAsync(database, tenant, setUp: false);
        var old = await after.Disconnections.GetAsync(id, default);
        (old.Status, old.ReasonKind, old.FinalReading, old.FinalCharge).Should().Be(("Disconnected", "UnpaidBills", 140m, 0m));
        old.Visits.Should().BeEmpty();
        (await CutReadings.LatestAsync(after.Db, (await after.Db.MeterAssignments.SingleAsync()).Id, default)).Should().BeNull();
    }
}
