using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Core.Disconnections;
using WaterWorks.Core.Periods;
using WaterWorks.Core.Rates;
using WaterWorks.Core.Readings;
using WaterWorks.Core.Registry;
using WaterWorks.Core.Setup;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Billing;

/// <summary>A consumer who was left out of a month's bills is caught up on the next one.</summary>
public class CatchUpTests
{
    private static readonly DateOnly Install = new(2026, 10, 1);

    private sealed record Ctx(Location L, ConsumerDetail Ana, Dictionary<int, Guid> Months)
    {
        public async Task<Guid> ReadAsync(int month, decimal current, bool approve = true)
        {
            var outcome = (await L.Readings.CaptureAsync(new CaptureRequest(Months[month], [new CaptureEntry(Ana.Id, current, null, null, null, null)]), default)).Single();
            outcome.Error.Should().BeNull();
            if (approve) (await L.Readings.ApproveAsync([outcome.ReadingId!.Value], default)).Single().Error.Should().BeNull();
            return outcome.ReadingId!.Value;
        }

        public Task NotReadAsync(int month) => L.Readings.CaptureAsync(new CaptureRequest(Months[month], [new CaptureEntry(Ana.Id, null, null, null, "Gate locked", null)]), default);
        public Task<RunSummary> GenerateAsync(int month) => L.BillRuns.GenerateAsync(new GenerateRequest(Months[month], BillRunScope.Location, null), default);

        public async Task<BillDetail> BillAsync(int month)
        {
            var id = await L.Db.Bills.AsNoTracking().Where(b => b.BillingPeriodId == Months[month]).Select(b => b.Id).SingleAsync();
            return await L.BillRuns.GetBillAsync(id, default);
        }

        public async Task<BillDetail> PostedAsync(int month)
        {
            await L.BillRuns.PostAsync((await GenerateAsync(month)).Id, default);
            return await BillAsync(month);
        }
    }

    /// <summary>Ana's meter starts at 100 in October. Up to 10 m³ costs 150.00; above it, all of it costs 18.00 a m³. October (112) is billed.</summary>
    private static async Task<Ctx> SetUpAsync(TestDatabase? database = null, bool billOctober = true)
    {
        var l = await Location.CreateAsync(database);
        var route = await l.AddRouteAsync();
        var ana = await l.AddConsumerAsync("Ana", route);
        var meter = await l.Meters.SaveAsync(null, new MeterRequest("M-1", null, "1/2", null), default);
        await l.Meters.AssignAsync(ana.Id, new AssignMeterRequest(meter.Id, Install, 100m), default);
        var residential = (await l.ResidentialAsync()).Id;
        await l.Rates.SaveAsync(null, new RateSetRequest("2026 tariff", RateMethod.WholeUsageBracket, RateScope.Location, null, new DateOnly(2026, 1, 1), null, true,
            [new RateTierRequest(residential, null, 10, 0m, 150m), new RateTierRequest(residential, null, null, 18m, 0m)]), default);
        var months = new Dictionary<int, Guid>();
        foreach (var month in new[] { 9, 10, 11, 12 })
        {
            months[month] = (await l.Periods.CreateAsync(2026, month, default)).Id;
            DateOnly On(int day) => new(2026, month, day);
            await l.Periods.SaveScheduleAsync(months[month], new ScheduleRequest(route.ZoneId, "Juan", On(1), On(5), On(8), On(20), On(25), On(28)), default);
        }
        var c = new Ctx(l, ana, months);
        await c.ReadAsync(10, 112m);
        if (billOctober) await c.PostedAsync(10);
        return c;
    }

    private static IEnumerable<string> Water(BillDetail bill) => bill.Lines.Where(l => l.Kind == BillLineKind.Water).Select(l => $"{l.Description} = {l.Amount:0.00}");

    [Fact]
    public Task AMonthReadButNeverBilled_GoesOnTheNextBill_EachMonthPricedByItsOwnReading() => ReadButNeverBilledAsync(null);

