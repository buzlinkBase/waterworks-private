using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Aging;
using WaterWorks.Core.Analytics;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Cashiering;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.Cashiering;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Analytics;

/// <summary>Ana owes 100.00 from October and a December bill of 378.00 for 21 m³. Today is December 18, 2026.</summary>
public class AnalyticsTests
{
    private static readonly DateOnly October = new(2026, 10, 1), Today = new(2026, 12, 18);
    private static readonly AnalyticsQuery Quarter = new(October, new DateOnly(2026, 12, 31));

    private static AnalyticsService Service(Location l) => new(l.Uow, new AgingService(l.Uow, l.Time), l.Time);
    private static Task<AnalyticsResult> Page(Location l, AnalyticsArea area, AnalyticsQuery? query = null) => Service(l).GetAsync(area, query ?? Quarter, default);
    private static Task<AnalyticsRecords> Open(Location l, AnalyticsArea area, string figure, string? key = null, string? month = null) => Service(l).RecordsAsync(area, Quarter, new AnalyticsDrill(figure, key, month), default);
    private static decimal? Kpi(AnalyticsResult r, string key) => r.Kpis.Single(k => k.Key == key).Value;
    private static decimal At(AnalyticsResult r, string month, string key) => r.Series.Single(p => p.Period == month).Values[key];
    private static IReadOnlyList<AnalyticsRow> Rows(AnalyticsResult r, string key) => r.Breakdowns.Single(b => b.Key == key).Rows;

    private static LedgerEntry Credit(Guid consumer, decimal amount, DateOnly on) => new() { Id = Guid.CreateVersion7(), ConsumerId = consumer, EntryDate = on, Kind = LedgerEntryKind.Payment, Description = "Payment", Credit = amount };

