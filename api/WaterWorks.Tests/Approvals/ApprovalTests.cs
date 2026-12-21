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

    private const string Approve = "waterworks:Adjustment:Approve";

    private static Task<PenaltyTests.Setup> SetUpAsync() => PenaltyTests.SetUpAsync(none: true);

    private static void Become(Location l, Guid id, string name, params string[] roles) { l.User.UserId = id; l.User.Name = name; l.User.Roles = roles; }

    private static Member MemberOf(Guid id, string name, string[] roles, params string[] permissions) => new(id, name, $"{name}@example.com", roles, permissions);

    private static Task<AdjustmentDto> AskAsync(PenaltyTests.Setup s, decimal amount) =>
        s.L.Adjustments.RequestAsync(new AdjustmentRequest(s.Ana.Id, null, MemoKind.Credit, AdjustmentCategory.Goodwill, amount, "Goodwill"), default);

    private static ApproverDto ByPermission(string action = "Approve") => new(ApproverKind.Permission, null, null, action);
    private static ApproverDto ByPerson(Guid id) => new(ApproverKind.Person, null, id, null);
    private static ApproverDto ByRole(string role) => new(ApproverKind.Role, role, null, null);

    private static WorkflowStepDto Step(params ApproverDto[] approvers) => new(null, 1, false, null, null, null, null, approvers);

    private static Task<WorkflowDto> WorkflowAsync(Location l, decimal minAmount, params WorkflowStepDto[] steps) =>
        l.Workflows.SaveAsync(null, new WorkflowRequest(ApprovalType.Memo, $"Memos from {minAmount}", minAmount, true, steps), default);

    private static Task<WorkflowDto> TwoStepsFromAsync(Location l, decimal minAmount) =>
        WorkflowAsync(l, minAmount, Step(ByPermission()), Step(ByPermission("ApproveLarge")));

    private static Task OverrideAsync(Location l) => l.Approvals.SaveRulesAsync(new ApprovalRulesDto(true, 48), default);

    // ── Settings ───────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheRules_DefaultToNoOverrideAndTwoDays_AreSavedInPlace_AndValidated()
    {
        await using var l = await Location.CreateAsync();
        (await l.Approvals.GetRulesAsync(default)).Should().Be(new ApprovalRulesDto(false, 48));

        await l.Approvals.SaveRulesAsync(new ApprovalRulesDto(true, 24), default);
        await l.Approvals.SaveRulesAsync(new ApprovalRulesDto(false, 12), default);

        (await l.Approvals.GetRulesAsync(default)).Should().Be(new ApprovalRulesDto(false, 12));
        (await l.Db.LocationSettings.CountAsync(x => x.Key == "approvals.owner-admin-override")).Should().Be(1);
        foreach (var hours in new[] { 0, 99999 })
        {
            var act = () => l.Approvals.SaveRulesAsync(new ApprovalRulesDto(false, hours), default);
            await act.Should().ThrowAsync<RuleException>();
        }
    }

    // ── Own requests and the override ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task AnOwner_CannotApproveTheirOwnRequest_UntilTheLocationAllowsIt()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        s.L.User.Roles = ["Owner"];
        var memo = await AskAsync(s, 50m);
        (await s.L.Adjustments.GetAsync(memo.Id, default)).Approval!.CanDecide.Should().BeFalse();

        var refused = () => s.L.Adjustments.ApproveAsync(memo.Id, default);
        await refused.Should().ThrowAsync<RuleException>().WithMessage("You can't approve your own request*");

        await OverrideAsync(s.L);
        (await s.L.Adjustments.GetAsync(memo.Id, default)).Approval.Should().Match<ApprovalInfo>(i => i.CanDecide && i.IsOverride);
        (await s.L.Adjustments.ApproveAsync(memo.Id, default)).Status.Should().Be("Approved");
        (await s.L.Db.ApprovalActions.SingleAsync()).IsOverride.Should().BeTrue();
    }

    [Fact]
    public async Task TheOverride_IsOnlyForOwnersAndAdmins()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        await OverrideAsync(s.L);
        var memo = await AskAsync(s, 50m);

        var act = () => s.L.Adjustments.ApproveAsync(memo.Id, default);
        await act.Should().ThrowAsync<RuleException>().WithMessage("You can't approve your own request*");
    }

    [Fact]
    public async Task WithTheOverride_ALoneOwnerApprovesEachStep()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        await TwoStepsFromAsync(s.L, 100m);
        await OverrideAsync(s.L);
        s.L.User.Roles = ["Owner"];
        var memo = await AskAsync(s, 150m);

        (await s.L.Adjustments.ApproveAsync(memo.Id, default)).Status.Should().Be("PartlyApproved");
        (await s.L.Adjustments.ApproveAsync(memo.Id, default)).Status.Should().Be("Approved");
    }

    // ── Workflows ──────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheWorkflow_WithTheHighestMatchingAmount_Applies_AndNeedsTwoDifferentPeople()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        await TwoStepsFromAsync(s.L, 100m);
        var small = await AskAsync(s, 99.99m);
        var large = await AskAsync(s, 100m);

        Become(s.L, First, "first@example.com");
        (await s.L.Adjustments.ApproveAsync(small.Id, default)).Status.Should().Be("Approved");

        var partly = await s.L.Adjustments.ApproveAsync(large.Id, default);
        (partly.Status, partly.MemoNumber, partly.FirstApprovedBy).Should().Be(("PartlyApproved", null, "first@example.com"));

        var sameAgain = () => s.L.Adjustments.ApproveAsync(large.Id, default);
        await sameAgain.Should().ThrowAsync<RuleException>().WithMessage("A different person must give the second approval.");

        Become(s.L, Second, "second@example.com");
        s.L.User.Permissions = [Approve];
        var lacking = () => s.L.Adjustments.ApproveAsync(large.Id, default);
        await lacking.Should().ThrowAsync<RuleException>().WithMessage("*permission to approve large amounts*");

        s.L.User.Permissions = null;
        var done = await s.L.Adjustments.ApproveAsync(large.Id, default);
        (done.Status, done.DecidedBy, done.FirstApprovedBy).Should().Be(("Approved", "second@example.com", "first@example.com"));
    }

    [Fact]
    public async Task AStep_CanNameAPersonOrARole_AndOthersAreRefused()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        await WorkflowAsync(s.L, 0m, Step(ByPerson(First), ByRole("Location Manager")));
        var memo = await AskAsync(s, 10m);
        var other = await AskAsync(s, 20m);

        Become(s.L, Second, "second@example.com");
        var act = () => s.L.Adjustments.ApproveAsync(memo.Id, default);
        await act.Should().ThrowAsync<RuleException>().WithMessage("You are not an approver for this step*");

        s.L.User.Roles = ["Location Manager"];
        (await s.L.Adjustments.ApproveAsync(memo.Id, default)).Status.Should().Be("Approved");

        Become(s.L, First, "first@example.com");
        (await s.L.Adjustments.ApproveAsync(other.Id, default)).Status.Should().Be("Approved");
    }

    [Fact]
    public async Task AStep_WaitsForItsNumberOfApprovals_AndCanRequireANote()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        await WorkflowAsync(s.L, 0m, new WorkflowStepDto("Board", 2, true, null, null, null, null, [ByPermission()]));
        var memo = await AskAsync(s, 10m);

        Become(s.L, First, "first@example.com");
        var silent = () => s.L.Adjustments.ApproveAsync(memo.Id, default);
        await silent.Should().ThrowAsync<RuleException>().WithMessage("A note is required*");
        (await s.L.Adjustments.ApproveAsync(memo.Id, default, "ok")).Status.Should().Be("Pending");
        var twice = () => s.L.Adjustments.ApproveAsync(memo.Id, default, "ok");
        await twice.Should().ThrowAsync<RuleException>().WithMessage("You already approved this step*");

        Become(s.L, Second, "second@example.com");
        (await s.L.Adjustments.ApproveAsync(memo.Id, default, "ok too")).Status.Should().Be("Approved");
    }

    [Fact]
    public async Task AWorkflowWithWaitingRequests_CanOnlyBeSwitchedOff()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var workflow = await TwoStepsFromAsync(s.L, 0m);
        await AskAsync(s, 10m);

        var delete = () => s.L.Workflows.DeleteAsync(workflow.Id, default);
        await delete.Should().ThrowAsync<RuleException>().WithMessage("*Switch it off instead*");
        (await s.L.Workflows.SetActiveAsync(workflow.Id, false, default)).IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task APartlyApprovedMemoFromBeforeWorkflows_WaitsForADifferentPerson()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        await TwoStepsFromAsync(s.L, 100m);
        var memo = await AskAsync(s, 150m);
        var row = await s.L.Db.Adjustments.SingleAsync(a => a.Id == memo.Id);
        (row.AdjustmentState, row.FirstApprovedByUserId, row.FirstApprovedBy) = (AdjustmentStatus.PartlyApproved, First, "first@example.com");
        s.L.Db.ApprovalInstances.RemoveRange(await s.L.Db.ApprovalInstances.ToListAsync());
        await s.L.Db.SaveChangesAsync();

        Become(s.L, First, "first@example.com");
        var same = () => s.L.Adjustments.ApproveAsync(memo.Id, default);
        await same.Should().ThrowAsync<RuleException>().WithMessage("A different person must give the second approval.");

        Become(s.L, Second, "second@example.com");
        (await s.L.Adjustments.ApproveAsync(memo.Id, default)).Status.Should().Be("Approved");
    }

    [Fact]
    public async Task Cancelling_EndsTheApproval()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var memo = await AskAsync(s, 10m);
        await s.L.Adjustments.CancelAsync(memo.Id, default);
        (await s.L.Db.ApprovalInstances.SingleAsync()).State.Should().Be(ApprovalState.Cancelled);
    }

    // ── Delegation and reassigning ─────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ADelegate_DecidesForTheApprover_ButNeverTheirOwnRequest()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        s.L.Directory.Members.AddRange([MemberOf(First, "first", [], Approve), MemberOf(Second, "second", [], Approve)]);
        await WorkflowAsync(s.L, 0m, Step(ByPerson(First)));
        var memo = await AskAsync(s, 10m);
        Become(s.L, Second, "second@example.com");
        var own = await AskAsync(s, 20m);

        var before = () => s.L.Adjustments.ApproveAsync(memo.Id, default);
        await before.Should().ThrowAsync<RuleException>();

        Become(s.L, First, "first@example.com");
        var today = new DateOnly(2026, 12, 18);
        await s.L.Delegations.CreateAsync(new DelegationRequest(null, Second, today, today.AddDays(3)), false, default);

        Become(s.L, Second, "second@example.com");
        (await s.L.Adjustments.ApproveAsync(memo.Id, default)).Status.Should().Be("Approved");
        (await s.L.Db.ApprovalActions.SingleAsync()).OnBehalfOfUserId.Should().Be(First);
        var mine = () => s.L.Adjustments.ApproveAsync(own.Id, default);
        await mine.Should().ThrowAsync<RuleException>().WithMessage("You can't approve your own request*");
    }

    [Fact]
    public async Task AnOwner_CanReassignAStep_ButToThemselvesOnlyWithTheOverride()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        s.L.Directory.Members.AddRange([MemberOf(First, "first", [], Approve), MemberOf(Second, "second", ["Owner"])]);
        await WorkflowAsync(s.L, 0m, Step(ByPerson(First)));
        var memo = await AskAsync(s, 10m);

        Become(s.L, Second, "second@example.com", "Owner");
        var toSelf = () => s.L.Approvals.ReassignAsync("Adjustment", memo.Id, new ReassignRequest(Second, null), default);
        await toSelf.Should().ThrowAsync<RuleException>().WithMessage("*can't reassign one to yourself*");

        await OverrideAsync(s.L);
        await s.L.Approvals.ReassignAsync("Adjustment", memo.Id, new ReassignRequest(Second, "On leave"), default);
        (await s.L.Adjustments.GetAsync(memo.Id, default)).Approval.Should().Match<ApprovalInfo>(i => i.CanDecide && !i.IsOverride);

        Become(s.L, First, "first@example.com");
        var old = () => s.L.Adjustments.ApproveAsync(memo.Id, default);
        await old.Should().ThrowAsync<RuleException>();
    }

    // ── Notices, reminders and escalation ──────────────────────────────────────────────────────────

    [Fact]
    public async Task ApproversHearWhenAStepReachesThem_AndTheRequesterWhenItIsDecided()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        s.L.Directory.Members.AddRange([MemberOf(Requester, "asker", [], Approve), MemberOf(First, "first", [], Approve)]);
        var memo = await AskAsync(s, 10m);
        s.L.Outbox.Notices.Should().ContainSingle().Which.RecipientUserId.Should().Be(First);

        s.L.Outbox.Notices.Clear();
        Become(s.L, First, "first@example.com");
        await s.L.Adjustments.ApproveAsync(memo.Id, default);
        s.L.Outbox.Notices.Should().ContainSingle().Which.Should().Match<ApprovalNotice>(n => n.RecipientUserId == Requester && n.Status == "Approved");
    }

    [Fact]
    public async Task AWaitingStep_IsRemindedThenEscalated()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        s.L.Directory.Members.AddRange([MemberOf(First, "first", [], Approve), MemberOf(Second, "second", [], Approve)]);
        await WorkflowAsync(s.L, 0m, new WorkflowStepDto(null, 1, false, 4, 4, 24, Second, [ByPerson(First)]));
        await AskAsync(s, 10m);
        s.L.Outbox.Notices.Clear();

        var instance = await s.L.Db.ApprovalInstances.SingleAsync();
        instance.StepEnteredAt = new DateTime(2026, 12, 18, 3, 0, 0, DateTimeKind.Utc); // five hours before the test clock
        await s.L.Db.SaveChangesAsync();
        await s.L.Engine.SweepAsync(default);
        await s.L.Engine.SweepAsync(default);
        s.L.Outbox.Notices.Should().ContainSingle().Which.RecipientUserId.Should().Be(First);

        s.L.Outbox.Notices.Clear();
        instance.StepEnteredAt = new DateTime(2026, 12, 17, 3, 0, 0, DateTimeKind.Utc);
        await s.L.Db.SaveChangesAsync();
        await s.L.Engine.SweepAsync(default);
        s.L.Outbox.Notices.Should().ContainSingle().Which.RecipientUserId.Should().Be(Second);

        Become(s.L, Second, "second@example.com");
        (await s.L.Approvals.GetInboxAsync(false, default)).Count.Should().Be(1);
    }

    // ── The inbox ──────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheInbox_ShowsWhatTheCallerMayDecide_AndOwnersCanSeeTheRest()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var type = await s.L.Discounts.SaveTypeAsync(null, new DiscountTypeRequest("SR", "Senior", DiscountMethod.Percent, 5m, 30m, null, 12, true), default);
        await s.L.EnrollByClerkAsync(new EnrollRequest(s.Ana.Id, type.Id, null, null), default);
        var memo = await AskAsync(s, 50m);

        var mine = await s.L.Approvals.GetInboxAsync(false, default);
        mine.Items.Select(i => i.Type).Should().Equal("Discount"); // the memo is the caller's own request

        s.L.User.Roles = ["Owner"];
        var all = await s.L.Approvals.GetInboxAsync(true, default);
        (all.Count, all.Items.Count).Should().Be((1, 2));
        all.Items.Single(i => i.Id == memo.Id).CanDecide.Should().BeFalse();

        Become(s.L, First, "first@example.com");
        var inbox = await s.L.Approvals.GetInboxAsync(false, default);
        inbox.Count.Should().Be(2);
        inbox.Items.Single(i => i.Type == "Adjustment").Should().Match<ApprovalItem>(i => i.Id == memo.Id && i.Amount == 50m && i.Step == "Approval" && i.Path == "/adjustments");
    }

    [Fact]
    public async Task ARequestThatWaitedLongerThanTheReminderTime_IsOverdue_AndComesFirst()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        await s.L.Approvals.SaveRulesAsync(new ApprovalRulesDto(false, 24), default);
        var old = await AskAsync(s, 10m);
        var fresh = await AskAsync(s, 20m);
        var instance = await s.L.Db.ApprovalInstances.SingleAsync(i => i.RequestId == old.Id);
        instance.StepEnteredAt = new DateTime(2026, 12, 16, 8, 0, 0, DateTimeKind.Utc); // two days before the test clock
        await s.L.Db.SaveChangesAsync();

        Become(s.L, First, "first@example.com");
        var inbox = await s.L.Approvals.GetInboxAsync(false, default);

        (inbox.Count, inbox.Overdue).Should().Be((2, 1));
        inbox.Items[0].Should().Match<ApprovalItem>(i => i.Id == old.Id && i.Overdue && i.WaitingHours == 48);
        inbox.Items[1].Id.Should().Be(fresh.Id);
    }
}
