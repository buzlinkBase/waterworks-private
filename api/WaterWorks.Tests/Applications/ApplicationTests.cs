using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Adjustments;
using WaterWorks.Core.Applications;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Cashiering;
using WaterWorks.Core.Common;
using WaterWorks.Core.Registry;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Applications;

public class ApplicationTests
{
    private static readonly Guid Taker = Guid.Parse("99999999-1111-1111-1111-111111111111");
    private static readonly Guid Manager = Guid.Parse("aaaaaaaa-2222-2222-2222-222222222222");

    private sealed record Ctx(Location L, RouteDto Route, Guid ClassificationId);

    private static async Task<Ctx> SetUpAsync(Location? existing = null, bool withFees = true)
    {
        var l = existing ?? await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var residential = (await l.ResidentialAsync()).Id;
        if (withFees)
        {
            await l.AddFeeAsync("CONN", "Connection fee", 1500m, false, null);
            await l.AddFeeAsync("DEP", "Meter deposit", 500m, true, residential);
        }
        return new Ctx(l, route, residential);
    }

    private static void Become(Location l, Guid id, string name) { l.User.UserId = id; l.User.Name = name; }

    private static ApplyRequest Apply(Ctx c, string name = "Maria Santos") =>
        new(name, "Purok 3", "0917 000 0000", null, c.ClassificationId, c.Route.Id, "1/2", null);

    /// <summary>Takes an application, inspects it (passed) and approves it as a manager.</summary>
    private static async Task<ApplicationDto> ApprovedAsync(Ctx c)
    {
        var app = await c.L.Applications.ApplyAsync(Apply(c), default);
        await c.L.Applications.InspectAsync(app.Id, new InspectRequest(true, "Pipe 20 m from the main", null, 8.5m, 124.6m), default);
        Become(c.L, Manager, "manager@example.com");
        return await c.L.Applications.ApproveAsync(app.Id, default);
    }

    private static async Task PayAsync(Ctx c, Guid consumerId, decimal amount)
    {
        Become(c.L, Taker, "cashier@example.com");
        var cash = (await c.L.Cashiering.GetChannelsAsync(default)).Single(x => x.Code == "CASH");
        if (await c.L.Cashiering.GetMySessionAsync(default) is null) await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        await c.L.Cashiering.ReceiveAsync(new ReceivePaymentRequest(consumerId, cash.Id, amount, null, null, null, Guid.NewGuid().ToString()), default);
    }

