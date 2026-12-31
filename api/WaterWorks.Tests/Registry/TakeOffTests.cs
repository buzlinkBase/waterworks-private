using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Core.Periods;
using WaterWorks.Core.Readings;
using WaterWorks.Core.Registry;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.Disconnections;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Registry;

/// <summary>
/// Today is 2026-12-18. Ana (meter M-1) owes 378.00 for November, billed up to 121.
/// The rate: 150.00 for the first 10 m³, then 18.00 for every m³ once above it.
/// </summary>
public class TakeOffTests
{
    private static readonly DateOnly Today = new(2026, 12, 18);

    private static async Task<(DisconnectionTests.Ctx C, Guid Assignment)> SetUpAsync()
    {
        var c = await DisconnectionTests.SetUpAsync();
        return (c, (await c.L.Consumers.GetAsync(c.Ana.Id, false, default)).Meters.Single().AssignmentId);
    }

    private static async Task<BillingPeriodDto> DecemberAsync(DisconnectionTests.Ctx c)
    {
        var period = await c.L.Periods.CreateAsync(2026, 12, default);
        await c.L.Periods.SaveScheduleAsync(period.Id, new ScheduleRequest(c.Route.ZoneId, "Juan", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 5),
            new DateOnly(2026, 12, 8), new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 25), new DateOnly(2026, 12, 28)), default);
        return await c.L.Db.BillingPeriods.AsNoTracking().Where(p => p.Id == period.Id).Select(p => new BillingPeriodDto(p.Id)).SingleAsync();
    }
    private sealed record BillingPeriodDto(Guid Id);

    private static async Task ReadAsync(DisconnectionTests.Ctx c, Guid period, decimal reading)
    {
        var read = (await c.L.Readings.CaptureAsync(new CaptureRequest(period, [new CaptureEntry(c.Ana.Id, reading, null, null, null, null)]), default)).Single();
        await c.L.Readings.ApproveAsync([read.ReadingId!.Value], default);
    }

    private static async Task<decimal> BalanceAsync(DisconnectionTests.Ctx c) => (await c.L.Consumers.GetAsync(c.Ana.Id, true, default)).Balance!.Value;

    [Fact]
    public async Task TheUsageSinceTheLastBill_IsCharged_AsThePreviewSaid_AndTheNextMeterCountsOnlyItsOwn()
    {
        var (c, id) = await SetUpAsync();
        await using var _ = c.L;
        var preview = await c.L.Meters.PreviewUnassignAsync(id, null, 142.5m, default);
        (preview.NeedsReading, preview.BilledUpTo, preview.Usage, preview.Amount).Should().Be((true, 121m, 21.5m, 387m));

        await c.L.Meters.UnassignAsync(id, new UnassignMeterRequest(Today, 142.5m), default);

        (await BalanceAsync(c)).Should().Be(378m + 387m);
        var entry = await c.L.Db.LedgerEntries.AsNoTracking().SingleAsync(e => e.Reference == "Meter M-1");
        (entry.Kind, entry.Debit, entry.EntryDate, entry.Description).Should().Be((LedgerEntryKind.Bill, 387m, Today, "Last usage of meter M-1, 121 to 142.5 (21.5 m³)"));
        (await c.L.Db.MeterAssignments.AsNoTracking().SingleAsync()).LastChargeEntryId.Should().Be(entry.Id);
        (await c.L.Consumers.GetAsync(c.Ana.Id, false, default)).Meters.Single().LastCharge.Should().Be(387m);

        var fresh = await c.L.Meters.SaveAsync(null, new MeterRequest("M-2", null, "1/2", null), default);
        await c.L.Meters.AssignAsync(c.Ana.Id, new AssignMeterRequest(fresh.Id, Today, 5m), default);
        var december = await DecemberAsync(c);
        await ReadAsync(c, december.Id, 16m);
        await c.L.BillRuns.GenerateAsync(new GenerateRequest(december.Id, BillRunScope.Location, null), default);
        var bill = await c.L.Db.Bills.AsNoTracking().SingleAsync(b => b.BillingPeriodId == december.Id);
        (bill.MeterNo, bill.PreviousReading, bill.Consumption).Should().Be(("M-2", 5m, 11m));
    }

    [Fact]
    public async Task AReadingNotBilledYet_AndItsDraft_AreReplacedByTheCharge_SoNothingIsBilledTwice()
    {
        var (c, id) = await SetUpAsync();
        await using var _ = c.L;
        var december = await DecemberAsync(c);
        await ReadAsync(c, december.Id, 131m);
        await c.L.BillRuns.GenerateAsync(new GenerateRequest(december.Id, BillRunScope.Location, null), default);
        await ((Func<Task>)(() => c.L.Meters.UnassignAsync(id, new UnassignMeterRequest(Today, 130m), default))).Should().ThrowAsync<RuleException>().WithMessage("*below the last one, 131*");
        c.L.Db.ChangeTracker.Clear();

        await c.L.Meters.UnassignAsync(id, new UnassignMeterRequest(Today, 142.5m), default);

        (await BalanceAsync(c)).Should().Be(378m + 387m);
        (await c.L.Db.Bills.CountAsync(b => b.BillingPeriodId == december.Id)).Should().Be(0);
        var reading = await c.L.Db.Readings.AsNoTracking().SingleAsync(r => r.BillingPeriodId == december.Id);
        (reading.ReadingState, reading.RejectionReason).Should().Be((ReadingStatus.Rejected, "Charged when meter M-1 was taken off."));
    }

    [Fact]
    public async Task WithoutAReading_AReasonIsNeeded_AndTheLastReadingOnFileIsCharged()
    {
        var (c, id) = await SetUpAsync();
        await using var _ = c.L;
        await ReadAsync(c, (await DecemberAsync(c)).Id, 131m);
        await ((Func<Task>)(() => c.L.Meters.UnassignAsync(id, new UnassignMeterRequest(Today, null), default))).Should().ThrowAsync<RuleException>().WithMessage("Enter the meter reading, or say why*");
        c.L.Db.ChangeTracker.Clear();

        await c.L.Meters.UnassignAsync(id, new UnassignMeterRequest(Today, null, true, "Glass broken"), default);

        (await BalanceAsync(c)).Should().Be(378m + 150m);
        var ended = (await c.L.Consumers.GetAsync(c.Ana.Id, false, default)).Meters.Single();
        (ended.FinalReading, ended.UnreadableReason, ended.LastCharge).Should().Be((131m, "Glass broken", 150m));
    }

    [Fact]
    public async Task NothingUsed_ChargesNothing_AndAFlatRateNeedsNoReading()
    {
        var (c, id) = await SetUpAsync();
        await using var _ = c.L;
        await c.L.Meters.UnassignAsync(id, new UnassignMeterRequest(Today, 121m), default);
        (await BalanceAsync(c)).Should().Be(378m);

        var (flat, flatId) = await SetUpAsync();
        await using var __ = flat.L;
        (await flat.L.Db.Consumers.SingleAsync()).FlatRateAmount = 200m;
        await flat.L.Db.SaveChangesAsync();
        (await flat.L.Meters.PreviewUnassignAsync(flatId, null, null, default)).NeedsReading.Should().BeFalse();
        await flat.L.Meters.UnassignAsync(flatId, new UnassignMeterRequest(Today, null), default);
        (await BalanceAsync(flat)).Should().Be(378m);
    }

    [Fact]
    public async Task TheBillItCountedFrom_CanNoLongerBeRemoved()
    {
        var (c, id) = await SetUpAsync();
        await using var _ = c.L;
        var bill = await c.L.Db.Bills.AsNoTracking().SingleAsync();
        await c.L.Meters.UnassignAsync(id, new UnassignMeterRequest(Today, 142.5m), default);

        await ((Func<Task>)(() => c.L.BillRuns.RemoveBillAsync(bill.Id, new RemoveRunRequest("Wrong rate"), default))).Should().ThrowAsync<RuleException>().WithMessage("*meter was taken off after it*");
    }

    [Fact]
    public async Task ItIsNotDatedInTheFuture_OrInALockedMonth_NorTakenOffTwice()
    {
        var (c, id) = await SetUpAsync();
        await using var _ = c.L;
        (await c.L.Db.BillingPeriods.SingleAsync()).IsLocked = true;
        await c.L.Db.SaveChangesAsync();
        await ((Func<Task>)(() => c.L.Meters.UnassignAsync(id, new UnassignMeterRequest(Today.AddDays(1), 130m), default))).Should().ThrowAsync<RuleException>().WithMessage("*future*");
        await ((Func<Task>)(() => c.L.Meters.UnassignAsync(id, new UnassignMeterRequest(new DateOnly(2026, 11, 30), 130m), default))).Should().ThrowAsync<RuleException>().WithMessage("*November 2026 is locked*");
        await c.L.Meters.UnassignAsync(id, new UnassignMeterRequest(Today, 131m), default);
        await ((Func<Task>)(() => c.L.Meters.UnassignAsync(id, new UnassignMeterRequest(Today, 131m), default))).Should().ThrowAsync<RuleException>().WithMessage("*already removed*");
        (await BalanceAsync(c)).Should().Be(378m + 150m);
    }
}
