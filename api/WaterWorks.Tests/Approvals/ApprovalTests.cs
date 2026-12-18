using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Adjustments;
using WaterWorks.Core.Approvals;
using WaterWorks.Core.Common;
using WaterWorks.Core.Discounts;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.Penalties;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Approvals;

public class ApprovalTests
{
    private static readonly Guid Requester = Guid.Parse("99999999-1111-1111-1111-111111111111");
    private static readonly Guid First = Guid.Parse("aaaaaaaa-2222-2222-2222-222222222222");
    private static readonly Guid Second = Guid.Parse("bbbbbbbb-3333-3333-3333-333333333333");

    private static Task<PenaltyTests.Setup> SetUpAsync() => PenaltyTests.SetUpAsync(none: true);

    private static void Become(Location l, Guid id, string name) { l.User.UserId = id; l.User.Name = name; }

    private static Task<AdjustmentDto> AskAsync(PenaltyTests.Setup s, decimal amount) =>
        s.L.Adjustments.RequestAsync(new AdjustmentRequest(s.Ana.Id, null, MemoKind.Credit, AdjustmentCategory.Goodwill, amount, "Goodwill"), default);

    // ── The rules ──────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheRules_DefaultToOneApprovalAndTwoDays_AreSavedInPlace_AndValidated()
    {
        await using var l = await Location.CreateAsync();
        (await l.Approvals.GetRulesAsync(default)).Should().Be(new ApprovalRulesDto(0m, 48));

        await l.Approvals.SaveRulesAsync(new ApprovalRulesDto(5000m, 24), default);
        await l.Approvals.SaveRulesAsync(new ApprovalRulesDto(2500.50m, 12), default);

        (await l.Approvals.GetRulesAsync(default)).Should().Be(new ApprovalRulesDto(2500.50m, 12));
        (await l.Db.LocationSettings.CountAsync(x => x.Key == "approvals.second-approval-amount")).Should().Be(1);
        foreach (var bad in new[] { new ApprovalRulesDto(-1m, 24), new ApprovalRulesDto(10.005m, 24), new ApprovalRulesDto(0m, 0), new ApprovalRulesDto(0m, 99999) })
        {
            var act = () => l.Approvals.SaveRulesAsync(bad, default);
            await act.Should().ThrowAsync<RuleException>();
        }
    }

    // ── Two approvals for a large memo ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task AMemoBelowTheAmount_NeedsOneApproval_AtOrAboveItNeedsTwoDifferentPeople()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        await s.L.Approvals.SaveRulesAsync(new ApprovalRulesDto(100m, 48), default);

        var small = await AskAsync(s, 99.99m);
        var large = await AskAsync(s, 100m);
        (small.RequiresSecondApproval, large.RequiresSecondApproval).Should().Be((false, true));

        Become(s.L, First, "first@example.com");
        (await s.L.Adjustments.ApproveAsync(small.Id, default)).Status.Should().Be("Approved");

        var partly = await s.L.Adjustments.ApproveAsync(large.Id, default);
        (partly.Status, partly.MemoNumber, partly.FirstApprovedBy).Should().Be(("PartlyApproved", null, "first@example.com"));
        (await s.L.Db.LedgerEntries.CountAsync(e => e.Kind == LedgerEntryKind.Adjustment)).Should().Be(1, "only the small one is in the ledger so far");

        var sameAgain = () => s.L.Adjustments.ApproveAsync(large.Id, default);
        await sameAgain.Should().ThrowAsync<RuleException>().WithMessage("A different person must give the second approval.");

