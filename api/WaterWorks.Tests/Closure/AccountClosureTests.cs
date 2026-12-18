using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Registry;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Closure;

public class AccountClosureTests
{
    private static readonly DateOnly Today = new(2026, 12, 18);

    private static async Task<(Location L, ConsumerDetail C)> SetUpAsync(decimal deposit = 0)
    {
        var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var c = await l.AddConsumerAsync("Ana Cruz", route);
        if (deposit > 0)
        {
            var app = new ServiceApplication
            {
                Id = Guid.NewGuid(), ApplicationNumber = "SA-1", ApplicationState = ApplicationStatus.Completed, ApplicantName = "Ana Cruz",
                ClassificationId = c.ClassificationId, RouteId = c.RouteId, RequestedBy = "x", ConsumerId = c.Id,
            };
            app.Fees.Add(new ServiceApplicationFee { Id = Guid.NewGuid(), Description = "Meter deposit", Amount = deposit, IsDeposit = true });
            l.Db.ServiceApplications.Add(app);
            await l.Db.SaveChangesAsync();
        }
        return (l, c);
    }

    [Fact]
    public async Task ClosingAnAccountInCredit_RefundsTheDeposit_AndStopsBilling()
    {
        var (l, c) = await SetUpAsync(deposit: 500);
        await using var _ = l;
        var preview = await l.Closures.PreviewAsync(c.Id, default);
        preview.CanClose.Should().BeTrue();
        preview.DepositRefund.Should().Be(500);

        var closure = await l.Closures.CloseAsync(c.Id, new CloseAccountRequest("Moved away", null, null, false), default);
        closure.DepositRefunded.Should().Be(500);
        (await l.Db.Consumers.SingleAsync()).ConsumerState.Should().Be(ConsumerStatus.Closed);
        (await l.Closures.GetAsync(c.Id, default))!.Reason.Should().Be("Moved away");
    }

    [Fact]
    public async Task TheDeposit_IsAppliedToWhatIsOwed_AndOnlyTheRestIsRefunded()
    {
        var (l, c) = await SetUpAsync(deposit: 500);
        await using var _ = l;
        await l.Consumers.AddOpeningBalanceAsync(c.Id, new OpeningBalanceRequest(Today, 320m, null), default);

        var closure = await l.Closures.CloseAsync(c.Id, new CloseAccountRequest("Moved away", null, null, false), default);
        closure.DepositApplied.Should().Be(320);
        closure.DepositRefunded.Should().Be(180);
        (await l.Db.LedgerEntries.Where(e => e.ConsumerId == c.Id).SumAsync(e => e.Debit - e.Credit)).Should().Be(0);
    }

    [Fact]
    public async Task AnAccountThatStillOwes_CannotBeClosed()
    {
        var (l, c) = await SetUpAsync(deposit: 100);
        await using var _ = l;
        await l.Consumers.AddOpeningBalanceAsync(c.Id, new OpeningBalanceRequest(Today, 320m, null), default);

        var preview = await l.Closures.PreviewAsync(c.Id, default);
        preview.StillOwed.Should().Be(220);
        preview.CanClose.Should().BeFalse();
        var close = () => l.Closures.CloseAsync(c.Id, new CloseAccountRequest("Moved away", null, null, false), default);
        await close.Should().ThrowAsync<RuleException>().WithMessage("*still owes 220.00*");
    }

    [Fact]
    public async Task ClosingNeedsAReason_AndTheAccountClosesOnce()
    {
        var (l, c) = await SetUpAsync();
        await using var _ = l;
        var noReason = () => l.Closures.CloseAsync(c.Id, new CloseAccountRequest(" ", null, null, false), default);
        await noReason.Should().ThrowAsync<RuleException>();

        await l.Closures.CloseAsync(c.Id, new CloseAccountRequest("Demolished", null, null, false), default);
        var again = () => l.Closures.CloseAsync(c.Id, new CloseAccountRequest("Again", null, null, false), default);
        await again.Should().ThrowAsync<RuleException>().WithMessage("*already closed*");
    }

    [Fact]
    public async Task ClosingTakesTheMeterOut_WithTheFinalReading()
    {
        var (l, c) = await SetUpAsync();
        await using var _ = l;
        var meter = await l.Meters.SaveAsync(null, new MeterRequest("M-100", null, null, null), default);
        await l.Meters.AssignAsync(c.Id, new AssignMeterRequest(meter.Id, new DateOnly(2026, 1, 1), 10m), default);

        await l.Closures.CloseAsync(c.Id, new CloseAccountRequest("Moved away", null, 55m, false), default);
        var a = await l.Db.MeterAssignments.SingleAsync();
        a.ToDate.Should().Be(Today);
        a.FinalReading.Should().Be(55m);
        (await l.Db.Meters.SingleAsync()).MeterState.Should().Be(MeterStatus.Removed);
    }
}

public class ConsumerActivityTests
{
    [Fact]
    public async Task OnlyTheKindsTheCallerMaySee_AreReturned()
    {
        await using var l = await Location.CreateAsync();
        var c = await l.AddConsumerAsync("Ana Cruz", await l.AddRouteAsync());
        var all = await l.Activity.GetAsync(c.Id, new ActivityAccess(true, true, true, true, true), default);
        all.Payments.Should().BeEmpty();
        all.Orders.Should().BeEmpty();
        var some = await l.Activity.GetAsync(c.Id, new ActivityAccess(false, true, false, false, false), default);
        some.Payments.Should().BeNull();
        some.Memos.Should().BeEmpty();
        some.Discounts.Should().BeNull();
    }
}
