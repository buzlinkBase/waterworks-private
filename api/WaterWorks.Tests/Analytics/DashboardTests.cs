using WaterWorks.Core.Aging;
using WaterWorks.Core.Analytics;
using WaterWorks.Core.Cashiering;
using WaterWorks.Core.Common;
using WaterWorks.Tests.Cashiering;

namespace WaterWorks.Tests.Analytics;

public class DashboardTests
{
    private static AnalyticsService Service(CashieringTests.Counter c) => new(c.L.Uow, new AgingService(c.L.Uow, c.L.Time), c.L.Time);

    private static ReceivePaymentRequest Pay(CashieringTests.Counter c, decimal amount) => new(c.Ana.Id, c.Cash.Id, amount, null, null, null, Guid.NewGuid().ToString());

    [Fact]
    public async Task Dashboard_ShowsWhatIsOwed_TodaysCollections_AndTheOpenPeriod()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var _ = c.L;
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        await c.L.Cashiering.ReceiveAsync(Pay(c, 100m), default);

        var d = await Service(c).DashboardAsync(default);

        d.CollectedToday.Should().Be(100m);
        d.CollectedMonth.Should().Be(100m);
        d.Outstanding.Should().Be(378m); // 478.00 owed less the 100.00 paid
        d.Period!.Name.Should().Be("December 2026");
        d.Period.PostedBills.Should().Be(1);
        d.PaymentsToday.Should().Be(1);
        d.RecentPayments.Single().Amount.Should().Be(100m);
        (d.Period.Metered, d.Period.Read, d.Period.ReadPercent).Should().Be((1, 1, 100m));
        d.Period.Zones.Single().Read.Should().Be(1);
    }
}
