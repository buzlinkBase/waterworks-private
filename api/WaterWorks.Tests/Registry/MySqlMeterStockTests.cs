using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using WaterWorks.Core.Applications;
using WaterWorks.Core.Deposits;
using WaterWorks.Core.Registry;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Registry;

/// <summary>Runs only when WATERWORKS_TEST_MYSQL is set; otherwise it does nothing.</summary>
public class MySqlMeterStockTests
{
    [Fact]
    public async Task WorkingMetersTakenOffBefore_GoBackInStock_ButNotThoseOfAccountsImportedClosed()
    {
        if (MySqlTestDatabase.ServerConnection is null) return;

        await using var database = await MySqlTestDatabase.CreateAsync();
        var tenant = Guid.Parse("88888888-0000-0000-0000-00000000000a");
        await using (var l = await Location.CreateAsync(database, tenant))
        {
            var day = new DateOnly(2026, 12, 1);
            var route = await l.AddRouteAsync();
            var (ana, ben, cora) = (await l.AddConsumerAsync("Ana", route), await l.AddConsumerAsync("Ben", route), await l.AddConsumerAsync("Cora", route));
            foreach (var (no, consumer) in new[] { ("TAKEN-OFF", ana), ("CLOSED-HERE", ben), ("IMPORTED-CLOSED", cora) })
            {
                var meter = await l.Meters.SaveAsync(null, new MeterRequest(no, null, null, null), default);
                await l.Meters.AssignAsync(consumer.Id, new AssignMeterRequest(meter.Id, day, 0), default);
                if (consumer == ben) await l.Closures.CloseAsync(ben.Id, new CloseAccountRequest("Moved away", null, 5m, false), default);
                else await l.Meters.UnassignAsync((await l.Consumers.GetAsync(consumer.Id, false, default)).Meters.Single().AssignmentId, new UnassignMeterRequest(day, 5), default);
            }
            await l.Db.Consumers.Where(c => c.Id == cora.Id).ExecuteUpdateAsync(s => s.SetProperty(c => c.ConsumerState, ConsumerStatus.Closed));
            await l.Db.Meters.ExecuteUpdateAsync(s => s.SetProperty(m => m.MeterState, MeterStatus.Removed));
            var migrator = l.Db.GetService<IMigrator>();
            await migrator.MigrateAsync("ConnectionFeeWaiver");
            await migrator.MigrateAsync();
        }

        await using var after = await Location.CreateAsync(database, tenant, setUp: false);
        (await after.Meters.SearchAsync(new MeterQuery(), default)).Items.ToDictionary(m => m.MeterNo, m => m.State).Should().BeEquivalentTo(
            new Dictionary<string, string> { ["TAKEN-OFF"] = "InStock", ["CLOSED-HERE"] = "InStock", ["IMPORTED-CLOSED"] = "Removed" });
        (await after.Meters.SearchAsync(new MeterQuery(Free: true), default)).Total.Should().Be(3);
    }

    [Fact]
    public async Task TheDepositsList_ReadsOnRealMySql()
    {
        if (MySqlTestDatabase.ServerConnection is null) return;

        await using var database = await MySqlTestDatabase.CreateAsync();
        await using var l = await Location.CreateAsync(database, Guid.Parse("88888888-0000-0000-0000-00000000000b"));
        var route = await l.AddRouteAsync();
        await l.AddFeeAsync("DEP", "Meter deposit", 500m, true);
        var app = await l.Applications.ApplyAsync(new ApplyRequest("Maria", null, null, null, (await l.ResidentialAsync()).Id, route.Id, null, null), default);
        await l.Applications.InspectAsync(app.Id, new InspectRequest(true, "Ready", null, null, null), default);
        l.User.UserId = Guid.NewGuid();
        await l.Applications.ApproveAsync(app.Id, default);

        (await new DepositService(l.Uow, l.Time).GetAsync(default)).Should().Match<DepositReport>(r => r.TotalNotPaid == 500 && r.TotalHeld == 0 && r.Rows.Single().Status == "NotPaid");
    }
}
