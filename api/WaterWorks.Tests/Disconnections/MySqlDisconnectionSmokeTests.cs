using WaterWorks.Core.Disconnections;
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
        var order = (await l.Disconnections.CreateOrdersAsync(new CreateOrdersRequest([c.Ana.Id], null), default)).Single();
        l.User.UserId = Guid.NewGuid();
        await l.Disconnections.ApproveAsync(order.Id, default);
        (await l.Disconnections.DisconnectAsync(order.Id, new DisconnectRequest(null, null), default)).Status.Should().Be("Disconnected");
    }
}