    /// <summary>A little of everything the pages count.</summary>
    private static async Task<CashieringTests.Counter> BusyAsync(Location? existing = null)
    {
        var c = await CashieringTests.SetUpAsync(existing);
        var (l, db) = (c.L, c.L.Db);
        await l.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        await l.Cashiering.ReceiveAsync(new(c.Ana.Id, c.Cash.Id, 150m, null, null, null, Guid.NewGuid().ToString()), default);
        var wrong = await l.Cashiering.ReceiveAsync(new(c.Ana.Id, c.Cash.Id, 50m, null, null, null, Guid.NewGuid().ToString()), default);
        await l.Cashiering.ReverseAsync(wrong.Id, new ReversePaymentRequest("Mistake"), default);

        var (bill, run, route, kind) = (await db.Bills.SingleAsync(), await db.BillRuns.SingleAsync(), await db.Routes.SingleAsync(), await l.ResidentialAsync());
        var ben = new Consumer { Id = Guid.CreateVersion7(), AccountNo = "B-1", Name = "Ben Cruz", RouteId = route.Id, ClassificationId = kind.Id, ConsumerState = ConsumerStatus.Disconnected };
        db.Consumers.Add(ben);
        db.Readings.Add(new Reading { ConsumerId = ben.Id, BillingPeriodId = run.BillingPeriodId, ReadingState = ReadingStatus.Unread, UnreadReason = "Gate locked" });
        db.BillExceptions.AddRange(new BillException { BillRunId = run.Id, ConsumerId = ben.Id, Kind = BillExceptionKind.NotRead, Message = "Gate locked" },
            new BillException { BillRunId = run.Id, ConsumerId = c.Ana.Id, Kind = BillExceptionKind.NoMeter });
        void Line(BillLineKind of, string text, decimal amount) => db.BillLines.Add(new BillLine { BillId = bill.Id, Kind = of, Description = text, Amount = amount });
        Line(BillLineKind.Surcharge, "VAT (12%)", 12m);
        Line(BillLineKind.Surcharge, "VAT (10%)", 10m);
        Line(BillLineKind.Surcharge, "Power (21 m³ × 2.5)", 52.5m);
        Line(BillLineKind.Discount, "Senior citizen", -20m);
        void Memo(MemoKind of, decimal amount, AdjustmentStatus state) => db.Adjustments.Add(new Adjustment { ConsumerId = c.Ana.Id, Kind = of, Category = AdjustmentCategory.PenaltyWaiver, Amount = amount, AdjustmentState = state, EntryDate = new DateOnly(2026, 11, 5), RequestedBy = "Cy", Reason = "Why" });
        Memo(MemoKind.Credit, 30m, AdjustmentStatus.Approved);
        Memo(MemoKind.Credit, 99m, AdjustmentStatus.Rejected);
        Memo(MemoKind.Debit, 5m, AdjustmentStatus.Approved);
        db.BillDisputes.Add(new BillDispute { BillId = bill.Id, ConsumerId = c.Ana.Id, Reason = "Too high" });
        db.DisconnectionOrders.AddRange(
            new DisconnectionOrder { OrderNumber = "1", ConsumerId = ben.Id, OrderState = DisconnectionStatus.Reconnected, DisconnectedOn = new(2026, 11, 5), ReconnectedOn = new(2026, 12, 2), AmountDue = 80m,
                Visits = [new DisconnectionVisit { VisitedOn = new(2026, 11, 3), Result = VisitResult.NobodyHome }] },
            new DisconnectionOrder { OrderNumber = "2", ConsumerId = ben.Id, OrderState = DisconnectionStatus.Reconnecting, ReasonKind = DisconnectionReason.AlreadyDisconnected, DisconnectedOn = new(2026, 11, 5) });
        // 5 pm UTC on October 31 is already November 1 here.
        db.ServiceApplications.AddRange(
            new ServiceApplication { ApplicationNumber = "SA-1", ApplicantName = "Cora", ClassificationId = kind.Id, RouteId = route.Id, ApplicationState = ApplicationStatus.Completed, CompletedAt = new DateTime(2026, 10, 31, 17, 0, 0, DateTimeKind.Utc),
                Fees = [new ServiceApplicationFee { Description = "Meter", Amount = 900m }, new ServiceApplicationFee { Description = "Tapping", Amount = 100m }] },
            new ServiceApplication { ApplicationNumber = "SA-2", ApplicantName = "Dan", ClassificationId = kind.Id, RouteId = route.Id, ApplicationState = ApplicationStatus.Inspected });
        ApprovalInstance Ask(ApprovalState state, params ApprovalAction[] actions) => new() { Type = ApprovalType.Memo, RequestId = Guid.CreateVersion7(), State = state, Title = "Memo", Detail = "x", RequestedBy = "Cy", RequestedAt = new DateTime(2026, 11, 10, 2, 0, 0, DateTimeKind.Utc), Actions = [.. actions] };
        db.ApprovalInstances.AddRange(Ask(ApprovalState.InProgress), Ask(ApprovalState.Approved, new ApprovalAction { Kind = ApprovalActionKind.Approved, ActorName = "Dee" }), Ask(ApprovalState.Declined, new ApprovalAction { Kind = ApprovalActionKind.Declined, ActorName = "Dee" }));
        await db.SaveChangesAsync();
        // Saving stamps the real day, which is not in the quarter.
        (await db.BillDisputes.SingleAsync()).CreatedAt = new DateTime(2026, 12, 10, 2, 0, 0, DateTimeKind.Utc);
        await db.SaveChangesAsync();
        return c;
    }

    [Fact] public Task EveryFigure_IsWhatItsRecordsAddUpTo() => EveryFigureAsync(null);

    [Fact]
    public async Task EveryFigure_OnMySql()
    {
        if (MySqlTestDatabase.ServerConnection is null) return;
        await using var database = await MySqlTestDatabase.CreateAsync();
        await EveryFigureAsync(await Location.CreateAsync(database, Guid.Parse("66666666-0000-0000-0000-000000000031")));
    }

