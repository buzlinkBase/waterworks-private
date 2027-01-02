using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Cashiering;
using WaterWorks.Core.Common;
using WaterWorks.Core.Penalties;
using WaterWorks.Core.Periods;
using WaterWorks.Core.Rates;
using WaterWorks.Core.Readings;
using WaterWorks.Core.Registry;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Penalties;

public class PenaltyTests
{
    private static readonly TariffTier[] Tiers = [new(10, 0m, 150m), new(null, 18m, 0m)];

    private static PenaltyRequest Rule(PenaltyMethod method = PenaltyMethod.Percent, decimal value = 10m, int grace = 0, PenaltyRecurrence recurrence = PenaltyRecurrence.Once, decimal? cap = null, bool enabled = true) =>
        new("Penalty", enabled, method, value, grace, recurrence, cap);

    // ── The step ───────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void APenalty_IsAChargeOfTheBill_AndIsNotPartOfThePreviousBalance()
    {
        var bill = BillCalculator.Compute(new BillInput(21m, RateMethod.WholeUsageBracket, Tiers, 100m, null, [new PenaltyInput(Guid.NewGuid(), "Penalty on bill B-1", 10m)]));

        bill.Lines.Select(l => (l.Kind, l.Amount)).Should().Equal((BillLineKind.Water, 378m), (BillLineKind.Penalty, 10m), (BillLineKind.PreviousBalance, 100m));
        (bill.CurrentCharges, bill.PreviousBalance, bill.TotalDue).Should().Be((388m, 100m, 488m));
    }

    [Fact]
    public async Task APenaltyIsNotDiscounted_OnlyTheWaterChargeIs()
    {
        var discount = new DiscountInput("Senior", DiscountMethod.Percent, 50m, null, null);
        var bill = BillCalculator.Compute(new BillInput(21m, RateMethod.WholeUsageBracket, Tiers, 0m, [discount], [new PenaltyInput(Guid.NewGuid(), "Penalty", 40m)]));

        bill.CurrentCharges.Should().Be(189m + 40m);
        await Task.CompletedTask;
    }

    // ── The rule ───────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheRule_IsOffUntilTheLocationSetsIt_AndIsValidated()
    {
        await using var l = await Location.CreateAsync();
        (await l.Penalties.ListAsync(default)).Should().BeEmpty();

        var saved = await l.SaveRuleAsync(Rule(grace: 5, cap: 50m));
        (saved.IsEnabled, saved.Value, saved.GraceDays, saved.CapPercent).Should().Be((true, 10m, 5, 50m));
        (await l.SaveRuleAsync(Rule(value: 12.5m))).Value.Should().Be(12.5m);
        (await l.Db.PenaltyRules.CountAsync()).Should().Be(1, "saving with the rule's id changes it in place");

        foreach (var bad in new[] { Rule(value: 0m), Rule(value: 101m), Rule(PenaltyMethod.Flat, 0m), Rule(grace: -1), Rule(grace: 400), Rule(cap: 0m) })
        {
            var act = () => l.SaveRuleAsync(bad);
            await act.Should().ThrowAsync<RuleException>();
        }
    }

    // ── In the bill runs ───────────────────────────────────────────────────────────────────────────

    internal sealed record Setup(Location L, ConsumerDetail Ana, RouteDto Route, ChannelDto Cash);

