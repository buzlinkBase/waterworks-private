using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Adjustments;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Core.Registry;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.Penalties;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Adjustments;

public class AdjustmentTests
{
    private static readonly Guid Approver = Guid.Parse("aaaaaaaa-2222-2222-2222-222222222222");

    /// <summary>Ana has a posted December bill of 378.00 (B-00000001), unpaid. No penalty rule.</summary>
    private static Task<PenaltyTests.Setup> SetUpAsync(Location? existing = null) => PenaltyTests.SetUpAsync(none: true, existing: existing);

    private static async Task<Guid> BillIdAsync(Location l) => (await l.Db.Bills.SingleAsync()).Id;

    private static AdjustmentRequest Credit(PenaltyTests.Setup s, decimal amount, Guid? billId = null, AdjustmentCategory category = AdjustmentCategory.BillingError, string? reason = "Meter was misread") =>
        new(s.Ana.Id, billId, MemoKind.Credit, category, amount, reason);

    /// <summary>Switch to someone else, as a second person approving.</summary>
    private static void AsApprover(Location l) { l.User.UserId = Approver; l.User.Name = "manager@example.com"; }

    [Fact]
    public async Task ARequest_WaitsForApproval_AndChangesNothingYet()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;

        var request = await s.L.Adjustments.RequestAsync(Credit(s, 78m, await BillIdAsync(s.L)), default);