        Become(s.L, Second, "second@example.com");
        var done = await s.L.Adjustments.ApproveAsync(large.Id, default);
        (done.Status, done.MemoNumber, done.DecidedBy, done.FirstApprovedBy).Should().Be(("Approved", "CM-000002", "second@example.com", "first@example.com"));
        (await s.L.Cashiering.GetDueAsync(s.Ana.Id, default)).Balance.Should().Be(378m - 99.99m - 100m);
    }

    [Fact]
    public async Task TheSecondApproval_NeedsThePermissionToApproveLargeAmounts()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        await s.L.Approvals.SaveRulesAsync(new ApprovalRulesDto(100m, 48), default);
        var large = await AskAsync(s, 200m);
        Become(s.L, First, "first@example.com");
        await s.L.Adjustments.ApproveAsync(large.Id, default, canApproveLarge: false); // the first needs only the ordinary right

        Become(s.L, Second, "second@example.com");
        var act = () => s.L.Adjustments.ApproveAsync(large.Id, default, canApproveLarge: false);

        await act.Should().ThrowAsync<RuleException>().WithMessage("*permission to approve large amounts*");
        (await s.L.Adjustments.ApproveAsync(large.Id, default, canApproveLarge: true)).Status.Should().Be("Approved");
    }

    [Fact]
    public async Task APartlyApprovedMemo_CanStillBeRejectedOrCancelled_AndItsCreditStaysCounted()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        await s.L.Approvals.SaveRulesAsync(new ApprovalRulesDto(100m, 48), default);
        var bill = (await s.L.Db.Bills.SingleAsync()).Id;
        var large = await s.L.Adjustments.RequestAsync(new AdjustmentRequest(s.Ana.Id, bill, MemoKind.Credit, AdjustmentCategory.BillingError, 300m, "Misread"), default);
        Become(s.L, First, "first@example.com");
        await s.L.Adjustments.ApproveAsync(large.Id, default);

        (await s.L.Adjustments.GetBillsAsync(s.Ana.Id, default)).Single().Creditable.Should().Be(78m);
        (await s.L.Adjustments.RejectAsync(large.Id, new AdjustmentDecision("Not enough proof"), default)).Status.Should().Be("Rejected");
        (await s.L.Adjustments.GetBillsAsync(s.Ana.Id, default)).Single().Creditable.Should().Be(378m);

        Become(s.L, Requester, "cashier@example.com");
        var again = await s.L.Adjustments.RequestAsync(new AdjustmentRequest(s.Ana.Id, bill, MemoKind.Credit, AdjustmentCategory.BillingError, 300m, "More proof"), default);
        Become(s.L, First, "first@example.com");
        await s.L.Adjustments.ApproveAsync(again.Id, default);
        Become(s.L, Requester, "cashier@example.com");
        (await s.L.Adjustments.CancelAsync(again.Id, default)).Status.Should().Be("Cancelled");
    }

    // ── The inbox ──────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheInbox_ShowsWhatIsWaitingForTheCaller_NotTheirOwnRequests_OldestOverdueFirst()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var type = await s.L.Discounts.SaveTypeAsync(null, new DiscountTypeRequest("SR", "Senior", DiscountMethod.Percent, 5m, 30m, null, 12, true), default);
        await s.L.Discounts.EnrollAsync(new EnrollRequest(s.Ana.Id, type.Id, null, null), default);
        var memo = await AskAsync(s, 50m);

        var mine = await s.L.Approvals.GetInboxAsync(new ApprovalCaller(true, true, true), default);
        mine.Items.Select(i => i.Type).Should().Equal("Discount"); // the memo is the caller's own request

        Become(s.L, First, "first@example.com");
        var inbox = await s.L.Approvals.GetInboxAsync(new ApprovalCaller(true, true, true), default);
        (inbox.Count, inbox.Overdue).Should().Be((2, 0));
        inbox.Items.Select(i => i.Type).Should().BeEquivalentTo(["Adjustment", "Discount"]);
        inbox.Items.Single(i => i.Type == "Adjustment").Should().Match<ApprovalItem>(i => i.Id == memo.Id && i.Amount == 50m && i.Step == "Approval" && i.Path == "/adjustments");
    }

    [Fact]
    public async Task TheInbox_ListsOnlyWhatTheCallerMayDecide()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        await s.L.Approvals.SaveRulesAsync(new ApprovalRulesDto(100m, 48), default);
        var type = await s.L.Discounts.SaveTypeAsync(null, new DiscountTypeRequest("SR", "Senior", DiscountMethod.Percent, 5m, 30m, null, 12, true), default);
        await s.L.Discounts.EnrollAsync(new EnrollRequest(s.Ana.Id, type.Id, null, null), default);
        var large = await AskAsync(s, 150m);

        Become(s.L, First, "first@example.com");
        (await s.L.Approvals.GetInboxAsync(new ApprovalCaller(false, false, true), default)).Items.Should().ContainSingle().Which.Type.Should().Be("Discount");
        (await s.L.Approvals.GetInboxAsync(new ApprovalCaller(true, false, false), default)).Items.Should().ContainSingle().Which.Step.Should().Be("First approval");
        (await s.L.Approvals.GetInboxAsync(new ApprovalCaller(false, false, false), default)).Count.Should().Be(0);

        await s.L.Adjustments.ApproveAsync(large.Id, default);
        // The first approver has nothing left to do on it; someone else holding the large permission does.
        (await s.L.Approvals.GetInboxAsync(new ApprovalCaller(true, true, false), default)).Count.Should().Be(0);
        Become(s.L, Second, "second@example.com");
        (await s.L.Approvals.GetInboxAsync(new ApprovalCaller(true, false, false), default)).Count.Should().Be(0, "without the large permission it is not theirs to decide");
        (await s.L.Approvals.GetInboxAsync(new ApprovalCaller(true, true, false), default)).Items.Single().Step.Should().Be("Second approval");
    }

    [Fact]
    public async Task ARequestThatWaitedLongerThanTheReminderTime_IsOverdue_AndComesFirst()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        await s.L.Approvals.SaveRulesAsync(new ApprovalRulesDto(0m, 24), default);
        var old = await AskAsync(s, 10m);
        var fresh = await AskAsync(s, 20m);
        (await s.L.Db.Adjustments.SingleAsync(a => a.Id == old.Id)).CreatedAt = new DateTime(2026, 12, 16, 8, 0, 0, DateTimeKind.Utc); // two days before the test clock
        await s.L.Db.SaveChangesAsync();

        Become(s.L, First, "first@example.com");
        var inbox = await s.L.Approvals.GetInboxAsync(new ApprovalCaller(true, false, false), default);

        (inbox.Count, inbox.Overdue).Should().Be((2, 1));
        inbox.Items[0].Should().Match<ApprovalItem>(i => i.Id == old.Id && i.Overdue && i.WaitingHours == 48);
        inbox.Items[1].Id.Should().Be(fresh.Id);
        inbox.Items[1].Overdue.Should().BeFalse();
    }
}