    /// <summary>Opens each headline, month and row, and compares the list with the figure. Averages and rates only have to open.</summary>
    private static async Task EveryFigureAsync(Location? existing)
    {
        var c = await BusyAsync(existing);
        await using var _ = c.L;
        // These open the list of what they are worked out from, or nothing.
        HashSet<string> loose = ["payers", "average", "price", "efficiency", "rate", "days", "off", "lastYear", "owing", "owingThen", "largest", "averageUse", "averageBill", "ontime", "hours"], silent = ["average", "price", "efficiency", "lastYear", "owing", "owingThen", "payers"];
        var checkedRows = 0;
        foreach (var area in Enum.GetValues<AnalyticsArea>())
        {
            var page = await Page(c.L, area);
            void Same(AnalyticsRecords list, decimal value, AnalyticsUnit unit, string what)
            {
                (unit == AnalyticsUnit.Count ? list.Total : list.TotalAmount ?? 0).Should().Be(value, $"{area} {what}");
                checkedRows++;
            }
            foreach (var k in page.Kpis.Where(k => !silent.Contains(k.Key)))
            {
                var list = await Open(c.L, area, k.Key);
                if (!loose.Contains(k.Key)) Same(list, k.Value!.Value, k.Unit, k.Key);
            }
            // Collections shows what was billed only beside what was collected.
            foreach (var s in page.SeriesDefinitions.Where(s => !silent.Contains(s.Key) && (area, s.Key) != (AnalyticsArea.Collections, "billed")))
                foreach (var p in page.Series.Where(p => p.Values.ContainsKey(s.Key)))
                {
                    var at = s.Key.IndexOf(':');
                    var list = at < 0 ? await Open(c.L, area, s.Key, null, p.Period) : await Open(c.L, area, s.Key[..at], s.Key[(at + 1)..], p.Period);
                    if (!loose.Contains(s.Key.Split(':')[0])) Same(list, p.Values[s.Key], s.Unit, $"{s.Key} in {p.Period}");
                }
            foreach (var b in page.Breakdowns)
                foreach (var row in b.Rows)
                {
                    var list = await Open(c.L, area, b.Key, row.Key);
                    // These lists hold more than their first column: memos of both kinds, and everything of a zone.
                    if (area == AnalyticsArea.Corrections && b.Key is "category" or "asker") Same(list, row.Values["memos"], AnalyticsUnit.Count, b.Key);
                    else if (area == AnalyticsArea.Corrections && b.Key == "zone") list.Total.Should().Be(4);
                    else if (b.Key == "enrolled" || b.Key == "session") list.Total.Should().BePositive();
                    else if (area == AnalyticsArea.Water && b.Key == "reader") list.Total.Should().Be((int)(row.Values["read"] + row.Values["unread"]));
                    else if (b.Columns[0].Unit == AnalyticsUnit.Count || b.Columns[0].Unit == AnalyticsUnit.Currency || b.Columns[0].Unit == AnalyticsUnit.Volume) Same(list, row.Values[b.Columns[0].Key], b.Columns[0].Unit, $"{b.Key} {row.Label}");
                }
            var nothing = () => Open(c.L, area, "nothing");
            await nothing.Should().ThrowAsync<NotFoundException>();
        }
        checkedRows.Should().BeGreaterThan(100);
    }

    [Fact]
    public async Task Billing_SplitsTheBills_AndNamesTheirCharges()
    {
        var c = await BusyAsync();
        await using var _ = c.L;
        var r = await Page(c.L, AnalyticsArea.Billing);

        r.Series.Select(p => (p.Period, p.Values["billed"])).Should().Equal(("2026-10", 0m), ("2026-11", 0m), ("2026-12", 378m));
        r.Series[0].Values.Should().NotContainKey("average", "nothing was billed in October");
        (Kpi(r, "price"), At(r, "2026-12", "water"), At(r, "2026-12", "metered")).Should().Be((18m, 378m, 1m));
        Kpi(r, "unpaid").Should().Be(328m, "150 paid the 100 of October first");
        Rows(r, "band").Single(b => b.Values["bills"] > 0).Label.Should().Be("200–500");
        Rows(r, "surcharge").Select(s => (s.Label, s.Values["amount"])).Should().Equal(("Power", 52.5m), ("VAT", 22m));
        Rows(r, "skipped").Should().ContainSingle("Ana was billed after all").Which.Label.Should().Be("Not read");
        r.SeriesDefinitions.Should().NotContain(s => s.Key == "lastYear");
    }

    [Fact]
    public async Task Collections_SkipReversedPayments()
    {
        var c = await BusyAsync();
        await using var _ = c.L;
        var r = await Page(c.L, AnalyticsArea.Collections);

        (Kpi(r, "collected"), Kpi(r, "payments"), Kpi(r, "reversed"), Kpi(r, "efficiency")).Should().Be((150m, 1m, 50m, 39.7m));
        Rows(r, "applied").Select(a => (a.Label, a.Values["amount"])).Should().BeEquivalentTo([("Balances before Water Works", 100m), ("Bills", 50m)]);
        Rows(r, "weekday").Single(d => d.Values["payments"] > 0).Label.Should().Be("Friday");
    }

