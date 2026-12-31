using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Adjustments;
using WaterWorks.Core.Aging;
using WaterWorks.Core.Common;
using WaterWorks.Core.Disputes;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Disconnections;

public class DisputeAndAgingTests
{
    private static DisputeService Disputes(Location l) => new(l.Uow, l.User, l.Time, l.Adjustments);
    private static async Task<Guid> BillAsync(Location l) => (await Disputes(l).SearchBillsAsync("B-00000001", default)).Single().Id;

    [Fact]
    public async Task ADisputedBill_IsHeldFromDisconnection_UntilItIsClosed()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var service = Disputes(c.L);
        (await service.GetRulesAsync(default)).Should().Be(new DisputeRulesDto(true, true), "both holds are on unless the location turns them off");

        var bill = await BillAsync(c.L);
        var d = await service.RaiseAsync(new RaiseDisputeRequest(bill, "Meter was read wrong"), default);
        d.Status.Should().Be("Open");
        (await c.L.Disconnections.GetCandidatesAsync(default)).Should().BeEmpty();

        var again = () => service.RaiseAsync(new RaiseDisputeRequest(bill, "Again"), default);
        await again.Should().ThrowAsync<RuleException>().WithMessage("*already has an open dispute*");

        (await service.CloseAsync(d.Id, new CloseDisputeRequest("Reading confirmed", false), default)).Status.Should().Be("Resolved");
        (await c.L.Disconnections.GetCandidatesAsync(default)).Should().HaveCount(1);
    }

    private static void AsApprover(Location l) { l.User.UserId = Guid.Parse("aaaaaaaa-2222-2222-2222-222222222222"); l.User.Name = "manager@example.com"; }
    private static CorrectDisputeRequest TooMuch(decimal correct) => new(MemoKind.Credit, correct, "Meter was read wrong");

    [Fact]
    public async Task ACreditMemoForADispute_KeepsItOpenAndHeld_AndClosesItOnceApproved()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var service = Disputes(c.L);
        var d = await service.RaiseAsync(new RaiseDisputeRequest(await BillAsync(c.L), "Too high"), default);

        var waiting = await service.CorrectAsync(d.Id, TooMuch(d.CorrectedCharges - 78m), default);
        (waiting.Status, waiting.Memo!.Kind, waiting.Memo.Amount, waiting.Memo.Status).Should().Be(("Open", "Credit", 78m, "Pending"));
        (await c.L.Disconnections.GetCandidatesAsync(default)).Should().BeEmpty("the hold stays while the memo waits");
        var close = () => service.CloseAsync(d.Id, new CloseDisputeRequest("Done", false), default);
        await close.Should().ThrowAsync<RuleException>().WithMessage("*waiting for approval*");

        AsApprover(c.L);
        await c.L.Adjustments.ApproveAsync(waiting.Memo.Id, default);
        c.L.Db.ChangeTracker.Clear();
        var settled = (await service.ListAsync(false, default)).Single();
        (settled.Status, settled.Memo!.MemoNumber, settled.ClosedBy, settled.CorrectedCharges).Should().Be(("Resolved", "CM-000001", "manager@example.com", d.CorrectedCharges - 78m));
        (await c.L.Cashiering.GetDueAsync(c.Ana.Id, default)).Balance.Should().Be(300m);
    }

    [Fact]
    public async Task ARejectedMemo_LeavesTheDisputeOpen_ToBeSettledAnotherWay()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var service = Disputes(c.L);
        var d = await service.RaiseAsync(new RaiseDisputeRequest(await BillAsync(c.L), "Too high"), default);
        var asked = await service.CorrectAsync(d.Id, TooMuch(100m), default);
        AsApprover(c.L);
        await c.L.Adjustments.RejectAsync(asked.Memo!.Id, new AdjustmentDecision("No proof"), default);

        var open = (await service.ListAsync(true, default)).Single();
        (open.Memo!.Status, open.Memo.DecisionReason).Should().Be(("Rejected", "No proof"));
        var second = await service.CorrectAsync(d.Id, new CorrectDisputeRequest(MemoKind.Debit, d.CorrectedCharges + 20m, "Under-read"), default);
        (second.Memo!.Kind, second.Memo.Amount).Should().Be(("Debit", 20m));
    }

    [Fact]
    public async Task ACorrection_MustAgreeWithItsDirection_AndNotOverlapAnotherWaitingMemo()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var service = Disputes(c.L);
        var d = await service.RaiseAsync(new RaiseDisputeRequest(await BillAsync(c.L), "Too high"), default);
        async Task Refused(CorrectDisputeRequest r, string message) =>
            await ((Func<Task>)(() => service.CorrectAsync(d.Id, r, default))).Should().ThrowAsync<RuleException>().WithMessage(message);

        await Refused(TooMuch(d.CorrectedCharges), "*already*");
        await Refused(TooMuch(d.CorrectedCharges + 1m), "*must be lower*");
        await Refused(new CorrectDisputeRequest(MemoKind.Debit, 1m, "x"), "*must be higher*");
        await Refused(TooMuch(-1m), "*below zero*");

        c.L.User.Permissions = ["waterworks:Dispute:Resolve"];
        await Refused(TooMuch(1m), "*can't ask for a credit or debit memo*");
        c.L.User.Permissions = null;

        await c.L.Adjustments.RequestAsync(new AdjustmentRequest(c.Ana.Id, d.BillId, MemoKind.Credit, AdjustmentCategory.Goodwill, 5m, "Goodwill"), default);
        await Refused(TooMuch(1m), "Another memo on this bill*");
    }

    [Fact]
    public async Task WhenTheLocationTurnsTheHoldOff_ADisputeDoesNotProtectTheConsumer()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var service = Disputes(c.L);
        await service.SaveRulesAsync(new DisputeRulesDto(true, false), default);
        await service.RaiseAsync(new RaiseDisputeRequest(await BillAsync(c.L), "Too high"), default);
        (await c.L.Disconnections.GetCandidatesAsync(default)).Should().HaveCount(1);
    }

    [Fact]
    public async Task ADisputeNeedsAPostedBill_AndAReason()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var none = () => Disputes(c.L).RaiseAsync(new RaiseDisputeRequest(Guid.NewGuid(), "x"), default);
        await none.Should().ThrowAsync<RuleException>().WithMessage("Choose the bill.");
        var bill = await BillAsync(c.L);
        var blank = () => Disputes(c.L).RaiseAsync(new RaiseDisputeRequest(bill, " "), default);
        await blank.Should().ThrowAsync<RuleException>();
    }

    [Fact]
    public async Task TheBillToDispute_IsFoundByNumberAccountOrName_AndMarkedWhileDisputed()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var service = Disputes(c.L);
        foreach (var term in new[] { "0001", c.Ana.AccountNo, c.Ana.Name[1..], $" {c.Ana.AccountNo} ", "", null })
            (await service.SearchBillsAsync(term, default)).Should().Contain(b => b.BillNumber == "B-00000001" && b.ConsumerName == c.Ana.Name && !b.Disputed, $"searched '{term}'");
        (await service.SearchBillsAsync("nobody", default)).Should().BeEmpty();

        var d = await service.RaiseAsync(new RaiseDisputeRequest(await BillAsync(c.L), "Too high"), default);
        (await service.SearchBillsAsync("B-00000001", default)).Single().Disputed.Should().BeTrue();
        await service.CloseAsync(d.Id, new CloseDisputeRequest("Confirmed", false), default);
        (await service.SearchBillsAsync("B-00000001", default)).Single().Disputed.Should().BeFalse();

        var bill = await c.L.Db.Bills.SingleAsync(b => b.BillNumber == "B-00000001");
        bill.BillState = BillStatus.Draft;
        await c.L.Db.SaveChangesAsync();
        (await service.SearchBillsAsync("", default)).Should().NotContain(b => b.Id == bill.Id, "a draft can still be made again");
    }

    [Fact]
    public async Task TheAging_SplitsWhatIsOwedByAge_WithBucketsFromASetting()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var aging = new AgingService(c.L.Uow, c.L.Time);
        var report = await aging.GetAsync(null, default);
        report.Buckets.Should().Equal("0–30 days", "31–60 days", "61–90 days", "Over 90 days");
        report.Total.Should().Be(378m);
        report.Rows.Single().AccountNo.Should().Be(c.Ana.AccountNo);

        await aging.SaveBucketsAsync(new AgingBucketsDto("5, 10"), default);
        var narrow = await aging.GetAsync(null, default);
        narrow.Buckets.Should().Equal("0–5 days", "6–10 days", "Over 10 days");
        narrow.Totals[^1].Should().Be(378m, "the bill is older than 10 days");

        var bad = () => aging.SaveBucketsAsync(new AgingBucketsDto("thirty"), default);
        await bad.Should().ThrowAsync<RuleException>();
    }
}