    /// <summary>Ana has a 21 m³ bill for December 2026 (378.00), posted. The next bill runs are set up by <see cref="BillMonthAsync"/>.</summary>
    internal static async Task<Setup> SetUpAsync(PenaltyRequest? rule = null, bool none = false, Location? existing = null)
    {
        var l = existing ?? await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var ana = await l.AddConsumerAsync("Ana Reyes", route);
        var meter = await l.Meters.SaveAsync(null, new MeterRequest("M-1", null, "1/2", null), default);
        await l.Meters.AssignAsync(ana.Id, new AssignMeterRequest(meter.Id, new DateOnly(2026, 1, 1), 100m), default);
        var residential = (await l.ResidentialAsync()).Id;
        await l.Rates.SaveAsync(null, new RateSetRequest("2026", RateMethod.WholeUsageBracket, RateScope.Location, null, new DateOnly(2026, 1, 1), null, true,
            [new RateTierRequest(residential, null, 10m, 0m, 150m), new RateTierRequest(residential, null, null, 18m, 0m)]), default);
        if (!none) await l.SaveRuleAsync(rule ?? Default);
        var setup = new Setup(l, ana, route, (await l.Cashiering.GetChannelsAsync(default)).Single(c => c.Code == "CASH"));
        var december = await BillMonthAsync(setup, 2026, 12, reading: 121m);
        await l.BillRuns.PostAsync(december.Id, default);
        return setup;
    }

    private static readonly PenaltyRequest Default = Rule();

    /// <summary>Makes a month's bills (not posted): bill date the 8th, penalty date the 25th.</summary>
    internal static async Task<RunSummary> BillMonthAsync(Setup s, int year, int month, decimal reading)
    {
        var l = s.L;
        var period = await l.Periods.CreateAsync(year, month, default);
        await l.Periods.SaveScheduleAsync(period.Id, new ScheduleRequest(s.Route.ZoneId, "Juan", new DateOnly(year, month, 1), new DateOnly(year, month, 5),
            new DateOnly(year, month, 8), new DateOnly(year, month, 20), new DateOnly(year, month, 25), new DateOnly(year, month, 28)), default);
        var outcome = (await l.Readings.CaptureAsync(new CaptureRequest(period.Id, [new CaptureEntry(s.Ana.Id, reading, null, null, null, null)]), default)).Single();
        outcome.Error.Should().BeNull();
        await l.Readings.ApproveAsync([outcome.ReadingId!.Value], default);
        return await l.BillRuns.GenerateAsync(new GenerateRequest(period.Id, BillRunScope.Location, null), default);
    }

    internal static async Task<BillDetail> OnlyBillAsync(Location l, RunSummary run) =>
        await l.BillRuns.GetBillAsync((await l.BillRuns.GetBillsAsync(run.Id, new BillQuery(), default)).Items.Single().Id, default);

    private static async Task PayAsync(Setup s, decimal amount)
    {
        if (await s.L.Cashiering.GetMySessionAsync(default) is null) await s.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        await s.L.Cashiering.ReceiveAsync(new ReceivePaymentRequest(s.Ana.Id, s.Cash.Id, amount, null, null, null, Guid.NewGuid().ToString()), default);
    }

    [Fact]
    public async Task AnOverdueBill_IsPenalisedOnTheNextBill_AndTheLedgerKeepsPenaltiesSeparate()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;

        var run = await BillMonthAsync(s, 2027, 1, reading: 130m); // 9 m³ → 150.00
        var bill = await OnlyBillAsync(s.L, run);

        bill.Lines.Select(l => (l.Kind, l.Amount)).Should().Equal((BillLineKind.Water, 150m), (BillLineKind.Penalty, 37.80m), (BillLineKind.PreviousBalance, 378m));
        bill.Lines[1].Description.Should().Be("Penalty on bill B-00000001 (10% of 378.00 unpaid)");
        (bill.CurrentCharges, bill.PreviousBalance, bill.TotalDue).Should().Be((187.80m, 378m, 565.80m));
        bill.Warnings.Should().Equal("Has penalty");