    [Fact]
    public async Task TheSame_OnARelationalDatabase()
    {
        using var database = new SqliteTestDatabase();
        await ReadButNeverBilledAsync(database);
    }

    private static async Task ReadButNeverBilledAsync(TestDatabase? database)
    {
        var c = await SetUpAsync(database);
        await using var _ = c.L;
        await c.ReadAsync(11, 127m);
        await c.ReadAsync(12, 135m);

        await c.GenerateAsync(12);
        await c.GenerateAsync(12); // making them again changes nothing
        var bill = await c.BillAsync(12);

        (bill.PreviousReading, bill.CurrentReading, bill.Consumption, bill.CurrentCharges).Should().Be((112m, 135m, 23m, 15 * 18m + 150m));
        Water(bill).Should().Equal("November 2026: 15 m³ × 18 (over 10 m³) = 270.00", "December 2026: Fixed charge (up to 10 m³) = 150.00");
        bill.CoveredMonths.Should().Equal(new CoveredMonth("November 2026", 15m, true));
        bill.Warnings.Should().Contain("Earlier months");
        (bill.PeriodFrom, bill.PeriodTo).Should().Be((new DateOnly(2026, 11, 1), new DateOnly(2026, 12, 31)));
        (await c.L.Db.BillCoveredMonths.CountAsync()).Should().Be(1);

        await c.L.BillRuns.PostAsync((await c.L.BillRuns.ListRunsAsync(c.Months[12], default)).Single().Id, default);
        (await c.L.Periods.GetUnbilledAsync(c.Months[11], default)).Consumers.Should().BeEmpty();
        (await c.L.Periods.GetUnbilledAsync(c.Months[9], default)).Consumers.Should().BeEmpty("the meter was fitted later");
    }

    [Fact]
    public async Task OnceCaughtUp_TheEarlierMonthIsNotBilledAgain_UntilThatBillIsRemoved()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var november = await c.ReadAsync(11, 127m, approve: false);
        await c.GenerateAsync(11); // left out: not approved yet
        await c.ReadAsync(12, 135m);
        var bill = await c.PostedAsync(12);

        var run = (await c.L.BillRuns.ListRunsAsync(c.Months[11], default)).Single();
        (await c.L.BillRuns.GetExceptionsAsync(run.Id, default)).Single().Should().Match<ExceptionDto>(e => e.Kind == "ReadingNotApproved" && e.BilledWith == "December 2026");
        (await c.L.Readings.ApproveAsync([november], default)).Single().Error.Should().Contain("already on the bill of December 2026");
        (await c.L.Readings.CaptureAsync(new CaptureRequest(c.Months[11], [new CaptureEntry(c.Ana.Id, 128m, null, null, null, null)]), default)).Single().Error.Should().Contain("December 2026");
        run = await c.GenerateAsync(11);
        (run.Drafts, run.Exceptions).Should().Be((0, 0));
        (await c.L.Periods.GetUnbilledAsync(c.Months[11], default)).Consumers.Should().BeEmpty();

