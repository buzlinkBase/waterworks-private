using WaterWorks.Core.Aging;
using WaterWorks.Core.Analytics;
using WaterWorks.Core.Cashiering;
using WaterWorks.Core.Common;
using WaterWorks.Core.Reports;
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

    /// <summary>What the page opens for a figure, with the same words it sends.</summary>
    [Fact]
    public async Task EachFigure_OpensAListThatAddsUpToIt()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var _ = c.L;
        var berto = await c.L.AddConsumerAsync("Berto Lim", await c.L.AddRouteAsync());
        var meter = await c.L.Meters.SaveAsync(null, new WaterWorks.Core.Registry.MeterRequest("M-2", null, "1/2", null), default);
        await c.L.Meters.AssignAsync(berto.Id, new WaterWorks.Core.Registry.AssignMeterRequest(meter.Id, new DateOnly(2026, 1, 1), 0m), default);
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        await c.L.Cashiering.ReceiveAsync(Pay(c, 100m), default);
        var wrong = await c.L.Cashiering.ReceiveAsync(Pay(c, 50m), default);
        await c.L.Cashiering.ReverseAsync(wrong.Id, new ReversePaymentRequest("Keyed twice"), default);

        var d = await Service(c).DashboardAsync(default);
        var reports = new ReportService(c.L.Uow, c.L.Time);

        var today = await reports.RunAsync("payments", new ReportQuery(From: d.Today, To: d.Today, Status: "Posted"), default);
        (today.Rows.Count, today.Totals![6]).Should().Be((d.PaymentsToday, (object)d.CollectedToday));
        (await reports.RunAsync("consumer-list", new ReportQuery(Status: "Active"), default)).Rows.Should().HaveCount(d.Consumers.Active);
        (await reports.RunAsync("consumer-list", new ReportQuery(Status: "Applicant"), default)).Rows.Should().HaveCount(d.Consumers.Applicants);
        (await reports.RunAsync("proof-list", new ReportQuery(d.Period!.Id, Status: "Posted"), default)).Rows.Should().HaveCount(d.Period.PostedBills);
        var zone = d.Period.Zones.Single(z => z.Read < z.Metered);
        (await reports.RunAsync("unread-meters", new ReportQuery(d.Period.Id, Zone: zone.Name, Status: "Not read yet"), default)).Rows.Should().HaveCount(zone.Metered - zone.Read).And.HaveCount(1);
        foreach (var (figure, amount) in new[] { ("owed", d.Outstanding), ("overdue", d.Overdue) })
            (await Service(c).RecordsAsync(AnalyticsArea.Receivables, new AnalyticsQuery(), new AnalyticsDrill(figure), default)).TotalAmount.GetValueOrDefault().Should().Be(amount, figure);
        d.RecentPayments.Single().ConsumerId.Should().Be(c.Ana.Id);
    }
}