    [Theory]
    [InlineData(478, 10, true)]
    [InlineData(478, 15, true)]
    [InlineData(478, 16, false)] // a day late
    [InlineData(378, 10, false)] // it covered the older debt first
    public async Task ABill_IsOnTime_OnlyWhenItWasFullyPaidByItsDueDate(decimal amount, int day, bool onTime)
    {
        var c = await CashieringTests.SetUpAsync();
        await using var _ = c.L;
        (await c.L.Db.Bills.SingleAsync()).DueDate = new DateOnly(2026, 12, 15);
        c.L.Db.LedgerEntries.Add(Credit(c.Ana.Id, amount, new DateOnly(2026, 12, day)));
        await c.L.Db.SaveChangesAsync();

        var r = await Page(c.L, AnalyticsArea.Collections);

        Kpi(r, "rate").Should().Be(onTime ? 100m : 0m);
        Kpi(r, "days").Should().Be(amount == 478 ? day - 8 : null, "the bill is dated December 8");
    }

    [Fact]
    public async Task APaymentReversedLater_WasNotOnTime_AndABillNotYetDueIsNotCounted()
    {
        var c = await CashieringTests.SetUpAsync();
        await using var _ = c.L;
        var bill = await c.L.Db.Bills.SingleAsync();
        bill.DueDate = Today;
        await c.L.Db.SaveChangesAsync();
        Kpi(await Page(c.L, AnalyticsArea.Collections), "rate").Should().BeNull("it can still be paid today");

        bill.DueDate = new DateOnly(2026, 12, 15);
        var payment = Credit(c.Ana.Id, 478m, new DateOnly(2026, 12, 10));
        c.L.Db.LedgerEntries.AddRange(payment, new LedgerEntry { ConsumerId = c.Ana.Id, EntryDate = Today, Kind = LedgerEntryKind.Reversal, Description = "Bounced", Debit = 478m, ReversesEntryId = payment.Id });
        await c.L.Db.SaveChangesAsync();
        Kpi(await Page(c.L, AnalyticsArea.Collections), "rate").Should().Be(0m);
    }

    [Fact]
    public void FollowingTheCharges_LeavesTheSameOpenAsTheCashiersRule()
    {
        var random = new Random(7);
        for (var run = 0; run < 200; run++)
        {
            var ledger = Enumerable.Range(0, 12).Select(i =>
            {
                var (day, amount, debit) = (October.AddDays(random.Next(60)), random.Next(1, 50), random.Next(2) == 0);
                return new LedgerRow(Guid.CreateVersion7(), day, new DateTime(2026, 10, 1).AddMinutes(i), debit ? LedgerEntryKind.Bill : LedgerEntryKind.Payment, "", null, debit ? amount : 0, debit ? 0 : amount, null);
            }).ToList();
            ledger.Add(ledger[0] with { Id = Guid.CreateVersion7(), Debit = ledger[0].Credit, Credit = ledger[0].Debit, ReversesEntryId = ledger[0].Id });
            var followed = BillFates.Follow(ledger).ToList();

            followed.Where(f => f.Open > 0).Select(f => (f.Row.Id, f.Open)).Should().Equal(Receivables.Compute(Guid.Empty, ledger).OpenItems.Select(i => (i.LedgerEntryId, i.Open)));
            foreach (var (row, _, paidOn) in followed.Where(f => f.PaidOn is not null))
            {
                bool OpenOn(DateOnly day) => Receivables.Compute(Guid.Empty, ledger.Where(l => l.ReversesEntryId is null && l.Id != ledger[0].Id && l.EntryDate <= day).ToList()).OpenItems.Any(i => i.LedgerEntryId == row.Id);
                OpenOn(paidOn!.Value).Should().BeFalse();
                if (paidOn > row.EntryDate) OpenOn(paidOn.Value.AddDays(-1)).Should().BeTrue();
            }
        }
    }