    [Theory]
    [InlineData(true), InlineData(false)]
    public async Task TheVatChoiceOfAnApplication_ReachesTheAccount(bool exempt)
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var app = await c.L.Applications.ApplyAsync(Apply(c) with { VatExempt = exempt }, default);
        app.VatExempt.Should().Be(exempt);
        await c.L.Applications.InspectAsync(app.Id, new InspectRequest(true, "Fine", null, null, null), default);
        Become(c.L, Manager, "manager@example.com");
        var approved = await c.L.Applications.ApproveAsync(app.Id, default);
        (await c.L.Db.Consumers.SingleAsync(x => x.Id == approved.ConsumerId)).VatExempt.Should().Be(exempt);
    }

    [Fact]
    public async Task TheEmailOfAnApplication_IsChecked_AndReachesTheAccount()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var bad = () => c.L.Applications.ApplyAsync(Apply(c) with { Email = "maria at example" }, default);
        await bad.Should().ThrowAsync<RuleException>().WithMessage("*not valid*");

        foreach (var old in new[] { false, true })
        {
            Become(c.L, Taker, "taker@example.com");
            var app = await c.L.Applications.ApplyAsync(Apply(c) with { Email = " maria@example.com " }, default);
            if (old) // taken before emails were checked
            {
                (await c.L.Db.ServiceApplications.SingleAsync(a => a.Id == app.Id)).Email = "none";
                await c.L.Db.SaveChangesAsync();
            }
            await c.L.Applications.InspectAsync(app.Id, new InspectRequest(true, "Fine", null, null, null), default);
            Become(c.L, Manager, "manager@example.com");
            var approved = await c.L.Applications.ApproveAsync(app.Id, default);
            (await c.L.Db.Consumers.SingleAsync(x => x.Id == approved.ConsumerId)).Email.Should().Be(old ? null : "maria@example.com");
        }
    }

    // ── Fee schedule ───────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheFeeSchedule_PricesAFeeTypeOfTheList_WithValidAmounts()
    {
        await using var l = await Location.CreateAsync();
        var types = await l.Master.GetFeeTypesAsync(default);
        var (conn, deposit) = (types.Single(x => x.Code == "CONN"), types.Single(x => x.Code == "DEPOSIT"));

        var fee = await l.Applications.SaveFeeAsync(null, new FeeRequest(conn.Id, 1500m, null, true), default);
        (fee.Code, fee.Name, fee.Amount, fee.IsDeposit).Should().Be(("CONN", "Connection fee", 1500m, false));
        (await l.Applications.SaveFeeAsync(null, new FeeRequest(deposit.Id, 500m, null, true), default)).IsDeposit.Should().BeTrue();

        foreach (var amount in new[] { 0m, -5m, 10.005m })
        {
            var bad = () => l.Applications.SaveFeeAsync(null, new FeeRequest(types.Single(x => x.Code == "METER").Id, amount, null, true), default);
            await bad.Should().ThrowAsync<RuleException>();
        }
        var unknown = () => l.Applications.SaveFeeAsync(null, new FeeRequest(Guid.NewGuid(), 5m, null, true), default);
        await unknown.Should().ThrowAsync<RuleException>().WithMessage("Choose the fee from the list.");
        (await l.Applications.SaveFeeAsync(fee.Id, new FeeRequest(conn.Id, 1800m, null, false), default)).IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task AFee_MayHaveAnAmountPerClassification_ButNobodyPaysItTwice()
    {
        await using var l = await Location.CreateAsync();
        var classes = await l.Master.GetClassificationsAsync(default);
        var (res, com) = (classes.Single(c => c.Code == "RES").Id, classes.Single(c => c.Code == "COM").Id);
        await l.AddFeeAsync("CONN", "Connection fee", 1500m, false, res);
        await l.AddFeeAsync("CONN", "Connection fee", 3000m, false, com);

        var same = () => l.AddFeeAsync("CONN", "Connection fee", 1m, false, res);
        await same.Should().ThrowAsync<RuleException>().WithMessage("Connection fee is already charged to Residential applicants*");
        var everyone = () => l.AddFeeAsync("CONN", "Connection fee", 1m);
        await everyone.Should().ThrowAsync<RuleException>().WithMessage("*pay it twice*");
    }

    [Fact]
    public async Task AFeeType_IsNamedOnce_AndStaysActiveWhileItIsCharged()
    {
        await using var l = await Location.CreateAsync();
        var fee = await l.AddFeeAsync("CONN", "Connection fee", 1500m);

        var code = () => l.Master.SaveFeeTypeAsync(null, new FeeTypeRequest("conn", "Other"), default);
        await code.Should().ThrowAsync<RuleException>().WithMessage("*code CONN already exists*");
        var name = () => l.Master.SaveFeeTypeAsync(null, new FeeTypeRequest("X", "Connection fee"), default);
        await name.Should().ThrowAsync<RuleException>().WithMessage("*already a fee type named*");
        var off = () => l.Master.SaveFeeTypeAsync(fee.FeeTypeId, new FeeTypeRequest("CONN", "Connection fee", IsActive: false), default);
        await off.Should().ThrowAsync<RuleException>().WithMessage("*still charges this*");

        await l.Applications.SaveFeeAsync(fee.Id, new FeeRequest(fee.FeeTypeId, 1500m, null, false), default);
        (await off()).IsActive.Should().BeFalse();
        var on = () => l.Applications.SaveFeeAsync(fee.Id, new FeeRequest(fee.FeeTypeId, 1500m, null, true), default);
        await on.Should().ThrowAsync<RuleException>().WithMessage("*not in use any more*");
    }

    [Fact]
    public async Task AnApplication_GetsItsNumber_AndTheFeesThatApplyToItsClassification()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var commercial = (await c.L.Db.Classifications.FirstAsync(x => x.Code == "COM")).Id;
        await c.L.AddFeeAsync("COMM", "Commercial survey", 800m, false, commercial);

        var app = await c.L.Applications.ApplyAsync(Apply(c), default);

        (app.ApplicationNumber, app.Status, app.IsMine, app.FeesTotal, app.DepositTotal).Should().Be(("SA-000001", "Applied", true, 2000m, 500m));
        app.Fees.Select(f => f.Description).Should().BeEquivalentTo(["Connection fee", "Meter deposit"]);
        var business = await c.L.Applications.ApplyAsync(Apply(c, "Pedro's Store") with { ClassificationId = commercial }, default);
        business.Fees.Select(f => f.Description).Should().BeEquivalentTo(["Connection fee", "Commercial survey"], "the deposit is for residential only");
    }

    [Fact]
    public async Task AnApplicationOfAnExistingConsumer_LinksTheNewAccount_AtApproval()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var home = await c.L.AddConsumerAsync("Maria Santos", c.Route);
        var app = await c.L.Applications.ApplyAsync(Apply(c) with { ExistingConsumerId = home.Id }, default);
        (app.ExistingConsumerId, app.ExistingAccountNo).Should().Be((home.Id, home.AccountNo));
        (await c.L.Consumers.GetAsync(home.Id, false, default)).Connections.Should().BeEmpty("nothing is linked before approval");

        await c.L.Applications.InspectAsync(app.Id, new InspectRequest(true, "Fine", null, null, null), default);
        Become(c.L, Manager, "manager@example.com");
        var approved = await c.L.Applications.ApproveAsync(app.Id, default);

        approved.ConsumerId.Should().NotBe(home.Id);
        (await c.L.Consumers.GetAsync(home.Id, false, default)).Connections.Should().ContainSingle(x => x.Id == approved.ConsumerId && x.State == "Applicant");

        var unknown = () => c.L.Applications.ApplyAsync(Apply(c) with { ExistingConsumerId = Guid.NewGuid() }, default);
        await unknown.Should().ThrowAsync<RuleException>().WithMessage("Choose the existing consumer*");
    }

    [Theory]
    [InlineData(false, 15)]
    [InlineData(true, 30)] // the neighbor closed before the approval: last on the route
    public async Task AnApplicationAfterANeighbor_IsPlacedThere_AtApproval(bool neighborCloses, int sequence)
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var ana = await c.L.AddConsumerAsync("Ana", c.Route);
        await c.L.AddConsumerAsync("Ben", c.Route);
        var app = await c.L.Applications.ApplyAsync(Apply(c) with { AfterConsumerId = ana.Id }, default);
        (app.AfterConsumerId, app.AfterConsumerName).Should().Be((ana.Id, "Ana"));
        if (neighborCloses)
        {
            (await c.L.Db.Consumers.SingleAsync(x => x.Id == ana.Id)).ConsumerState = ConsumerStatus.Closed;
            await c.L.Db.SaveChangesAsync();
        }

        await c.L.Applications.InspectAsync(app.Id, new InspectRequest(true, "Fine", null, null, null), default);
        Become(c.L, Manager, "manager@example.com");
        var approved = await c.L.Applications.ApproveAsync(app.Id, default);

        (await c.L.Consumers.GetAsync(approved.ConsumerId!.Value, false, default)).Sequence.Should().Be(sequence);
    }

    [Fact]
    public async Task TheInspection_SetsClearsOrKeepsTheNeighbor()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var (ana, ben) = (await c.L.AddConsumerAsync("Ana", c.Route), await c.L.AddConsumerAsync("Ben", c.Route));
        await c.L.AddConsumerAsync("Cora", c.Route);
        var elsewhere = await c.L.AddConsumerAsync("Eve", await c.L.AddRouteAsync(route: "Route B"));
        async Task<ApplicationDto> Inspected(RoutePlace? place)
        {
            var app = await c.L.Applications.ApplyAsync(Apply(c) with { AfterConsumerId = ana.Id }, default);
            await c.L.Applications.InspectAsync(app.Id, new InspectRequest(true, "Fine", null, null, null, place), default);
            return await c.L.Applications.GetAsync(app.Id, default);
        }

        (await Inspected(null)).AfterConsumerName.Should().Be("Ana");
        (await Inspected(new RoutePlace(null))).AfterConsumerId.Should().BeNull();
        var wrong = () => Inspected(new RoutePlace(elsewhere.Id));
        await wrong.Should().ThrowAsync<RuleException>().WithMessage("Choose the neighbor*");

        var moved = await Inspected(new RoutePlace(ben.Id));
        moved.AfterConsumerName.Should().Be("Ben");
        Become(c.L, Manager, "manager@example.com");
        var approved = await c.L.Applications.ApproveAsync(moved.Id, default);
        (await c.L.Consumers.GetAsync(approved.ConsumerId!.Value, false, default)).Sequence.Should().Be(25);
    }

    [Fact]
    public async Task AnApplicationAfterSomeoneOnAnotherRoute_IsRefused()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var elsewhere = await c.L.AddConsumerAsync("Eve", await c.L.AddRouteAsync(route: "Route B"));
        var apply = () => c.L.Applications.ApplyAsync(Apply(c) with { AfterConsumerId = elsewhere.Id }, default);
        await apply.Should().ThrowAsync<RuleException>().WithMessage("Choose the neighbor*");
    }

    [Fact]
    public async Task AnApplication_NeedsAName_AClassification_AndARoute()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;

        var noName = () => c.L.Applications.ApplyAsync(Apply(c, " "), default);
        await noName.Should().ThrowAsync<RuleException>().WithMessage("The applicant's name is required.");
        var noRoute = () => c.L.Applications.ApplyAsync(Apply(c) with { RouteId = Guid.NewGuid() }, default);
        await noRoute.Should().ThrowAsync<RuleException>().WithMessage("Choose the route.");
    }

    [Fact]
    public async Task APriceChange_DoesNotAlterAnApplicationAlreadyTaken()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var app = await c.L.Applications.ApplyAsync(Apply(c), default);
        var conn = (await c.L.Applications.GetFeesAsync(default)).Single(f => f.Code == "CONN");

        await c.L.Applications.SaveFeeAsync(conn.Id, new FeeRequest(conn.FeeTypeId, 3000m, null, true), default);

        (await c.L.Applications.GetAsync(app.Id, default)).FeesTotal.Should().Be(2000m);
    }

    // ── Inspection and decision ────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task APassedInspection_MovesOn_AFailedOneEndsTheApplication()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var good = await c.L.Applications.ApplyAsync(Apply(c), default);
        var bad = await c.L.Applications.ApplyAsync(Apply(c, "Juan Cruz"), default);

        var noNotes = () => c.L.Applications.InspectAsync(good.Id, new InspectRequest(true, " ", null, null, null), default);
        await noNotes.Should().ThrowAsync<RuleException>().WithMessage("The inspection note is required.");
        var passed = await c.L.Applications.InspectAsync(good.Id, new InspectRequest(true, "Ready", null, 8.5m, 124.6m), default);
        var failed = await c.L.Applications.InspectAsync(bad.Id, new InspectRequest(false, "No access to the main", null, null, null), default);

        (passed.Status, passed.InspectionPassed, passed.InspectedOn, passed.Latitude).Should().Be(("Inspected", true, new DateOnly(2026, 12, 18), 8.5m));
        (failed.Status, failed.DecisionReason).Should().Be(("Rejected", "Failed inspection: No access to the main"));
        var twice = () => c.L.Applications.InspectAsync(good.Id, new InspectRequest(true, "Again", null, null, null), default);
        await twice.Should().ThrowAsync<RuleException>().WithMessage("*waiting for inspection*");
    }

    [Fact]
    public async Task Approval_NeedsAPassedInspection_AndSomeoneOtherThanTheOneWhoTookIt()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var app = await c.L.Applications.ApplyAsync(Apply(c), default);

        var early = () => c.L.Applications.ApproveAsync(app.Id, default);
        await early.Should().ThrowAsync<RuleException>().WithMessage("*after it passed inspection*");
        await c.L.Applications.InspectAsync(app.Id, new InspectRequest(true, "Ok", null, null, null), default);
        var own = () => c.L.Applications.ApproveAsync(app.Id, default);
        await own.Should().ThrowAsync<RuleException>().WithMessage("*an application you took*");
    }

    [Fact]
    public async Task Rejecting_NeedsAReason_AndCancellingIsOnlyBeforeApproval()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var one = await c.L.Applications.ApplyAsync(Apply(c), default);
        var two = await c.L.Applications.ApplyAsync(Apply(c, "Juan Cruz"), default);

        var silent = () => c.L.Applications.RejectAsync(one.Id, new DecisionRequest(" "), default);
        await silent.Should().ThrowAsync<RuleException>().WithMessage("The reason is required.");
        (await c.L.Applications.RejectAsync(one.Id, new DecisionRequest("Outside the service area"), default)).Status.Should().Be("Rejected");
        (await c.L.Applications.CancelAsync(two.Id, default)).Status.Should().Be("Cancelled");
        var again = () => c.L.Applications.CancelAsync(one.Id, default);
        await again.Should().ThrowAsync<RuleException>();
    }

    // ── Approval creates the account and charges the fees ──────────────────────────────────────────

    [Fact]
    public async Task Approval_CreatesAnApplicantAccount_AndChargesTheFeesOnItsLedger()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;

        var app = await ApprovedAsync(c);

        (app.Status, app.AccountNo, app.FeesPaid, app.FeesOpen, app.DecidedBy).Should().Be(("Approved", "000001", false, 2000m, "manager@example.com"));
        var consumer = await c.L.Consumers.GetAsync(app.ConsumerId!.Value, true, default);
        (consumer.State, consumer.Name, consumer.Latitude, consumer.Balance).Should().Be(("Applicant", "Maria Santos", 8.5m, 2000m));
        var ledger = (await c.L.Consumers.LedgerAsync(consumer.Id, new LedgerQuery(), default)).Items;
        ledger.Select(e => (e.Kind, e.Debit, e.Reference)).Should().BeEquivalentTo([("Fee", 1500m, "SA-000001"), ("Fee", 500m, "SA-000001")]);
        ledger.Should().Contain(e => e.Description == "Meter deposit (deposit)");
    }

    [Fact]
    public async Task TheFees_ArePaidAtTheCashier_AndOnlyThenCanTheMeterGoIn()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var app = await ApprovedAsync(c);
        var meter = await c.L.Meters.SaveAsync(null, new MeterRequest("M-77", null, "1/2", null), default);
        Become(c.L, Manager, "technician@example.com");

        var early = () => c.L.Applications.InstallAsync(app.Id, new InstallRequest(meter.Id, null, 0m), default);
        await early.Should().ThrowAsync<RuleException>().WithMessage("*fees are not paid yet (2,000.00 still open)*");

        await PayAsync(c, app.ConsumerId!.Value, 1500m);
        (await c.L.Applications.GetAsync(app.Id, default)).Should().Match<ApplicationDto>(a => !a.FeesPaid && a.FeesOpen == 500m);
        await PayAsync(c, app.ConsumerId!.Value, 500m);
        var paid = await c.L.Applications.GetAsync(app.Id, default);
        (paid.FeesPaid, paid.FeesOpen, paid.Fees.All(f => f.Paid)).Should().Be((true, 0m, true));
    }

    // ── Fee waivers ────────────────────────────────────────────────────────────────────────────────

    private static Guid FeeId(ApplicationDto a, string description) => a.Fees.Single(f => f.Description == description).Id;

    [Fact]
    public async Task AWaiver_IsACreditMemoWaitingForApproval_AndOnceApprovedTheMeterCanGoIn()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var app = await ApprovedAsync(c);

        var asked = await c.L.Applications.RequestFeeWaiverAsync(app.Id, new FeeWaiverRequest([FeeId(app, "Connection fee"), FeeId(app, "Meter deposit")], "Indigent family, mayor's endorsement on file"), default);

        asked.FeeWaiver.Should().Match<FeeWaiverDto>(w => w.Status == "Pending" && w.Amount == 2000m && w.IsMine && w.Reason.StartsWith(app.ApplicationNumber));
        asked.Fees.Should().OnlyContain(f => f.Waiver == "Pending");
        (asked.FeesPaid, asked.FeesOpen).Should().Be((false, 2000m), "nothing changes until the waiver is approved");
        var memo = await c.L.Db.Adjustments.SingleAsync();
        (memo.Kind, memo.Category, memo.ConsumerId).Should().Be((MemoKind.Credit, AdjustmentCategory.ConnectionFeeWaiver, app.ConsumerId!.Value));

        var own = () => c.L.Adjustments.ApproveAsync(memo.Id, default);
        await own.Should().ThrowAsync<RuleException>().WithMessage("*own request*");
        Become(c.L, Taker, "cashier@example.com");
        await c.L.Adjustments.ApproveAsync(memo.Id, default);

        var waived = await c.L.Applications.GetAsync(app.Id, default);
        (waived.FeesPaid, waived.FeesOpen, waived.FeeWaiver!.Status, waived.FeeWaiver.MemoNumber).Should().Be((true, 0m, "Approved", "CM-000001"));
        waived.Fees.Should().OnlyContain(f => f.Waiver == "Waived");
        var meter = await c.L.Meters.SaveAsync(null, new MeterRequest("M-77", null, "1/2", null), default);
        (await c.L.Applications.InstallAsync(app.Id, new InstallRequest(meter.Id, null, 0m), default)).Status.Should().Be("Installed");
    }

    [Fact]
    public async Task APartWaiver_LeavesTheRestToPay_AndOnlyOneWaiverWaitsAtATime()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var app = await ApprovedAsync(c);

        var asked = await c.L.Applications.RequestFeeWaiverAsync(app.Id, new FeeWaiverRequest([FeeId(app, "Connection fee")], "Senior citizen exception"), default);
        asked.FeeWaiver!.Amount.Should().Be(1500m);
        asked.Fees.Single(f => f.Description == "Meter deposit").Waiver.Should().BeNull();
        var again = () => c.L.Applications.RequestFeeWaiverAsync(app.Id, new FeeWaiverRequest([FeeId(app, "Meter deposit")], "And the deposit"), default);
        await again.Should().ThrowAsync<RuleException>().WithMessage("*already waiting for approval*");

        Become(c.L, Taker, "cashier@example.com");
        await c.L.Adjustments.ApproveAsync((await c.L.Db.Adjustments.SingleAsync()).Id, default);
        (await c.L.Applications.GetAsync(app.Id, default)).Should().Match<ApplicationDto>(a => !a.FeesPaid && a.FeesOpen == 500m);
        await PayAsync(c, app.ConsumerId!.Value, 500m);
        (await c.L.Applications.GetAsync(app.Id, default)).FeesPaid.Should().BeTrue();
    }

    [Fact]
    public async Task AWaiver_NeedsAReason_AnApprovedApplication_AndFeesStillOpen()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var pending = await c.L.Applications.ApplyAsync(Apply(c, "Pedro Cruz"), default);
        var early = () => c.L.Applications.RequestFeeWaiverAsync(pending.Id, new FeeWaiverRequest([pending.Fees[0].Id], "Exception"), default);
        await early.Should().ThrowAsync<RuleException>().WithMessage("*once the application is approved*");

        var app = await ApprovedAsync(c);
        var noReason = () => c.L.Applications.RequestFeeWaiverAsync(app.Id, new FeeWaiverRequest([FeeId(app, "Connection fee")], " "), default);
        await noReason.Should().ThrowAsync<RuleException>();
        var none = () => c.L.Applications.RequestFeeWaiverAsync(app.Id, new FeeWaiverRequest([], "Exception"), default);
        await none.Should().ThrowAsync<RuleException>().WithMessage("Choose the fees to waive.");

        await PayAsync(c, app.ConsumerId!.Value, 2000m);
        var paid = () => c.L.Applications.RequestFeeWaiverAsync(app.Id, new FeeWaiverRequest([FeeId(app, "Connection fee")], "Exception"), default);
        await paid.Should().ThrowAsync<RuleException>().WithMessage("*already paid*");
    }

    [Fact]
    public async Task FeesPaidWhileAWaiverWaited_StopItsApproval_AndTheMemoFormCantMakeOne()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var app = await ApprovedAsync(c);
        await c.L.Applications.RequestFeeWaiverAsync(app.Id, new FeeWaiverRequest([FeeId(app, "Connection fee"), FeeId(app, "Meter deposit")], "Exception"), default);
        await PayAsync(c, app.ConsumerId!.Value, 1500m);

        var approve = () => c.L.Adjustments.ApproveAsync(c.L.Db.Adjustments.Single().Id, default);
        await approve.Should().ThrowAsync<RuleException>().WithMessage("Only 500.00 of the fees is still open*");

        var direct = () => c.L.Adjustments.RequestAsync(new AdjustmentRequest(app.ConsumerId!.Value, null, MemoKind.Credit, AdjustmentCategory.ConnectionFeeWaiver, 10m, "Exception"), default);
        await direct.Should().ThrowAsync<RuleException>().WithMessage("*asked for from the application*");
    }

    [Fact]
    public async Task InstallingAndActivating_PutsTheMeterOnTheAccount_AndMakesItBillable()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var app = await ApprovedAsync(c);
        await PayAsync(c, app.ConsumerId!.Value, 2000m);
        var meter = await c.L.Meters.SaveAsync(null, new MeterRequest("M-77", null, "1/2", null), default);
        Become(c.L, Manager, "technician@example.com");

        var tooEarly = () => c.L.Applications.ActivateAsync(app.Id, default);
        await tooEarly.Should().ThrowAsync<RuleException>().WithMessage("*after the meter is installed*");
        var installed = await c.L.Applications.InstallAsync(app.Id, new InstallRequest(meter.Id, null, 12.5m), default);
        (installed.Status, installed.MeterNo, installed.InitialReading, installed.InstalledOn).Should().Be(("Installed", "M-77", 12.5m, new DateOnly(2026, 12, 18)));
        (await c.L.Consumers.GetAsync(app.ConsumerId!.Value, false, default)).State.Should().Be("Applicant");

        var done = await c.L.Applications.ActivateAsync(app.Id, default);
        done.Status.Should().Be("Completed");
        var consumer = await c.L.Consumers.GetAsync(app.ConsumerId!.Value, true, default);
        (consumer.State, consumer.Meters.Single().MeterNo, consumer.Balance).Should().Be(("Active", "M-77", 0m));
    }

    [Fact]
    public async Task AnApplicant_IsNotBilled_UntilActivated()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var app = await ApprovedAsync(c);

        var active = await c.L.Db.Consumers.CountAsync(x => x.ConsumerState == ConsumerStatus.Active);

        active.Should().Be(0, "an applicant is not part of a bill run");
        (await c.L.Cashiering.LookupAsync("Santos", default)).Single().State.Should().Be("Applicant");
    }

    [Fact]
    public async Task WithNoFees_ApprovalChargesNothing_AndTheMeterCanGoInAtOnce()
    {
        var c = await SetUpAsync(withFees: false);
        await using var _ = c.L;
        var app = await ApprovedAsync(c);
        var meter = await c.L.Meters.SaveAsync(null, new MeterRequest("M-1", null, "1/2", null), default);

        (app.FeesTotal, app.FeesPaid).Should().Be((0m, true));
        (await c.L.Applications.InstallAsync(app.Id, new InstallRequest(meter.Id, null, 0m), default)).Status.Should().Be("Installed");
    }

    // ── Lists and isolation ────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheList_FiltersByStatus_AndAnotherLocationSeesNothing()
    {
        var database = new TestDatabase();
        await using var a = await Location.CreateAsync(database, Guid.Parse("aaaaaaaa-0000-0000-0000-00000000000a"));
        await using var b = await Location.CreateAsync(database, Guid.Parse("bbbbbbbb-0000-0000-0000-00000000000b"));
        var c = await SetUpAsync(a);
        var done = await c.L.Applications.ApplyAsync(Apply(c), default);
        await c.L.Applications.ApplyAsync(Apply(c, "Juan Cruz"), default);
        await c.L.Applications.RejectAsync(done.Id, new DecisionRequest("No"), default);

        (await a.Applications.SearchAsync(new ApplicationQuery(Status: "Open"), default)).Items.Single().ApplicantName.Should().Be("Juan Cruz");
        (await a.Applications.SearchAsync(new ApplicationQuery(Status: "Rejected"), default)).Total.Should().Be(1);
        (await a.Applications.SearchAsync(new ApplicationQuery(Search: "SA-000002"), default)).Total.Should().Be(1);
        (await b.Applications.SearchAsync(new ApplicationQuery(), default)).Total.Should().Be(0);
        (await b.Applications.GetFeesAsync(default)).Should().BeEmpty();
        var read = () => b.Applications.GetAsync(done.Id, default);
        await read.Should().ThrowAsync<NotFoundException>();
    }
}
