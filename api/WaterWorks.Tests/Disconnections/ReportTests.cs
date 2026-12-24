using WaterWorks.Core.Common;
using WaterWorks.Core.Disconnections;
using WaterWorks.Core.Reports;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Disconnections;

public class ReportTests
{
    private static ReportService Reports(Location l) => new(l.Uow, l.Time);

    [Fact]
    public async Task ReadingProgress_CountsEveryMeteredConsumer_ByZone()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var other = await c.L.AddConsumerAsync("Berto Lim", c.Route);
        var meter = await c.L.Meters.SaveAsync(null, new WaterWorks.Core.Registry.MeterRequest("M-2", null, "1/2", null), default);
        await c.L.Meters.AssignAsync(other.Id, new WaterWorks.Core.Registry.AssignMeterRequest(meter.Id, new DateOnly(2026, 1, 1), 0m), default);
        var period = c.L.Db.BillingPeriods.Single();

        var r = await Reports(c.L).RunAsync("reading-progress", new ReportQuery(period.Id), default);
        var row = r.Rows.Single();
        row[2].Should().Be(2);   // metered consumers
        row[4].Should().Be(1);   // approved
        row[7].Should().Be(1);   // not read yet
        row[8].Should().Be(50m);
        r.Totals![2].Should().Be(2);

        var unread = await Reports(c.L).RunAsync("unread-meters", new ReportQuery(period.Id), default);
        unread.Rows.Should().ContainSingle().Which[1].Should().Be("Berto Lim");
    }

    [Fact]
    public async Task BillSummary_AndCollections_AddUp()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var period = c.L.Db.BillingPeriods.Single();
        var bills = await Reports(c.L).RunAsync("bill-summary", new ReportQuery(period.Id), default);
        bills.Rows.Single()[7].Should().Be(378m);

        await c.L.Cashiering.OpenSessionAsync(new WaterWorks.Core.Cashiering.OpenSessionRequest(0m), default);
        await c.L.Cashiering.ReceiveAsync(new WaterWorks.Core.Cashiering.ReceivePaymentRequest(c.Ana.Id, c.Cash.Id, 100m, null, null, null, Guid.NewGuid().ToString()), default);
        var col = await Reports(c.L).RunAsync("collections", new ReportQuery(null, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)), default);
        col.Totals![3].Should().Be(100m);
    }

    [Fact]
    public async Task Disconnected_ListsWhoIsCutOff_WithWhatTheyOwe()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var order = (await c.L.Disconnections.CreateOrdersAsync(new CreateOrdersRequest([c.Ana.Id], null), default)).Single();
        c.L.User.UserId = Guid.Parse("aaaaaaaa-2222-2222-2222-222222222222"); c.L.User.Name = "manager@example.com";
        await c.L.Disconnections.ApproveAsync(order.Id, default);
        await c.L.Disconnections.DisconnectAsync(order.Id, new DisconnectRequest(new DateOnly(2026, 12, 15), null, "Meter buried"), default);

        var r = await Reports(c.L).RunAsync("disconnected", new ReportQuery(), default);
        var row = r.Rows.Single();
        (row[1], row[7], row[9]).Should().Be(("Ana Reyes", 3, 378m));
    }

    [Fact]
    public async Task APeriodReport_NeedsAPeriod_AndAnUnknownReportIsNotFound()
    {
        await using var l = await Location.CreateAsync();
        var none = () => Reports(l).RunAsync("bill-summary", new ReportQuery(), default);
        await none.Should().ThrowAsync<RuleException>().WithMessage("*Choose the billing period*");
        var unknown = () => Reports(l).RunAsync("nope", new ReportQuery(), default);
        await unknown.Should().ThrowAsync<NotFoundException>();
        var file = await Reports(l).ExportAsync("adjustments", new ReportQuery(), default);
        file.FileName.Should().StartWith("adjustments-").And.EndWith(".xlsx");
        file.Content.Length.Should().BeGreaterThan(1000);
    }
}
