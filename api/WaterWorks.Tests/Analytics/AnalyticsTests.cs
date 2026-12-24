using WaterWorks.Core.Aging;
using WaterWorks.Core.Analytics;
using WaterWorks.Core.Cashiering;
using WaterWorks.Core.Common;
using WaterWorks.Tests.Cashiering;

namespace WaterWorks.Tests.Analytics;

public class AnalyticsTests
{
    private static readonly DateOnly Today = new(2026, 12, 18);

    private static AnalyticsService Service(CashieringTests.Counter c) => new(c.L.Uow, new AgingService(c.L.Uow, c.L.Time), c.L.Time);

    private static ReceivePaymentRequest Pay(CashieringTests.Counter c, decimal amount) => new(c.Ana.Id, c.Cash.Id, amount, null, null, null, Guid.NewGuid().ToString());

    [Fact]
    public async Task Analytics_CountsPostedBillsAndPostedPayments_ByMonth_AndSkipsReversedOnes()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var _ = c.L;
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        await c.L.Cashiering.ReceiveAsync(Pay(c, 100m), default);
        var wrong = await c.L.Cashiering.ReceiveAsync(Pay(c, 50m), default);
        await c.L.Cashiering.ReverseAsync(wrong.Id, new ReversePaymentRequest("Mistake"), default);
        var billed = c.L.Db.Bills.Single().CurrentCharges;

        var result = await Service(c).AnalyticsAsync(new DateOnly(2026, 10, 1), Today, default);

        result.Months.Select(m => m.Month).Should().Equal("2026-10", "2026-11", "2026-12");
        var december = result.Months[^1];
        (december.Billed, december.Collected).Should().Be((billed, 100m));
        december.Efficiency.Should().Be(Math.Round(100m * 100m / billed, 1));
        result.Months[0].Efficiency.Should().BeNull("nothing was billed in October");
        result.ByChannel.Single().Amount.Should().Be(100m);
        result.ByClassification.Single().Amount.Should().Be(billed);
        result.Consumers.Active.Should().Be(1);
    }

    [Fact]
    public async Task Analytics_RefusesMoreThanThreeYears_AndAnEndBeforeTheStart()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var _ = c.L;

        var tooLong = () => Service(c).AnalyticsAsync(new DateOnly(2023, 1, 1), Today, default);
        var backwards = () => Service(c).AnalyticsAsync(Today, new DateOnly(2026, 1, 1), default);

        await tooLong.Should().ThrowAsync<RuleException>().WithMessage("*at most 36 months*");
        await backwards.Should().ThrowAsync<RuleException>();
    }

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
