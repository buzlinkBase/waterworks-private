using WaterWorks.Core.Cashiering;
using WaterWorks.Core.Common;
using WaterWorks.Core.Reports;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.Cashiering;

namespace WaterWorks.Tests.Reports;

public class ConsumerLedgerTests
{
    private static ReportService Service(CashieringTests.Counter c) => new(c.L.Uow, c.L.Time);

    private static ReceivePaymentRequest Pay(CashieringTests.Counter c, decimal amount) => new(c.Ana.Id, c.Cash.Id, amount, null, null, null, Guid.NewGuid().ToString());

    [Fact]
    public async Task TheLedgerReport_ListsEveryLine_WithARunningBalance()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var _ = c.L;
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        await c.L.Cashiering.ReceiveAsync(Pay(c, 400m), default);
        var report = await Service(c).RunAsync("ledger", new ReportQuery(ConsumerId: c.Ana.Id), default);

        var balance = report.Columns.ToList().IndexOf("Balance");
        report.Rows.Should().HaveCountGreaterThan(2);
        report.Rows[^1][balance].Should().Be(78m);
        report.Totals![balance].Should().Be(78m);
        report.Subtitle.Should().Contain("owes 78.00");
        Service(c).Catalog.Single(i => i.Key == "ledger").NeedsConsumer.Should().BeTrue();
    }

    [Fact]
    public async Task TheOtherReports_RunAndAgreeWithThePayments()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var _ = c.L;
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        await c.L.Cashiering.ReceiveAsync(Pay(c, 400m), default);
        var period = c.L.Db.BillingPeriods.Select(p => p.Id).First();

        var register = await Service(c).RunAsync("payments", new ReportQuery(), default);
        register.Rows.Should().ContainSingle();
        register.Totals![register.Columns.ToList().IndexOf("Amount")].Should().Be(400m);

        var byClass = await Service(c).RunAsync("revenue-by-class", new ReportQuery(PeriodId: period), default);
        byClass.Totals![byClass.Columns.ToList().IndexOf("Current charges")].Should().Be(378m);

        (await Service(c).RunAsync("top-consumption", new ReportQuery(PeriodId: period), default)).Rows.Should().NotBeEmpty();
        await Service(c).RunAsync("zero-consumption", new ReportQuery(PeriodId: period), default);
    }

    [Fact]
    public async Task TheLedger_ShowsEachBill_WithWhatWasPaidOnIt_AndWhatIsLeft()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var _ = c.L;
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        var first = await c.L.Cashiering.ReceiveAsync(Pay(c, 400m), default);   // 100.00 opening balance first, then 300.00 of the bill
        var report = await Service(c).RunAsync("consumer-ledger", new ReportQuery(ConsumerId: c.Ana.Id), default);

        var row = report.Rows.Single();
        var columns = report.Columns.ToList();
        object? At(string name) => row[columns.IndexOf(name)];
        At("Period").Should().Be("December 2026");
        At("Current charges").Should().Be(378m);
        At("Previous balance").Should().Be(100m);
        At("Amount paid").Should().Be(300m);
        At("OR no.").Should().Be(first.ReceiptNumber);
        At("Balance left").Should().Be(78m);
        report.Subtitle.Should().Contain("owes 78.00");

        var second = await c.L.Cashiering.ReceiveAsync(Pay(c, 78m), default);
        var settled = await Service(c).RunAsync("consumer-ledger", new ReportQuery(ConsumerId: c.Ana.Id), default);
        settled.Rows.Single()[columns.IndexOf("Balance left")].Should().Be(0m);
        settled.Rows.Single()[columns.IndexOf("Amount paid")].Should().Be(378m);
        settled.Rows.Single()[columns.IndexOf("OR no.")].Should().Be($"{first.ReceiptNumber}, {second.ReceiptNumber}");
        settled.Totals![columns.IndexOf("Amount paid")].Should().Be(378m);
    }

    [Fact]
    public async Task TheLedger_SeparatesMaintenanceVatAndDiscounts_AndTheTotalsLineUp()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var _ = c.L;
        var bill = c.L.Db.Bills.Single(b => b.ConsumerId == c.Ana.Id);
        void Line(BillLineKind kind, string description, decimal amount) =>
            c.L.Db.BillLines.Add(new BillLine { Id = Guid.NewGuid(), BillId = bill.Id, Kind = kind, Description = description, Quantity = 1, Rate = amount, Amount = amount });
        Line(BillLineKind.Surcharge, "Meter Maintenance Fee", 25m);
        Line(BillLineKind.Surcharge, "E-VAT (12%)", 45.36m);
        Line(BillLineKind.Surcharge, "Garbage fee", 10m);
        Line(BillLineKind.EarlyPayment, "Early payment incentive", -5m);
        Line(BillLineKind.Discount, "Senior citizen", -3m);
        await c.L.Db.SaveChangesAsync();

        var report = await Service(c).RunAsync("consumer-ledger", new ReportQuery(ConsumerId: c.Ana.Id), default);

        var columns = report.Columns.ToList();
        report.Rows.Single().Should().HaveCount(columns.Count);
        report.Totals.Should().HaveCount(columns.Count);
        foreach (var (name, amount) in new[] { ("Maintenance fee", 25m), ("E-VAT", 45.36m), ("Other surcharges", 10m), ("Early payment discount", 5m), ("Other discounts", 3m), ("Current charges", 378m), ("Balance left", 378m) })
        {
            report.Rows.Single()[columns.IndexOf(name)].Should().Be(amount, name);
            report.Totals![columns.IndexOf(name)].Should().Be(amount, name);
        }
    }

    [Fact]
    public async Task AReversedPayment_IsNotCountedAsPaid()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var _ = c.L;
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        var payment = await c.L.Cashiering.ReceiveAsync(Pay(c, 478m), default);
        await c.L.Cashiering.ReverseAsync(payment.Id, new ReversePaymentRequest("Keyed twice"), default);

        var report = await Service(c).RunAsync("consumer-ledger", new ReportQuery(ConsumerId: c.Ana.Id), default);

        var columns = report.Columns.ToList();
        report.Rows.Single()[columns.IndexOf("Amount paid")].Should().Be(0m);
        report.Rows.Single()[columns.IndexOf("Balance left")].Should().Be(378m);
    }

    [Fact]
    public async Task TheLedger_NeedsAConsumer_AndAKnownOne_AndABackwardsRangeIsRefused()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var _ = c.L;

        var none = () => Service(c).RunAsync("consumer-ledger", new ReportQuery(), default);
        var unknown = () => Service(c).RunAsync("consumer-ledger", new ReportQuery(ConsumerId: Guid.NewGuid()), default);
        var backwards = () => Service(c).RunAsync("consumer-ledger", new ReportQuery(ConsumerId: c.Ana.Id, From: new DateOnly(2026, 12, 1), To: new DateOnly(2026, 1, 1)), default);

        await none.Should().ThrowAsync<RuleException>().WithMessage("Choose the consumer.");
        await unknown.Should().ThrowAsync<NotFoundException>();
        await backwards.Should().ThrowAsync<RuleException>();
        Service(c).Catalog.Single(i => i.Key == "consumer-ledger").NeedsConsumer.Should().BeTrue();
    }
}