        (request.Status, request.MemoNumber, request.Kind, request.IsMine, request.BillNumber).Should().Be(("Pending", null, "Credit", true, "B-00000001"));
        (await s.L.Cashiering.GetDueAsync(s.Ana.Id, default)).Balance.Should().Be(378m);
    }

    [Fact]
    public async Task ACreditMemo_WhenApprovedByAnotherPerson_GetsItsNumber_AndReducesWhatIsOwed()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var request = await s.L.Adjustments.RequestAsync(Credit(s, 78m, await BillIdAsync(s.L)), default);
        AsApprover(s.L);

        var approved = await s.L.Adjustments.ApproveAsync(request.Id, default);

        (approved.Status, approved.MemoNumber, approved.DecidedBy, approved.IsMine).Should().Be(("Approved", "CM-000001", "manager@example.com", false));
        var due = await s.L.Cashiering.GetDueAsync(s.Ana.Id, default);
        (due.Balance, due.OpenItems.Single().Open).Should().Be((300m, 300m));
        var ledger = (await s.L.Consumers.LedgerAsync(s.Ana.Id, new LedgerQuery(), default)).Items;
        ledger.Single(e => e.Kind == "Adjustment").Should().Match<LedgerLine>(e => e.Credit == 78m && e.Debit == 0m && e.Reference == "CM-000001");
        (await s.L.Db.Bills.SingleAsync()).CurrentCharges.Should().Be(378m, "the bill itself is never edited");
    }

    [Fact]
    public async Task ADebitMemo_AddsToWhatIsOwed_AndHasItsOwnNumberSeries()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var request = await s.L.Adjustments.RequestAsync(new AdjustmentRequest(s.Ana.Id, null, MemoKind.Debit, AdjustmentCategory.Other, 50m, "Reconnection fee missed"), default);
        AsApprover(s.L);

        var approved = await s.L.Adjustments.ApproveAsync(request.Id, default);

        (approved.MemoNumber, (await s.L.Cashiering.GetDueAsync(s.Ana.Id, default)).Balance).Should().Be(("DM-000001", 428m));
    }

    [Fact]
    public async Task NoOneApprovesOrRejectsTheirOwnRequest()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var request = await s.L.Adjustments.RequestAsync(Credit(s, 10m), default);

        var approve = () => s.L.Adjustments.ApproveAsync(request.Id, default);
        await approve.Should().ThrowAsync<RuleException>().WithMessage("*own request*");
        var reject = () => s.L.Adjustments.RejectAsync(request.Id, new AdjustmentDecision("no"), default);
        await reject.Should().ThrowAsync<RuleException>().WithMessage("*own request*");
        (await s.L.Db.LedgerEntries.CountAsync(e => e.Kind == LedgerEntryKind.Adjustment)).Should().Be(0);
    }

    [Fact]
    public async Task ARejectedRequest_NeedsAReason_UsesNoNumber_AndChangesNothing()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var request = await s.L.Adjustments.RequestAsync(Credit(s, 10m), default);
        AsApprover(s.L);

        var silent = () => s.L.Adjustments.RejectAsync(request.Id, new AdjustmentDecision(" "), default);
        await silent.Should().ThrowAsync<RuleException>().WithMessage("The reason is required.");
        var rejected = await s.L.Adjustments.RejectAsync(request.Id, new AdjustmentDecision("The reading was right"), default);

        (rejected.Status, rejected.DecisionReason, rejected.MemoNumber).Should().Be(("Rejected", "The reading was right", null));
        var again = () => s.L.Adjustments.ApproveAsync(request.Id, default);
        await again.Should().ThrowAsync<RuleException>().WithMessage("Only a pending request*");

        s.L.User.UserId = Guid.Parse("99999999-1111-1111-1111-111111111111"); // back to the requester
        var next = await s.L.Adjustments.RequestAsync(Credit(s, 10m), default);
        AsApprover(s.L);
        (await s.L.Adjustments.ApproveAsync(next.Id, default)).MemoNumber.Should().Be("CM-000001", "the rejected one took no number");
    }

    [Fact]
    public async Task OnlyTheRequester_CanCancel_AndOnlyWhilePending()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var request = await s.L.Adjustments.RequestAsync(Credit(s, 10m), default);

        (await s.L.Adjustments.CancelAsync(request.Id, default)).Status.Should().Be("Cancelled");
        var twice = () => s.L.Adjustments.CancelAsync(request.Id, default);
        await twice.Should().ThrowAsync<RuleException>();

        var another = await s.L.Adjustments.RequestAsync(Credit(s, 10m), default);
        AsApprover(s.L);
        var stranger = () => s.L.Adjustments.CancelAsync(another.Id, default);
        await stranger.Should().ThrowAsync<RuleException>().WithMessage("Only the person who asked*");
    }

    [Theory]
    [InlineData(0, "Enter the amount")]
    [InlineData(-5, "Enter the amount")]
    [InlineData(10.005, "two decimals")]
    public async Task ANonsenseAmount_IsRefused(double amount, string message)
    {
        var s = await SetUpAsync();
        await using var _ = s.L;

        var act = () => s.L.Adjustments.RequestAsync(Credit(s, (decimal)amount), default);

        await act.Should().ThrowAsync<RuleException>().WithMessage($"*{message}*");
        var noReason = () => s.L.Adjustments.RequestAsync(Credit(s, 10m, reason: " "), default);
        await noReason.Should().ThrowAsync<RuleException>().WithMessage("The reason is required.");
    }

    [Fact]
    public async Task CreditsAgainstABill_CannotAddUpToMoreThanItsCharges_PendingOnesIncluded()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var bill = await BillIdAsync(s.L);
        (await s.L.Adjustments.GetBillsAsync(s.Ana.Id, default)).Single().Creditable.Should().Be(378m);

        var first = await s.L.Adjustments.RequestAsync(Credit(s, 300m, bill), default);
        (await s.L.Adjustments.GetBillsAsync(s.Ana.Id, default)).Single().Creditable.Should().Be(78m);
        var more = () => s.L.Adjustments.RequestAsync(Credit(s, 100m, bill), default);
        await more.Should().ThrowAsync<RuleException>().WithMessage("*only 78.00 left to credit*");

        // The pending one is cancelled: the room comes back.
        await s.L.Adjustments.CancelAsync(first.Id, default);
        await s.L.Adjustments.RequestAsync(Credit(s, 100m, bill), default);
    }

    [Fact]
    public async Task AMemoCanOnlyLinkToThisConsumersPostedBill()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var other = await s.L.AddConsumerAsync("Ben Cruz", s.Route);

        var billId = await BillIdAsync(s.L);
        var wrong = () => s.L.Adjustments.RequestAsync(new AdjustmentRequest(other.Id, billId, MemoKind.Credit, AdjustmentCategory.Other, 10m, "x"), default);
        await wrong.Should().ThrowAsync<RuleException>().WithMessage("*not this consumer's*");
        var nobody = () => s.L.Adjustments.RequestAsync(new AdjustmentRequest(Guid.NewGuid(), null, MemoKind.Credit, AdjustmentCategory.Other, 10m, "x"), default);
        await nobody.Should().ThrowAsync<RuleException>().WithMessage("Choose the consumer.");
    }

    [Fact]
    public async Task APenaltyWaiver_IsACreditMemo_ThatClearsThePenaltyFromWhatIsOwed()
    {
        var s = await PenaltyTests.SetUpAsync();
        await using var _ = s.L;
        var run = await PenaltyTests.BillMonthAsync(s, 2027, 1, 130m);
        await s.L.BillRuns.PostAsync(run.Id, default);
        var januaryBill = await s.L.Db.Bills.SingleAsync(b => b.BillNumber == "B-00000002");
        var request = await s.L.Adjustments.RequestAsync(new AdjustmentRequest(s.Ana.Id, januaryBill.Id, MemoKind.Credit, AdjustmentCategory.PenaltyWaiver, 37.80m, "Paid on time at the bank, slip on file"), default);
        AsApprover(s.L);

        await s.L.Adjustments.ApproveAsync(request.Id, default);

        (await s.L.Cashiering.GetDueAsync(s.Ana.Id, default)).Balance.Should().Be(565.80m - 37.80m);
    }

    [Fact]
    public async Task TheList_FiltersByStatusAndSearch_AndAnotherLocationSeesNothing()
    {
        var database = new TestDatabase();
        await using var a = await Location.CreateAsync(database, Guid.Parse("aaaaaaaa-0000-0000-0000-00000000000a"));
        await using var b = await Location.CreateAsync(database, Guid.Parse("bbbbbbbb-0000-0000-0000-00000000000b"));
        var s = await SetUpAsync(a);
        var one = await a.Adjustments.RequestAsync(Credit(s, 10m), default);
        await a.Adjustments.RequestAsync(Credit(s, 20m), default);
        AsApprover(a);
        await a.Adjustments.ApproveAsync(one.Id, default);

        (await a.Adjustments.SearchAsync(new AdjustmentQuery(Status: AdjustmentStatus.Pending), default)).Total.Should().Be(1);
        (await a.Adjustments.SearchAsync(new AdjustmentQuery(Search: "CM-000001"), default)).Items.Single().Amount.Should().Be(10m);
        (await a.Adjustments.SearchAsync(new AdjustmentQuery(Search: "Reyes", Kind: MemoKind.Debit), default)).Total.Should().Be(0);
        (await b.Adjustments.SearchAsync(new AdjustmentQuery(), default)).Total.Should().Be(0);
        var read = () => b.Adjustments.GetAsync(one.Id, default);
        await read.Should().ThrowAsync<NotFoundException>();
    }
}
