using WaterWorks.Core.Applications;
using WaterWorks.Core.Cashiering;
using WaterWorks.Core.Registry;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Applications;

/// <summary>Runs only when WATERWORKS_TEST_MYSQL is set; otherwise it does nothing.</summary>
public class MySqlApplicationSmokeTests
{
    [Fact]
    public async Task TheWholeApplication_WorksOnRealMySql()
    {
        if (MySqlTestDatabase.ServerConnection is null) return;

        await using var database = await MySqlTestDatabase.CreateAsync();
        await using var l = await Location.CreateAsync(database, Guid.Parse("77777777-0000-0000-0000-000000000007"));
        var route = await l.AddRouteAsync();
        var residential = (await l.ResidentialAsync()).Id;
        await l.Applications.SaveFeeAsync(null, new FeeRequest("CONN", "Connection fee", 1500m, false, null, true), default);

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
    }
}