        await s.L.BillRuns.PostAsync(run.Id, default);
        var ledger = (await s.L.Consumers.LedgerAsync(s.Ana.Id, new LedgerQuery(), default)).Items;
        ledger.Where(e => e.Reference == "B-00000002").Select(e => (e.Kind, e.Debit)).Should().BeEquivalentTo([("Bill", 150m), ("Penalty", 37.80m)]);
        (await s.L.Cashiering.GetDueAsync(s.Ana.Id, default)).Balance.Should().Be(565.80m);
    }

    [Fact]
    public async Task NoRule_OrADisabledOne_MeansNoPenalty()
    {
        var s = await SetUpAsync(none: true);
        await using var _ = s.L;
        (await OnlyBillAsync(s.L, await BillMonthAsync(s, 2027, 1, 130m))).Lines.Should().NotContain(l => l.Kind == BillLineKind.Penalty);

        await s.L.SaveRuleAsync(Rule(enabled: false));
        (await OnlyBillAsync(s.L, await BillMonthAsync(s, 2027, 2, 140m))).Lines.Should().NotContain(l => l.Kind == BillLineKind.Penalty);
    }

    [Theory]
    [InlineData(5, true)]   // overdue after 30 Dec: before the 8 Jan bill
    [InlineData(13, true)]  // after 7 Jan
    [InlineData(14, false)] // 8 Jan is not past 8 Jan
    [InlineData(30, false)]
    public async Task TheGraceDays_DelayTheStartOfTheOverdue(int grace, bool penalised)
    {
        var s = await SetUpAsync(Rule(grace: grace));
        await using var _ = s.L;

        var bill = await OnlyBillAsync(s.L, await BillMonthAsync(s, 2027, 1, 130m));

        bill.Lines.Any(l => l.Kind == BillLineKind.Penalty).Should().Be(penalised);
    }

    [Fact]
    public async Task APaidBill_IsNotPenalised_AndAPartiallyPaidOne_IsPenalisedOnWhatIsLeft()
    {
        var full = await SetUpAsync();
        await using var _ = full.L;
        await PayAsync(full, 378m);
        (await OnlyBillAsync(full.L, await BillMonthAsync(full, 2027, 1, 130m))).Lines.Should().NotContain(l => l.Kind == BillLineKind.Penalty);

        var partial = await SetUpAsync();
        await using var _2 = partial.L;
        await PayAsync(partial, 178m); // 200.00 left → 10% = 20.00
        (await OnlyBillAsync(partial.L, await BillMonthAsync(partial, 2027, 1, 130m))).Lines.Single(l => l.Kind == BillLineKind.Penalty).Amount.Should().Be(20m);
    }

    [Theory]
    [InlineData(7, 378, null)]     // 25 December, the last day
    [InlineData(8, 378, 37.80)]    // paid in full a day late
    [InlineData(8, 178, 37.80)]    // paid in part: all of it was unpaid on the last day
    public async Task ABillPaidAfterThePenaltyDate_IsPenalisedOnTheNextBill_OnWhatWasUnpaidThen(int days, int paid, double? penalty)
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        s.L.Time.Advance(TimeSpan.FromDays(days));
        await PayAsync(s, paid);

        var run = await BillMonthAsync(s, 2027, 1, 130m);
        var lines = (await OnlyBillAsync(s.L, run)).Lines.Where(l => l.Kind == BillLineKind.Penalty).ToList();
        lines.Select(l => l.Amount).Should().Equal(penalty is { } p ? [(decimal)p] : []);
        if (penalty is not null) lines[0].Description.Should().Contain(paid == 378 ? "378.00 paid late" : "378.00 unpaid");

        // Charged once: February has nothing more for December's bill.
        await s.L.BillRuns.PostAsync(run.Id, default);
        var feb = await OnlyBillAsync(s.L, await BillMonthAsync(s, 2027, 2, 140m));
        feb.Lines.Where(l => l.Kind == BillLineKind.Penalty && l.Description.Contains("B-00000001")).Should().BeEmpty();
    }

    [Fact]
    public async Task ALatePayment_CountsFromTheGraceDays_AndOneReversedOrAMemoIsNotOne()
    {
        var grace = await SetUpAsync(Rule(grace: 5));
        await using var _ = grace.L;
        grace.L.Time.Advance(TimeSpan.FromDays(12)); // 30 December, the last day of grace
        await PayAsync(grace, 378m);
        (await OnlyBillAsync(grace.L, await BillMonthAsync(grace, 2027, 1, 130m))).Lines.Should().NotContain(l => l.Kind == BillLineKind.Penalty);

        var memo = await SetUpAsync();
        await using var _2 = memo.L;
        memo.L.Db.LedgerEntries.Add(new LedgerEntry { ConsumerId = memo.Ana.Id, EntryDate = new DateOnly(2026, 12, 30), Kind = LedgerEntryKind.Adjustment, Description = "Credit memo", Credit = 378m });
        await memo.L.Db.SaveChangesAsync();
        (await OnlyBillAsync(memo.L, await BillMonthAsync(memo, 2027, 1, 130m))).Lines.Should().NotContain(l => l.Kind == BillLineKind.Penalty);

        var bounced = await SetUpAsync();
        await using var _3 = bounced.L;
        await PayAsync(bounced, 378m); // in time, then reversed: it was never paid
        var payment = await bounced.L.Db.Payments.SingleAsync();
        await bounced.L.Cashiering.ReverseAsync(payment.Id, new ReversePaymentRequest("Bounced"), default);
        (await OnlyBillAsync(bounced.L, await BillMonthAsync(bounced, 2027, 1, 130m))).Lines.Single(l => l.Kind == BillLineKind.Penalty).Amount.Should().Be(37.80m);
    }

    [Theory]
    [InlineData(true), InlineData(false)]
    public async Task ADisputedBill_PaidAfterThePenaltyDate_IsNotPaidLate_WhenDisputesHoldPenalties(bool hold)
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        s.L.Db.LocationSettings.Add(new LocationSetting { Key = WaterWorks.Domain.Setup.SettingKeys.DisputeHoldPenalty, Value = hold ? "true" : "false" });
        var bill = await s.L.Db.Bills.SingleAsync();
        s.L.Db.BillDisputes.Add(new BillDispute { BillId = bill.Id, ConsumerId = s.Ana.Id, Reason = "Too high", DisputeState = DisputeStatus.Resolved });
        await s.L.Db.SaveChangesAsync();
        s.L.Time.Advance(TimeSpan.FromDays(8));
        await PayAsync(s, 378m);

        (await OnlyBillAsync(s.L, await BillMonthAsync(s, 2027, 1, 130m))).Lines.Any(l => l.Kind == BillLineKind.Penalty).Should().Be(!hold);
    }

    [Fact]
    public async Task ABillPaidLateLongAgo_IsNotPenalised_WhenTheRuleStartsLater()
    {
        var s = await SetUpAsync(none: true);
        await using var _ = s.L;
        s.L.Time.Advance(TimeSpan.FromDays(10));
        await PayAsync(s, 378m);
        await s.L.BillRuns.PostAsync((await BillMonthAsync(s, 2027, 1, 130m)).Id, default);

        await s.L.SaveRuleAsync(Default);
        var feb = await OnlyBillAsync(s.L, await BillMonthAsync(s, 2027, 2, 140m));
        feb.Lines.Where(l => l.Kind == BillLineKind.Penalty).Select(l => l.Amount).Should().Equal(15m);
    }

    [Fact]
    public async Task AFlatPenalty_IsTheSameAmountForEachOverdueBill()
    {
        var s = await SetUpAsync(Rule(PenaltyMethod.Flat, 25m));
        await using var _ = s.L;

        (await OnlyBillAsync(s.L, await BillMonthAsync(s, 2027, 1, 130m))).Lines.Single(l => l.Kind == BillLineKind.Penalty).Amount.Should().Be(25m);
    }

    [Fact]
    public async Task OnceOnly_PenalisesABillOnce_ButEveryBill_ChargesAgainAtEachRun()
    {
        var once = await SetUpAsync(Rule(recurrence: PenaltyRecurrence.Once));
        await using var _ = once.L;
        await once.L.BillRuns.PostAsync((await BillMonthAsync(once, 2027, 1, 130m)).Id, default);
        var onceFeb = await OnlyBillAsync(once.L, await BillMonthAsync(once, 2027, 2, 140m));
        // December's bill was penalised in January; only January's bill (150.00) is new in February.
        onceFeb.Lines.Where(l => l.Kind == BillLineKind.Penalty).Select(l => l.Amount).Should().Equal(15m);

        var every = await SetUpAsync(Rule(recurrence: PenaltyRecurrence.EveryBill));
        await using var _2 = every.L;
        await every.L.BillRuns.PostAsync((await BillMonthAsync(every, 2027, 1, 130m)).Id, default);
        var everyFeb = await OnlyBillAsync(every.L, await BillMonthAsync(every, 2027, 2, 140m));
        everyFeb.Lines.Where(l => l.Kind == BillLineKind.Penalty).Select(l => l.Amount).Should().BeEquivalentTo([37.80m, 15m]);
    }

    [Fact]
    public async Task TheCap_LimitsAllThePenaltiesOnOneBillTogether()
    {
        var s = await SetUpAsync(Rule(recurrence: PenaltyRecurrence.EveryBill, cap: 15m)); // at most 56.70 on the 378.00 bill
        await using var _ = s.L;
        await s.L.BillRuns.PostAsync((await BillMonthAsync(s, 2027, 1, 130m)).Id, default);
        var feb = await BillMonthAsync(s, 2027, 2, 140m);
        await s.L.BillRuns.PostAsync(feb.Id, default);
        var mar = await OnlyBillAsync(s.L, await BillMonthAsync(s, 2027, 3, 150m));

        // January took 37.80 on December's bill. February took the 18.90 left of its cap, and 15.00 on January's bill.
        (await s.L.Db.BillLines.Where(x => x.Kind == BillLineKind.Penalty && x.Bill.BillState != BillStatus.Draft).SumAsync(x => x.Amount)).Should().Be(37.80m + 18.90m + 15m);
        // March: December's bill is at its cap (nothing), January's bill has 7.50 left of 22.50, February's bill is penalised 15.00.
        mar.Lines.Where(l => l.Kind == BillLineKind.Penalty).Select(l => l.Amount).Should().BeEquivalentTo([7.50m, 15m]);
    }

    [Fact]
    public async Task AnExemptConsumer_IsNeverPenalised()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        (await s.L.Db.Consumers.SingleAsync()).PenaltyExempt = true;
        await s.L.Db.SaveChangesAsync();

        (await OnlyBillAsync(s.L, await BillMonthAsync(s, 2027, 1, 130m))).Lines.Should().NotContain(l => l.Kind == BillLineKind.Penalty);
    }

    [Fact]
    public async Task MakingTheBillsAgain_NeverDoublesAPenalty_AndAPaymentBeforePostingDoesNotMakeTheDraftStale()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var run = await BillMonthAsync(s, 2027, 1, 130m);
        var again = await s.L.BillRuns.GenerateAsync(new GenerateRequest(run.PeriodId, BillRunScope.Location, null), default);
        (await OnlyBillAsync(s.L, again)).Lines.Count(l => l.Kind == BillLineKind.Penalty).Should().Be(1);

        await PayAsync(s, 100m); // after the proof list was made
        await s.L.BillRuns.PostAsync(run.Id, default);

        (await s.L.Db.BillLines.CountAsync(l => l.Kind == BillLineKind.Penalty)).Should().Be(1);
        (await s.L.Db.LedgerEntries.CountAsync(e => e.Kind == LedgerEntryKind.Penalty)).Should().Be(1);
    }

    [Fact]
    public async Task APenalty_CanBePaid_LikeAnyOtherCharge()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        await s.L.BillRuns.PostAsync((await BillMonthAsync(s, 2027, 1, 130m)).Id, default);

        var due = await s.L.Cashiering.GetDueAsync(s.Ana.Id, default);

        due.OpenItems.Select(i => (i.Description, i.Open)).Should().Contain([("Penalties on bill B-00000002", 37.80m)]);
        await PayAsync(s, 565.80m);
        (await s.L.Cashiering.GetDueAsync(s.Ana.Id, default)).OpenItems.Should().BeEmpty();
    }
}
