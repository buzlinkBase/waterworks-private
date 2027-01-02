using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Cashiering;
using WaterWorks.Domain.Entities;
using WaterWorks.Domain.Setup;
using WaterWorks.Tests.Penalties;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Billing;

/// <summary>Ana's December bill is 378.00 of water: dated the 8th, due the 20th, penalty date the 25th.</summary>
public class BillRemarksTests
{
    private static async Task<(PenaltyTests.Setup S, Bill December)> SeededAsync()
    {
        var l = await Location.CreateAsync(lateAndEarly: true);
        // The setup ran on the real clock; these bills are of December 2026.
        foreach (var p in l.Db.PenaltyRules) p.EffectiveFrom = new DateOnly(2026, 12, 1);
        foreach (var e in l.Db.EarlyPaymentRules) e.EffectiveFrom = new DateOnly(2026, 12, 1);
        await l.Db.SaveChangesAsync();
        var s = await PenaltyTests.SetUpAsync(none: true, existing: l);
        return (s, await l.Db.Bills.AsNoTracking().SingleAsync());
    }

    [Fact]
    public async Task ANewLocation_StartsWithBothAtFivePercent_AndOneWithItsOwnRuleKeepsIt()
    {
        await using var l = await Location.CreateAsync(lateAndEarly: true);
        var late = await l.Db.PenaltyRules.SingleAsync();
        var early = await l.Db.EarlyPaymentRules.SingleAsync();
        (late.IsEnabled, late.Method, late.Value, late.Recurrence).Should().Be((true, PenaltyMethod.Percent, 5m, PenaltyRecurrence.Once));
        (early.IsEnabled, early.Method, early.Value, early.Lead).Should().Be((true, EarlyPaymentMethod.Percent, 5m, SeedDefaults.EarlyDiscountDays));
        early.EffectiveFrom.Should().BeOnOrAfter(new DateOnly(2026, 12, 1), "old bills are never rewarded");

        // The location's own choice, one of them turned off, outlives the next release's catch-up.
        late.Value = 2m; early.IsEnabled = false;
        (await l.Db.LocationProfiles.SingleAsync()).SeedVersion = 0;
        await l.Db.SaveChangesAsync();
        await new WaterWorks.Core.Setup.LocationSetupService(l.Uow, l.Tenant, TimeProvider.System, Microsoft.Extensions.Logging.Abstractions.NullLogger<WaterWorks.Core.Setup.LocationSetupService>.Instance).SetupAsync(default);

        (await l.Db.PenaltyRules.SingleAsync()).Value.Should().Be(2m);
        (await l.Db.EarlyPaymentRules.SingleAsync()).IsEnabled.Should().BeFalse();
    }

    [Fact]
    public async Task TheLateChargeOnTheStatement_IsWhatTheNextBillCharges()
    {
        var (s, december) = await SeededAsync();
        await using var _ = s.L;
        var remarks = (await s.L.BillRuns.GetBillAsync(december.Id, default)).Remarks!;
        remarks.Should().Be(new BillRemarks(18.90m, new DateOnly(2026, 12, 25), 18.90m, new DateOnly(2026, 12, 15)));

        var january = await PenaltyTests.OnlyBillAsync(s.L, await PenaltyTests.BillMonthAsync(s, 2027, 1, 131m));
        january.Lines.Single(x => x.Kind == BillLineKind.Penalty).Amount.Should().Be(remarks.LateCharge);
        january.Remarks!.LateCharge.Should().Be(7.50m, "5% of this bill's 150.00, not of its penalty");
    }

    [Fact]
    public async Task TheEarlyDiscountOnTheStatement_IsWhatTheNextBillTakesOff()
    {
        var (s, december) = await SeededAsync();
        await using var _ = s.L;
        var remarks = (await s.L.BillRuns.GetBillAsync(december.Id, default)).Remarks!;
        s.L.Time.Advance(TimeSpan.FromDays(-3)); // December 15, the last day
        await s.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        await s.L.Cashiering.ReceiveAsync(new ReceivePaymentRequest(s.Ana.Id, s.Cash.Id, 378m, null, null, null, Guid.NewGuid().ToString()), default);

        var january = await PenaltyTests.OnlyBillAsync(s.L, await PenaltyTests.BillMonthAsync(s, 2027, 1, 131m));
        (january.PreviousBalance, january.Remarks!.EarlyCredited).Should().Be((-remarks.EarlyDiscount, remarks.EarlyDiscount));
    }

    [Fact]
    public async Task ABillMadeAhead_StillNamesTheDiscountItCounts_AndTheBillAfterItDoesNot()
    {
        var (s, _) = await SeededAsync(); // today is December 18, 2026
        await using var l = s.L;
        await s.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        Task<PaymentDto> Pay(decimal amount) => s.L.Cashiering.ReceiveAsync(new ReceivePaymentRequest(s.Ana.Id, s.Cash.Id, amount, null, null, null, Guid.NewGuid().ToString()), default);
        await Pay(378m); // after December's last day to earn it
        var january = await PenaltyTests.BillMonthAsync(s, 2027, 1, 131m);
        await s.L.BillRuns.PostAsync(january.Id, default);
        await Pay(150m); // in December: before January's bill is even dated

        var run = await PenaltyTests.BillMonthAsync(s, 2027, 2, 141m);
        var february = await PenaltyTests.OnlyBillAsync(s.L, run);
        (february.AdvanceBefore, february.Remarks!.EarlyCredited, february.Remarks.EarlyCreditedFor).Should().Be((7.50m, 7.50m, "January 2027"));
        (await PenaltyTests.OnlyBillAsync(s.L, january)).Remarks!.EarlyCredited.Should().Be(0m, "January was posted before it was earned");

        await s.L.BillRuns.PostAsync(run.Id, default);
        (await PenaltyTests.OnlyBillAsync(s.L, run)).Remarks!.EarlyCredited.Should().Be(7.50m, "a reprint says the same");
        (await PenaltyTests.OnlyBillAsync(s.L, await PenaltyTests.BillMonthAsync(s, 2027, 3, 151m))).Remarks!.EarlyCredited.Should().Be(0m, "February had it");
    }

    [Fact]
    public async Task WithoutRules_OrForAPenaltyExemptConsumer_ThereIsNothingToSay()
    {
        var (s, december) = await SeededAsync();
        await using var _ = s.L;
        (await s.L.Db.Consumers.SingleAsync()).PenaltyExempt = true;
        foreach (var e in s.L.Db.EarlyPaymentRules) e.IsEnabled = false;
        await s.L.Db.SaveChangesAsync();

        (await s.L.BillRuns.GetBillAsync(december.Id, default)).Remarks.Should().Be(BillRemarks.None);
    }
}
