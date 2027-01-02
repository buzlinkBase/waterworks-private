using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Cashiering;
using WaterWorks.Core.Common;
using WaterWorks.Core.Periods;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.Disconnections;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Locking;

public class PeriodLockingTests
{
    /// <summary>November 2026 has one posted bill (B-00000001, 378.00).</summary>
    private static Task<DisconnectionTests.Ctx> SetUpAsync() => DisconnectionTests.SetUpAsync();

    private static async Task<Guid> NovemberAsync(Location l) => (await l.Db.BillingPeriods.SingleAsync(p => p.Month == 11)).Id;

    [Fact]
    public async Task LockingAMonth_NeedsEveryBillPosted_AndRecordsWhoLockedIt()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var period = await NovemberAsync(c.L);
        var bill = await c.L.Db.Bills.SingleAsync();
        bill.BillState = BillStatus.Draft; // as if one more bill were still a draft
        await c.L.Db.SaveChangesAsync();

        var early = () => c.L.Periods.SetLockedAsync(period, true, default);
        await early.Should().ThrowAsync<RuleException>().WithMessage("*still has 1 draft bill*");
        (await c.L.Periods.GetAsync(period, default)).DraftBills.Should().Be(1);

        bill.BillState = BillStatus.Posted;
        await c.L.Db.SaveChangesAsync();
        var locked = await c.L.Periods.SetLockedAsync(period, true, default);