    [Fact]
    public async Task Receivables_ShowEachMonthsEnd_AndToday()
    {
        var c = await BusyAsync();
        await using var _ = c.L;
        var r = await Page(c.L, AnalyticsArea.Receivables);

        r.Series.Select(p => p.Values["owedThen"]).Should().Equal(100m, 100m, 328m);
        (Kpi(r, "owed"), Kpi(r, "owing"), Kpi(r, "advance")).Should().Be((328m, 1m, 0m));
        r.Kpis.Should().OnlyContain(k => k.IsNow && k.Previous == null);
    }

    [Fact]
    public async Task Water_Service_AndCorrections_CountInTheirOwnMonths()
    {
        var c = await BusyAsync();
        await using var _ = c.L;

        var water = await Page(c.L, AnalyticsArea.Water);
        (Kpi(water, "use"), Kpi(water, "rate"), Kpi(water, "unread")).Should().Be((21m, 50m, 1m));
        Rows(water, "reason").Single().Label.Should().Be("Gate locked");

        var service = await Page(c.L, AnalyticsArea.Service);
        service.Series.Select(p => (p.Values["connected"], p.Values["cut"], p.Values["back"])).Should().Equal((0m, 0m, 0m), (1m, 1m, 0m), (0m, 0m, 1m));
        (Kpi(service, "active"), Kpi(service, "off")).Should().Be((1m, 27m));
        Rows(service, "zone").Single().Values.Should().BeEquivalentTo(new Dictionary<string, decimal> { ["active"] = 1, ["off"] = 1, ["connected"] = 1, ["cut"] = 1, ["back"] = 1 });

        var corrections = await Page(c.L, AnalyticsArea.Corrections);
        (Kpi(corrections, "discounts"), Kpi(corrections, "credit"), Kpi(corrections, "debit"), Kpi(corrections, "open")).Should().Be((20m, 30m, 5m, 1m));

        var approvals = await Page(c.L, AnalyticsArea.Approvals);
        (Kpi(approvals, "sent"), Kpi(approvals, "rate"), Kpi(approvals, "pending")).Should().Be((3m, 50m, 1m));
    }

    [Fact]
    public async Task Classifications_AreComparedByConsumers_Water_Billing_AndDebts()
    {
        var c = await BusyAsync();
        await using var _ = c.L;
        var db = c.L.Db;
        var (route, residential) = (await db.Routes.SingleAsync(), await c.L.ResidentialAsync());
        var shop = new Classification { Id = Guid.CreateVersion7(), Code = "SHOP", Name = "Shops" };
        db.Classifications.Add(shop);
        Consumer Of(string number, ConsumerStatus state) => new() { Id = Guid.CreateVersion7(), AccountNo = number, Name = number, RouteId = route.Id, ClassificationId = shop.Id, ConsumerState = state };
        var open = Of("S-1", ConsumerStatus.Active);
        db.Consumers.AddRange(open, Of("S-2", ConsumerStatus.Closed), Of("S-3", ConsumerStatus.Applicant));
        db.LedgerEntries.Add(new LedgerEntry { Id = Guid.CreateVersion7(), ConsumerId = open.Id, EntryDate = October, Kind = LedgerEntryKind.Bill, Description = "Old", Debit = 82m });
        await db.SaveChangesAsync();

        var r = await Page(c.L, AnalyticsArea.Classifications);

        r.Kpis.Single(k => k.Key == "largest").Label.Should().Be($"Largest: {residential.Name}");
        (Kpi(r, "consumers"), Kpi(r, "largest"), Kpi(r, "owed")).Should().Be((3m, 66.7m, 410m), "a closed account and an applicant have no connection");
        Rows(r, "share").Select(s => s.Label).Should().Equal(residential.Name, "Shops");
        Rows(r, "share")[0].Values.Should().BeEquivalentTo(new Dictionary<string, decimal> { ["consumers"] = 66.7m, ["use"] = 100, ["billed"] = 100, ["owed"] = 80 });
        Rows(r, "share")[1].Values.Should().BeEquivalentTo(new Dictionary<string, decimal> { ["consumers"] = 33.3m, ["use"] = 0, ["billed"] = 0, ["owed"] = 20 });
        Rows(r, "classification")[0].Values.Should().BeEquivalentTo(new Dictionary<string, decimal> { ["consumers"] = 2, ["share"] = 66.7m, ["active"] = 1, ["off"] = 1, ["offRate"] = 50 });
        Rows(r, "zone").Single().Values.Should().Contain($"in:{residential.Id}", 2m).And.Contain($"in:{shop.Id}", 1m);
        At(r, "2026-12", $"averageUse:{residential.Id}").Should().Be(21m);
        (await Open(c.L, AnalyticsArea.Classifications, "largest")).Total.Should().Be(2);
    }

