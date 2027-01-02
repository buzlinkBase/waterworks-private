using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using WaterWorks.Core.Applications;
using WaterWorks.Core.Cashiering;
using WaterWorks.Core.Deposits;
using WaterWorks.Core.Registry;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Applications;

/// <summary>Runs only when WATERWORKS_TEST_MYSQL is set; otherwise it does nothing.</summary>
public class MySqlApplicationSmokeTests
{
    [Fact]
    public async Task FeesFromBeforeTheList_KeepTheirNames_AndTheListGetsTheUsualOnes()
    {
        if (MySqlTestDatabase.ServerConnection is null) return;

        await using var database = await MySqlTestDatabase.CreateAsync();
        var tenant = Guid.Parse("66666666-0000-0000-0000-00000000000f");
        await using (var l = await Location.CreateAsync(database, tenant))
        {
            var (res, com) = (l.Db.Classifications.Single(c => c.Code == "RES").Id, l.Db.Classifications.Single(c => c.Code == "COM").Id);
            await l.AddFeeAsync("CONN", "Connection fee", 1500m, false, res);
            await l.AddFeeAsync("CONN", "Connection fee", 3000m, false, com);
            await l.AddFeeAsync("GUAR", "Guarantee", 500m, true);
            var migrator = l.Db.GetService<IMigrator>();
            await migrator.MigrateAsync("DisconnectionProcess");
            await migrator.MigrateAsync();
        }

        await using var after = await Location.CreateAsync(database, tenant, setUp: false);
        (await after.Applications.GetFeesAsync(default)).Select(f => (f.Name, f.Amount, f.IsDeposit)).Should().BeEquivalentTo(
            [("Connection fee", 1500m, false), ("Connection fee", 3000m, false), ("Guarantee", 500m, true)]);
        var types = await after.Master.GetFeeTypesAsync(default);
        types.Select(t => t.Code).Should().Contain(["CONN", "GUAR", "METER", "INSTALL", "INSPECT", "DEPOSIT"]);
        types.Should().HaveCount(7, "the second connection fee keeps a type of its own");
    }

    [Fact]
    public async Task TheWholeApplication_WorksOnRealMySql()
    {
        if (MySqlTestDatabase.ServerConnection is null) return;

        await using var database = await MySqlTestDatabase.CreateAsync();
        await using var l = await Location.CreateAsync(database, Guid.Parse("77777777-0000-0000-0000-000000000007"));
        var route = await l.AddRouteAsync();
        var residential = (await l.ResidentialAsync()).Id;
        await l.AddFeeAsync("CONN", "Connection fee", 1500m, false, null);

        var app = await l.Applications.ApplyAsync(new ApplyRequest("Maria Santos", null, null, null, residential, route.Id, null, null), default);
        await l.Applications.InspectAsync(app.Id, new InspectRequest(true, "Ready", null, null, null), default);
        l.User.UserId = Guid.NewGuid();
        var approved = await l.Applications.ApproveAsync(app.Id, default);

        await l.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        var cash = (await l.Cashiering.GetChannelsAsync(default)).Single(c => c.Code == "CASH");
        await l.Cashiering.ReceiveAsync(new ReceivePaymentRequest(approved.ConsumerId!.Value, cash.Id, 1500m, null, null, null, "k1"), default);
        var meter = await l.Meters.SaveAsync(null, new MeterRequest("M-1", null, "1/2", null), default);
        await l.Applications.InstallAsync(app.Id, new InstallRequest(meter.Id, null, 0m), default);

        (await l.Applications.ActivateAsync(app.Id, default)).Status.Should().Be("Completed");

        await l.Cashiering.ReceiveAsync(new ReceivePaymentRequest(approved.ConsumerId.Value, cash.Id, 200m, null, null, null, "k2"), default);
        var deposits = await new DepositService(l.Uow, l.Time).GetAsync(default);
        deposits.TotalAdvance.Should().Be(200m);
        deposits.Advances.Single().Should().Match<AdvanceRow>(a => a.ConsumerName == "Maria Santos" && a.Held == 200m && a.LastReceiptNo != null);
    }
}