        (locked.IsLocked, locked.LockedBy, locked.LockedAt is not null, locked.DraftBills).Should().Be((true, "cashier@example.com", true, 0));
    }

    [Fact]
    public async Task ReopeningAMonth_NeedsAReason_WhichIsKeptWithWhoAndWhen()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var period = await NovemberAsync(c.L);
        await c.L.Periods.SetLockedAsync(period, true, default);

        var silent = () => c.L.Periods.SetLockedAsync(period, false, default, " ");
        await silent.Should().ThrowAsync<RuleException>().WithMessage("The reason for reopening the month is required.");
        var open = await c.L.Periods.SetLockedAsync(period, false, default, "Wrong rate found after posting");

        (open.IsLocked, open.LockedBy, open.UnlockedBy, open.UnlockReason).Should().Be((false, null, "cashier@example.com", "Wrong rate found after posting"));
        open.UnlockedAt.Should().NotBeNull();

        var relocked = await c.L.Periods.SetLockedAsync(period, true, default);
        (relocked.IsLocked, relocked.UnlockReason).Should().Be((true, "Wrong rate found after posting"), "the last reopening stays on record");
    }

    [Fact]
    public async Task InALockedMonth_NoMoreBillsCanBePosted_ButTheyCanStillBeReleased()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var period = await NovemberAsync(c.L);
        var run = await c.L.Db.BillRuns.SingleAsync();
        await c.L.Periods.SetLockedAsync(period, true, default);

        var post = () => c.L.BillRuns.PostAsync(run.Id, default);
        await post.Should().ThrowAsync<RuleException>().WithMessage("*November 2026 is locked*");
        (await c.L.BillRuns.ReleaseAsync(run.Id, default)).Released.Should().Be(1);
    }

    // ── Removing ──

    [Fact]
    public async Task AnUnusedMonth_CanBeRemovedWithItsDates_AndAddedAgain()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var december = await c.L.Periods.CreateAsync(2026, 12, default, copySchedules: true);
        december.Zones.Should().Contain(z => z.Schedule != null);
        (await c.L.Periods.ListAsync(default)).Single(p => p.Id == december.Id).CanRemove.Should().BeTrue();

        await c.L.Periods.DeleteAsync(december.Id, default);

        (await c.L.Db.BillingPeriods.IgnoreQueryFilters().AnyAsync(p => p.Id == december.Id)).Should().BeFalse("it is really deleted");
        (await c.L.Db.ReadingSchedules.IgnoreQueryFilters().AnyAsync(s => s.BillingPeriodId == december.Id)).Should().BeFalse();
        (await c.L.Periods.CreateAsync(2026, 12, default, copySchedules: true)).Name.Should().Be("December 2026");
    }

    [Fact]
    public async Task AMonthInUse_OrLocked_CannotBeRemoved()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var november = await NovemberAsync(c.L);
        (await c.L.Periods.ListAsync(default)).Single(p => p.Id == november).CanRemove.Should().BeFalse();
        var used = () => c.L.Periods.DeleteAsync(november, default);
        await used.Should().ThrowAsync<RuleException>().WithMessage("November 2026 is in use*");

        var december = await c.L.Periods.CreateAsync(2026, 12, default);
        await c.L.Periods.SetLockedAsync(december.Id, true, default, "Test");
        (await c.L.Periods.ListAsync(default)).Single(p => p.Id == december.Id).CanRemove.Should().BeFalse();
        var locked = () => c.L.Periods.DeleteAsync(december.Id, default);
        await locked.Should().ThrowAsync<RuleException>().WithMessage("December 2026 is locked*");
    }

    // ── Payments ───────────────────────────────────────────────────────────────────────────────────

    private static async Task<ReceivePaymentRequest> PayOnAsync(DisconnectionTests.Ctx c, DateOnly? date, decimal amount = 10m)
    {
        if (await c.L.Cashiering.GetMySessionAsync(default) is null) await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        return new ReceivePaymentRequest(c.Ana.Id, c.Cash.Id, amount, date, null, null, Guid.NewGuid().ToString());
    }

    [Fact]
    public async Task APaymentDatedToday_IsAlwaysAllowed_EvenWhenTheMonthIsLocked()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        // December is the current month: lock it and pay today.
        var december = await c.L.Periods.CreateAsync(2026, 12, default);
        await c.L.Periods.SetLockedAsync(december.Id, true, default, "Test");

        var paid = await c.L.Cashiering.ReceiveAsync(await PayOnAsync(c, null), default, canBackdate: false);

        paid.TransactionDate.Should().Be(new DateOnly(2026, 12, 18));
    }

    [Fact]
    public async Task Backdating_NeedsThePermission_AsWellAsTheLocationLimit()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        (await c.L.Db.LocationSettings.SingleAsync(x => x.Key == "payments.backdating-max-days")).Value = "5";
        await c.L.Db.SaveChangesAsync();
        var yesterday = new DateOnly(2026, 12, 17);

        var denied = async () => await c.L.Cashiering.ReceiveAsync(await PayOnAsync(c, yesterday), default, canBackdate: false);
        await denied.Should().ThrowAsync<RuleException>().WithMessage("*needs the permission to backdate*");

        (await c.L.Cashiering.ReceiveAsync(await PayOnAsync(c, yesterday), default, canBackdate: true)).TransactionDate.Should().Be(yesterday);
    }

    [Fact]
    public async Task APaymentCannotBeDatedIntoALockedMonth()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        (await c.L.Db.LocationSettings.SingleAsync(x => x.Key == "payments.backdating-max-days")).Value = "30";
        await c.L.Db.SaveChangesAsync();
        await c.L.Periods.SetLockedAsync(await NovemberAsync(c.L), true, default);

        var locked = async () => await c.L.Cashiering.ReceiveAsync(await PayOnAsync(c, new DateOnly(2026, 11, 30)), default);
        await locked.Should().ThrowAsync<RuleException>().WithMessage("*November 2026 is locked*");

        // Reopened: the same date is accepted.
        await c.L.Periods.SetLockedAsync(await NovemberAsync(c.L), false, default, "Late deposit slip");
        (await c.L.Cashiering.ReceiveAsync(await PayOnAsync(c, new DateOnly(2026, 11, 30)), default)).TransactionDate.Should().Be(new DateOnly(2026, 11, 30));
    }
}