        await c.L.BillRuns.RemoveBillAsync(bill.Id, new RemoveRunRequest("Bill November first"), default);
        await c.L.Readings.ApproveAsync([november], default);
        (await c.PostedAsync(11)).CurrentCharges.Should().Be(270m);
        (await c.PostedAsync(12)).Should().Match<BillDetail>(b => b.CurrentCharges == 150m && b.CoveredMonths!.Count == 0);
    }

    [Fact]
    public async Task AMonthNotRead_SharesTheWaterEvenly_OrIsPricedTogether()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        await c.NotReadAsync(11);
        await c.ReadAsync(12, 137m);

        await c.GenerateAsync(12);
        var split = await c.BillAsync(12);
        (split.Consumption, split.CurrentCharges).Should().Be((25m, 12 * 18m + 13 * 18m));
        split.CoveredMonths.Should().Equal(new CoveredMonth("November 2026", 12m, false));

        var settings = new BillSettingsService(c.L.Uow);
        (await settings.GetCatchUpAsync(default)).Should().Be(new CatchUpRulesDto(true, CatchUpPricing.ByMonth));
        (await settings.SaveCatchUpAsync(new CatchUpRulesDto(true, CatchUpPricing.Together), default)).Pricing.Should().Be(CatchUpPricing.Together);
        await c.GenerateAsync(12);
        Water(await c.BillAsync(12)).Should().Equal("25 m³ × 18 (over 10 m³) = 450.00");
    }

    [Fact]
    public async Task SwitchedOff_TheReadMonthIsLeftForStaff()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        await new BillSettingsService(c.L.Uow).SaveCatchUpAsync(new CatchUpRulesDto(false, CatchUpPricing.ByMonth), default);
        await c.ReadAsync(11, 127m);
        await c.ReadAsync(12, 135m);

        (await c.PostedAsync(12)).Should().Match<BillDetail>(b => b.PreviousReading == 127m && b.CurrentCharges == 150m && b.CoveredMonths!.Count == 0);
        (await c.PostedAsync(11)).CurrentCharges.Should().Be(270m);
    }

    [Fact]
    public async Task AnEarlierMonthWithItsOwnBill_IsNeverChargedTwice()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        await c.ReadAsync(11, 127m);
        await c.ReadAsync(12, 135m);
        var december = await c.GenerateAsync(12); // takes November along
        await c.PostedAsync(11);                  // then November is billed after all

        await ((Func<Task>)(() => c.L.BillRuns.PostAsync(december.Id, default))).Should().ThrowAsync<RuleException>().WithMessage("*earlier month's bill changed*");
        (await c.PostedAsync(12)).Should().Match<BillDetail>(b => b.PreviousReading == 127m && b.CurrentCharges == 150m);
        (await c.L.Db.LedgerEntries.Where(l => l.ConsumerId == c.Ana.Id).SumAsync(l => l.Debit)).Should().Be(12 * 18m + 270m + 150m);
    }

    [Fact]
    public async Task ADraftOfTheEarlierMonth_IsNotTakenAlong_AndGoesOutOfDateOnceTheMonthIsCaughtUp()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        await c.ReadAsync(11, 127m);
        await c.ReadAsync(12, 135m);
        await c.GenerateAsync(12);
        var november = await c.GenerateAsync(11);
        await c.L.BillRuns.PostAsync((await c.L.BillRuns.ListRunsAsync(c.Months[12], default)).Single().Id, default)
            .ContinueWith(t => t.IsFaulted.Should().BeTrue("November has its own draft now"));

        await c.GenerateAsync(12);
        (await c.BillAsync(12)).CurrentCharges.Should().Be(150m);
        (await c.L.BillRuns.PostAsync(november.Id, default)).TotalCharges.Should().Be(270m);
    }

    [Fact]
    public async Task ABillStartsFromTheLastBilledReading_EvenWhenThatWasCorrectedLater()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        await c.NotReadAsync(11);
        await c.ReadAsync(12, 137m); // counted from October's 112
        await c.ReadAsync(11, 127m); // November's reading turns up
        await c.PostedAsync(11);

        (await c.PostedAsync(12)).Should().Match<BillDetail>(b => b.PreviousReading == 127m && b.Consumption == 10m && b.CurrentCharges == 150m);
    }

    [Fact]
    public async Task MonthsBeforeTheAccount_AreNotCharged()
    {
        var c = await SetUpAsync(billOctober: false);
        await using var _ = c.L;
        (await c.PostedAsync(10)).Should().Match<BillDetail>(b => b.CoveredMonths!.Count == 0 && b.CurrentCharges == 216m);
    }

    // ── Locking ────────────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LockingAMonthWithUnbilledConsumers_AsksWhy_AndCarriesTheirWaterOrLeavesIt(bool carry)
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        await c.ReadAsync(11, 127m);
        var unbilled = await c.L.Periods.GetUnbilledAsync(c.Months[11], default);
        unbilled.CanCarry.Should().BeTrue();
        unbilled.Consumers.Single().Should().Match<UnbilledConsumer>(u => u.ConsumerName == "Ana" && u.Kind == "NotMade" && u.Usage == 15m);

        await ((Func<Task>)(() => c.L.Periods.SetLockedAsync(c.Months[11], true, default))).Should().ThrowAsync<RuleException>().WithMessage("*November 2026 while 1 consumer has no bill*required*");
        var locked = await c.L.Periods.SetLockedAsync(c.Months[11], true, default, "Late reading", carry);
        (locked.IsLocked, locked.UnbilledCount, locked.UnbilledReason, locked.CarryUnbilled).Should().Be((true, 1, "Late reading", carry));

        // The last usage, if the service ended now, follows the same choice.
        var consumer = await c.L.Db.Consumers.AsNoTracking().SingleAsync(x => x.Id == c.Ana.Id);
        (await FinalCharge.WorkOutAsync(c.L.Db, consumer, new DateOnly(2026, 12, 18), 135m, default)).Usage.Should().Be(carry ? 23m : 8m);

        await c.ReadAsync(12, 135m);
        (await c.PostedAsync(12)).CurrentCharges.Should().Be(carry ? 420m : 150m);
    }

    [Fact]
    public async Task AMonthWithEveryoneBilled_LocksWithoutAReason()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var locked = await c.L.Periods.SetLockedAsync(c.Months[10], true, default);
        (locked.IsLocked, locked.UnbilledCount, locked.UnbilledReason, locked.CarryUnbilled).Should().Be((true, 0, null, false));
    }

    // ── Flat rate ──────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task AFlatRateConsumerLeftOutForWantOfASchedule_PaysThatMonthToo()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        (await c.L.Db.Consumers.SingleAsync(x => x.Id == c.Ana.Id)).FlatRateAmount = 200m;
        c.L.Db.ReadingSchedules.Remove(await c.L.Db.ReadingSchedules.SingleAsync(s => s.BillingPeriodId == c.Months[11]));
        await c.L.Db.SaveChangesAsync();
        (await c.GenerateAsync(11)).Exceptions.Should().Be(1);

        var bill = await c.PostedAsync(12);

        Water(bill).Should().Equal("November 2026: Flat rate = 200.00", "December 2026: Flat rate = 200.00");
        bill.CurrentCharges.Should().Be(400m);
    }

    // ── The sums ───────────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(25, 2, "12,13")]
    [InlineData(24, 3, "8,8,8")]
    [InlineData(1, 3, "0,0,1")]
    [InlineData(10.5, 2, "5.25,5.25")]
    [InlineData(0.005, 2, "0.002,0.003")]
    public void WaterIsSharedEvenly_InWholeCubicMetresWhenItCan(decimal total, int months, string expected)
    {
        var shares = CatchUpBook.Split(total, months);
        string.Join(",", shares.Select(s => s.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture))).Should().Be(expected);
        shares.Sum().Should().Be(total);
    }

    [Fact]
    public void ADiscountLimit_IsJudgedMonthByMonth()
    {
        TariffTier[] tiers = [new(10, 0m, 150m), new(null, 18m, 0m)];
        BillComputation Bill(DiscountConsumptionRule rule, params decimal[] use) => BillCalculator.Compute(new BillInput(use.Sum(), RateMethod.WholeUsageBracket, tiers, 0m,
            [new DiscountInput("Senior", DiscountMethod.Percent, 10m, 20m, null, ConsumptionRule: rule)], Parts: use.Select((u, i) => new UsagePart($"Month {i + 1}", u)).ToList()));

        Bill(DiscountConsumptionRule.OnlyIfBillAtMost, 15m, 15m).CurrentCharges.Should().Be(540m - 54m, "30 in all, but each month is within 20");
        Bill(DiscountConsumptionRule.OnlyIfBillAtMost, 15m, 30m).CurrentCharges.Should().Be(810m - 27m, "only the first month is");
        Bill(DiscountConsumptionRule.OnlyIfBillAtMost, 25m, 30m).CurrentCharges.Should().Be(990m);
        Bill(DiscountConsumptionRule.FirstCubicMetersOnly, 15m, 30m).CurrentCharges.Should().Be(810m - 27m - 36m);
    }
}