    /// <summary>Six have a color each. With more, the smallest share "Others", and opening it lists just theirs.</summary>
    [Fact]
    public async Task ManyClassifications_ShareOthers()
    {
        var c = await BusyAsync();
        await using var _ = c.L;
        var (db, route) = (c.L.Db, await c.L.Db.Routes.SingleAsync());
        foreach (var n in Enumerable.Range(1, 7))
        {
            var kind = new Classification { Id = Guid.CreateVersion7(), Code = $"K{n}", Name = $"Kind {n}" };
            db.Classifications.Add(kind);
            db.Consumers.AddRange(Enumerable.Range(0, n + 2).Select(i => new Consumer { Id = Guid.CreateVersion7(), AccountNo = $"K{n}-{i}", Name = "X", RouteId = route.Id, ClassificationId = kind.Id }));
        }
        await db.SaveChangesAsync();

        var r = await Page(c.L, AnalyticsArea.Classifications);

        r.SeriesDefinitions.Where(s => s.Key.StartsWith("bills:")).Select(s => s.Label).Should().Equal("Kind 7", "Kind 6", "Kind 5", "Kind 4", "Kind 3", "Others");
        At(r, "2026-12", "bills:other").Should().Be(1m, "Ana's residential bill is of one of the smallest");
        (await Open(c.L, AnalyticsArea.Classifications, "bills", "other", "2026-12")).Total.Should().Be(1);
        Rows(r, "zone").Single().Values["in:other"].Should().Be(2 + 3 + 4);
        Rows(r, "share").Should().HaveCount(8, "the breakdown names them all");
    }

    [Fact]
    public async Task AFilter_LeavesOutEveryoneElse()
    {
        var c = await BusyAsync();
        await using var _ = c.L;
        var zone = (await c.L.Db.Zones.SingleAsync()).Id;
        foreach (var area in Enum.GetValues<AnalyticsArea>().Where(a => a != AnalyticsArea.Approvals))
        {
            var (all, same, none) = (await Page(c.L, area), await Page(c.L, area, Quarter with { ZoneId = zone }), await Page(c.L, area, Quarter with { ZoneId = Guid.NewGuid() }));
            same.Kpis.Should().Equal(all.Kpis, $"everyone of {area} is in the zone");
            none.Kpis.Should().OnlyContain(k => (k.Value ?? 0) == 0, $"nobody of {area} is in the other zone");
            (await Page(c.L, area, Quarter with { ClassificationId = Guid.NewGuid() })).Kpis.Should().OnlyContain(k => (k.Value ?? 0) == 0);
        }
    }

    [Fact]
    public void ThePeriodBefore_IsWholeMonths_OrTheSameDaysWhileTheMonthIsGoingOn()
    {
        static AnalyticsPeriod Of(int m1, int d1, int m2, int d2) => new(new DateOnly(2026, m1, d1), new DateOnly(2026, m2, d2));
        Of(12, 1, 12, 31).Before(Today).Should().Be(Of(11, 1, 11, 18));
        Of(11, 1, 11, 30).Before(Today).Should().Be(Of(10, 1, 10, 31));
        Of(12, 11, 12, 20).Before(Today).Should().Be(Of(12, 1, 12, 10));
    }

    [Fact]
    public void ARange_IsCutToTwoYears_AndCantEndBeforeItStarts()
    {
        AnalyticsPeriod.Of(new(new DateOnly(2020, 1, 1), Today), Today).From.Should().Be(new DateOnly(2025, 1, 1));
        AnalyticsPeriod.Of(new(), Today).Should().Be(new AnalyticsPeriod(new DateOnly(2026, 1, 1), Today));
        var backwards = () => AnalyticsPeriod.Of(new(Today, October), Today);
        backwards.Should().Throw<RuleException>();
    }
}
