using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Approvals;
using WaterWorks.Core.Cashiering;
using WaterWorks.Core.Common;
using WaterWorks.Core.Disconnections;
using WaterWorks.Core.Periods;
using WaterWorks.Core.Readings;
using WaterWorks.Core.Registry;
using WaterWorks.Core.Transfers;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.Disconnections;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Transfers;

/// <summary>
/// Today is 2026-12-18. Ana (meter M-1) owes 378.00: her November bill, which stopped at 121 and was due 20 November.
/// The rate: 150.00 for the first 10 m³, then 18.00 for every m³.
/// </summary>
public class TransferTests
{
    private static readonly DateOnly Today = new(2026, 12, 18);
    private static readonly TransferRulesDto Quick = TransferRules.Default with { Inspection = TransferStep.Never, Approval = TransferStep.Never };

    private static async Task<(DisconnectionTests.Ctx C, RouteDto NewRoute)> SetUpAsync(TransferRulesDto? rules = null, bool paid = false)
    {
        var c = await DisconnectionTests.SetUpAsync();
        var route = await c.L.AddRouteAsync("San Roque", "Zone 9", "Route Z");
        if (rules is not null) await c.L.Transfers.SaveRulesAsync(rules, default);
        if (paid) await PayAsync(c, 378m);
        return (c, route);
    }

    private static TransferRequest Ask(DisconnectionTests.Ctx c, RouteDto route) => new(c.Ana.Id, TransferKind.NewSite, "Purok 7, San Roque", route.Id, 10.5m, 123.5m, "Moving house");

    private static async Task PayAsync(DisconnectionTests.Ctx c, decimal amount)
    {
        if (await c.L.Cashiering.GetMySessionAsync(default) is null) await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        await c.L.Cashiering.ReceiveAsync(new ReceivePaymentRequest(c.Ana.Id, c.Cash.Id, amount, null, null, null, Guid.NewGuid().ToString()), default);
    }

    private static async Task<T> AsManagerAsync<T>(Location l, Func<Task<T>> act)
    {
        var (id, name) = (l.User.UserId, l.User.Name);
        (l.User.UserId, l.User.Name) = (Guid.Parse("aaaaaaaa-2222-2222-2222-222222222222"), "manager@example.com");
        try { return await act(); }
        finally { (l.User.UserId, l.User.Name) = (id, name); }
    }

    private static async Task<Meter> SpareAsync(Location l)
    {
        var spare = await l.Meters.SaveAsync(null, new MeterRequest("M-2", null, "1/2", null), default);
        return await l.Db.Meters.SingleAsync(m => m.Id == spare.Id);
    }

    private static Task<Consumer> AnaAsync(DisconnectionTests.Ctx c) => c.L.Db.Consumers.AsNoTracking().SingleAsync(x => x.Id == c.Ana.Id);

    // ── Rules ──────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheRules_StartAtTheUsualPractice_AreSaved_AndValidated()
    {
        await using var l = await Location.CreateAsync();
        (await l.Transfers.GetRulesAsync(default)).Should().BeEquivalentTo(TransferRules.Default);

        var own = new TransferRulesDto(TransferStep.NewSiteOnly, TransferStep.Never, UnpaidRule.OverdueOnly, false, false, 100m, 350.50m, true, true, ["Valid ID", " Lot title ", "valid id"], true);
        await l.Transfers.SaveRulesAsync(own, default);
        (await l.Transfers.GetRulesAsync(default)).Should().BeEquivalentTo(own with { Documents = ["Valid ID", "Lot title"] });

        foreach (var bad in new[] { own with { TransferFee = -1m }, own with { RelocationFee = 1.005m }, own with { Documents = [] }, own with { Documents = [new string('x', 501)] }, own with { Unpaid = (UnpaidRule)9 } })
            await ((Func<Task>)(() => l.Transfers.SaveRulesAsync(bad, default))).Should().ThrowAsync<RuleException>();

        // No documents at all is a choice too, not a reason to fall back to the usual list.
        await l.Transfers.SaveRulesAsync(own with { Documents = [], DocumentsRequired = false }, default);
        (await l.Transfers.GetRulesAsync(default)).Documents.Should().BeEmpty();
    }

    // ── The usual way ──────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheUsualWay_InspectedApprovedPaidMoved_KeepsTheAccountAndItsMeter()
    {
        var (c, route) = await SetUpAsync(TransferRules.Default with { TransferFee = 300m });
        await using var _ = c.L;
        var transfers = c.L.Transfers;

        var t = await transfers.RequestAsync(Ask(c, route), default);
        (t.TransferNumber, t.Status, t.Owed, t.ChargesTotal).Should().Be(("TR-000001", "ForInspection", 378m, 300m));
        t = await transfers.InspectAsync(t.Id, new TransferInspectRequest(true, "Main line is 5 m away", null, 10.6m, 123.6m, [new TransferChargeRequest("Pipes and fittings", 450m)]), default);
        t.Status.Should().Be("ForApproval");
        (await c.L.Db.LedgerEntries.CountAsync(e => e.Reference == t.TransferNumber)).Should().Be(0, "nothing is charged before it is approved");

        await ((Func<Task>)(() => transfers.ApproveAsync(t.Id, default))).Should().ThrowAsync<RuleException>().WithMessage("*can't approve a transfer you took*");
        await AsManagerAsync(c.L, async () =>
        {
            var item = (await c.L.Approvals.GetInboxAsync(false, default)).Items.Should().ContainSingle().Subject;
            (item.Type, item.Path, item.Amount).Should().Be(("Transfer", "/transfers", 750m));
            return await transfers.ApproveAsync(t.Id, default);
        });
        t = await transfers.GetAsync(t.Id, default);
        (t.Status, t.Owed, t.ChargesOpen).Should().Be(("Approved", 378m, 750m));
        t.Blockers.Should().HaveCount(2);
        await ((Func<Task>)(() => transfers.MoveAsync(t.Id, new MoveRequest(), default))).Should().ThrowAsync<RuleException>().WithMessage("*378.00 is still unpaid*not paid yet (750.00)*");

        await PayAsync(c, 378m);
        (await transfers.GetAsync(t.Id, default)).Blockers.Should().ContainSingle();
        await PayAsync(c, 750m);
        (await AnaAsync(c)).Address.Should().Be("Purok 1", "nothing changes before the move");

        var done = await transfers.MoveAsync(t.Id, new MoveRequest(Reading: 125m), default);

        (done.Status, done.MovedOn, done.FromAddress, done.FromRouteName, done.MoveReading, done.LastCharge).Should().Be(("Completed", Today, "Purok 1", "Route A", 125m, null));
        done.Charges.Should().OnlyContain(x => x.Paid);
        var ana = await AnaAsync(c);
        (ana.AccountNo, ana.Address, ana.RouteId, ana.ZoneId, ana.BarangayId, ana.Sequence, ana.Latitude).Should().Be((c.Ana.AccountNo, "Purok 7, San Roque", route.Id, route.ZoneId, route.BarangayId, 10, 10.6m));
        var meter = await c.L.Db.MeterAssignments.AsNoTracking().SingleAsync(a => a.ConsumerId == c.Ana.Id);
        (meter.ToDate, meter.InitialReading).Should().Be((null, 100m), "the same meter carries on, so the next bill covers the whole month");
        (await c.L.Activity.GetAsync(c.Ana.Id, new ActivityAccess(true, true, true, true, true), default)).Transfers.Should().ContainSingle().Which.ToAddress.Should().Be("Purok 7, San Roque");
    }

    [Fact]
    public async Task TheNextBill_AfterTheSameMeterMoved_CoversTheWholeMonth_AtTheNewPlace()
    {
        var (c, route) = await SetUpAsync(Quick, paid: true);
        await using var _ = c.L;
        var t = await c.L.Transfers.RequestAsync(Ask(c, route), default);
        await c.L.Transfers.MoveAsync(t.Id, new MoveRequest(), default);

        var bill = await BillDecemberAsync(c, route, 131m);

        (bill.PreviousReading, bill.Consumption, bill.RouteName, bill.Address).Should().Be((121m, 10m, "Route Z", "Purok 7, San Roque"));
    }

    private static async Task<Bill> BillDecemberAsync(DisconnectionTests.Ctx c, RouteDto route, decimal reading)
    {
        var period = await c.L.Periods.CreateAsync(2026, 12, default);
        await c.L.Periods.SaveScheduleAsync(period.Id, new ScheduleRequest(route.ZoneId, "Juan", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 5),
            new DateOnly(2026, 12, 8), new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 25), new DateOnly(2026, 12, 28)), default);
        var read = (await c.L.Readings.CaptureAsync(new CaptureRequest(period.Id, [new CaptureEntry(c.Ana.Id, reading, null, null, null, null)]), default)).Single();
        await c.L.Readings.ApproveAsync([read.ReadingId!.Value], default);
        await c.L.BillRuns.GenerateAsync(new WaterWorks.Core.Billing.GenerateRequest(period.Id, BillRunScope.Location, null), default);
        return await c.L.Db.Bills.AsNoTracking().SingleAsync(b => b.BillingPeriodId == period.Id);
    }

    // ── The settings ───────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task StepsCanBeTurnedOff_ForAll_OrOnlyWithinTheSameProperty()
    {
        var (c, route) = await SetUpAsync(TransferRules.Default with { Inspection = TransferStep.NewSiteOnly, Approval = TransferStep.NewSiteOnly, RelocationFee = 80m });
        await using var _ = c.L;
        var within = await c.L.Transfers.RequestAsync(new TransferRequest(c.Ana.Id, TransferKind.Relocation, null, null, null, null, "To the front gate"), default);
        (within.Status, within.ChargesOpen, within.ToAddress, within.ToRouteName).Should().Be(("Approved", 80m, "Purok 1", "Route A"));
        await c.L.Transfers.CancelAsync(within.Id, default);
        (await c.L.Transfers.RequestAsync(Ask(c, route), default)).Status.Should().Be("ForInspection");
    }

    [Fact]
    public async Task Cancelling_TakesTheChargesBack_ButNotOnceTheyArePaid()
    {
        var (c, route) = await SetUpAsync(Quick with { TransferFee = 300m });
        await using var _ = c.L;
        var first = await c.L.Transfers.RequestAsync(Ask(c, route), default);
        await c.L.Transfers.CancelAsync(first.Id, default);
        (await c.L.Consumers.GetAsync(c.Ana.Id, true, default)).Balance.Should().Be(378m);
        (await c.L.Transfers.GetAsync(first.Id, default)).Charges.Single().Paid.Should().BeFalse();

        var second = await c.L.Transfers.RequestAsync(Ask(c, route), default);
        await PayAsync(c, 678m);
        await ((Func<Task>)(() => c.L.Transfers.CancelAsync(second.Id, default))).Should().ThrowAsync<RuleException>().WithMessage("*already paid*");
    }

    [Theory]
    [InlineData(UnpaidRule.Everything, 378, false)]
    [InlineData(UnpaidRule.OverdueOnly, 378, false)]
    [InlineData(UnpaidRule.Nothing, 0, true)]
    public async Task WhatMustBePaid_IsTheLocationsChoice(UnpaidRule rule, decimal owed, bool moves)
    {
        var (c, route) = await SetUpAsync(Quick with { Unpaid = rule });
        await using var _ = c.L;
        (await c.L.Transfers.CheckAsync(c.Ana.Id, default)).Should().Be(new TransferCheck(owed, 378m, null));
        var t = await c.L.Transfers.RequestAsync(Ask(c, route), default);
        t.Owed.Should().Be(owed);
        t.Blockers.Any().Should().Be(!moves);
        if (moves) (await c.L.Transfers.MoveAsync(t.Id, new MoveRequest(), default)).Status.Should().Be("Completed");
    }

    [Fact]
    public async Task ABillNotDueYet_DoesNotBlock_WhenOnlyOverdueBillsMustBePaid()
    {
        var (c, _) = await SetUpAsync(Quick with { Unpaid = UnpaidRule.OverdueOnly });
        await using var __ = c.L;
        (await c.L.Db.Bills.SingleAsync()).DueDate = Today;
        await c.L.Db.SaveChangesAsync();
        (await c.L.Transfers.CheckAsync(c.Ana.Id, default)).Owed.Should().Be(0m);
    }

    [Fact]
    public async Task AnException_NeedsApproval_EvenWhereTransfersDoNot_AndLetsTheUnpaidBalanceMove()
    {
        var (c, route) = await SetUpAsync(Quick with { TransferFee = 300m, PayChargesFirst = false });
        await using var _ = c.L;
        var t = await c.L.Transfers.RequestAsync(Ask(c, route) with { UnpaidException = "Promissory note on file" }, default);
        t.Status.Should().Be("ForApproval");
        await AsManagerAsync(c.L, async () =>
        {
            (await c.L.Approvals.GetInboxAsync(false, default)).Items.Single().Detail.Should().Contain("378.00 unpaid: Promissory note on file");
            return await c.L.Transfers.ApproveAsync(t.Id, default);
        });
        (await c.L.Transfers.MoveAsync(t.Id, new MoveRequest(), default)).Status.Should().Be("Completed");
        (await c.L.Consumers.GetAsync(c.Ana.Id, true, default)).Balance.Should().Be(678m, "the fee is collected with the next bill");
    }

    [Fact]
    public async Task AnException_IsRefusedWhereTheLocationAllowsNone()
    {
        var (c, route) = await SetUpAsync(Quick with { AllowException = false });
        await using var _ = c.L;
        await ((Func<Task>)(() => c.L.Transfers.RequestAsync(Ask(c, route) with { UnpaidException = "Please" }, default))).Should().ThrowAsync<RuleException>().WithMessage("*does not move*");
    }

    [Fact]
    public async Task RequiredDocuments_HoldTheApproval_UntilTheyAreOnFile()
    {
        var (c, route) = await SetUpAsync(TransferRules.Default with { Inspection = TransferStep.Never, Documents = ["Valid ID", "Lot title"], DocumentsRequired = true });
        await using var _ = c.L;
        var t = await c.L.Transfers.RequestAsync(Ask(c, route) with { Documents = ["Valid ID"] }, default);
        t.MissingDocuments.Should().Equal("Lot title");
        await ((Func<Task>)(() => AsManagerAsync(c.L, () => c.L.Transfers.ApproveAsync(t.Id, default)))).Should().ThrowAsync<RuleException>().WithMessage("Not on file yet: Lot title.");
        await c.L.Transfers.SaveDocumentsAsync(t.Id, new TransferDocumentsRequest(["Valid ID", "Lot title"]), default);
        (await AsManagerAsync(c.L, () => c.L.Transfers.ApproveAsync(t.Id, default))).Status.Should().Be("Approved");
    }

    [Fact]
    public async Task ADisconnectedConsumer_MovesOnlyWhereAllowed_AndStaysDisconnected()
    {
        var (c, route) = await SetUpAsync(Quick, paid: true);
        await using var _ = c.L;
        (await c.L.Db.Consumers.SingleAsync(x => x.Id == c.Ana.Id)).ConsumerState = ConsumerStatus.Disconnected;
        await c.L.Db.SaveChangesAsync();
        await ((Func<Task>)(() => c.L.Transfers.RequestAsync(Ask(c, route), default))).Should().ThrowAsync<RuleException>().WithMessage("*disconnected*");

        await c.L.Transfers.SaveRulesAsync(Quick with { AllowDisconnected = true }, default);
        var t = await c.L.Transfers.RequestAsync(Ask(c, route), default);
        await c.L.Transfers.MoveAsync(t.Id, new MoveRequest(), default);
        (await AnaAsync(c)).ConsumerState.Should().Be(ConsumerStatus.Disconnected);
    }

    // ── The meter ──────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task AnotherMeter_ChargesTheOldOnesLastUsage_AsThePreviewSaid_AndStartsFromItsOwnReading()
    {
        var (c, route) = await SetUpAsync(Quick, paid: true);
        await using var _ = c.L;
        var spare = await SpareAsync(c.L);
        var t = await c.L.Transfers.RequestAsync(Ask(c, route), default);
        await ((Func<Task>)(() => c.L.Transfers.MoveAsync(t.Id, new MoveRequest(NewMeterId: spare.Id), default))).Should().ThrowAsync<RuleException>().WithMessage("Enter the meter reading*");
        await ((Func<Task>)(() => c.L.Transfers.MoveAsync(t.Id, new MoveRequest(Reading: 120m, NewMeterId: spare.Id), default))).Should().ThrowAsync<RuleException>().WithMessage("*below the last one, 121*");
        c.L.Db.ChangeTracker.Clear();

        var preview = await c.L.Transfers.PreviewMoveAsync(t.Id, null, 142.5m, true, default);
        (preview.ChargesUsage, preview.Usage, preview.Amount, preview.MeterNo).Should().Be((true, 21.5m, 387m, "M-1"));
        (await c.L.Transfers.PreviewMoveAsync(t.Id, null, 142.5m, false, default)).Amount.Should().Be(0m, "the same meter just carries on");

        var done = await c.L.Transfers.MoveAsync(t.Id, new MoveRequest(Reading: 142.5m, NewMeterId: spare.Id, NewMeterReading: 5m), default);

        (done.LastUsage, done.LastCharge, done.NewMeterNo).Should().Be((21.5m, 387m, "M-2"));
        (await c.L.Consumers.GetAsync(c.Ana.Id, true, default)).Balance.Should().Be(387m);
        var meters = await c.L.Db.MeterAssignments.AsNoTracking().Include(a => a.Meter).Where(a => a.ConsumerId == c.Ana.Id).ToDictionaryAsync(a => a.Meter.MeterNo);
        (meters["M-1"].ToDate, meters["M-1"].FinalReading, meters["M-1"].Meter.MeterState).Should().Be((Today, 142.5m, MeterStatus.InStock));
        (meters["M-2"].ToDate, meters["M-2"].InitialReading, meters["M-2"].Meter.MeterState).Should().Be((null, 5m, MeterStatus.Installed));
        var bill = await BillDecemberAsync(c, route, 15m);
        (bill.PreviousReading, bill.Consumption).Should().Be((5m, 10m));
    }

    [Fact]
    public async Task AMeterThatCannotBeRead_IsSettledAtTheLastReadingKnown()
    {
        var (c, route) = await SetUpAsync(Quick, paid: true);
        await using var _ = c.L;
        var spare = await SpareAsync(c.L);
        var t = await c.L.Transfers.RequestAsync(Ask(c, route), default);
        var done = await c.L.Transfers.MoveAsync(t.Id, new MoveRequest(UnreadableReason: "Glass broken", NewMeterId: spare.Id, OldMeterDefective: true), default);
        (done.UnreadableReason, done.LastCharge, done.MoveReading).Should().Be(("Glass broken", 0m, null));
        (await c.L.Db.Meters.AsNoTracking().SingleAsync(m => m.MeterNo == "M-1")).MeterState.Should().Be(MeterStatus.Defective);
    }

    [Fact]
    public async Task SettlingAtTheMove_ChargesTheOldPlace_AndTheSameMeterCountsOnFromThere_ButTheOldBillStays()
    {
        var (c, route) = await SetUpAsync(Quick with { ChargeUsageAtMove = true, Unpaid = UnpaidRule.Nothing });
        await using var _ = c.L;
        var t = await c.L.Transfers.RequestAsync(Ask(c, route), default);
        (await c.L.Transfers.MoveAsync(t.Id, new MoveRequest(Reading: 126m), default)).LastCharge.Should().Be(150m);

        var bill = await BillDecemberAsync(c, route, 138m);
        (bill.PreviousReading, bill.Consumption, bill.MeterNo).Should().Be((126m, 12m, "M-1"));
        (await c.L.Db.Meters.AsNoTracking().SingleAsync()).MeterState.Should().Be(MeterStatus.Installed);
    }

    // ── What it is not mixed with ──────────────────────────────────────────────────────────────────

    [Fact]
    public async Task OneTransferAtATime_AndTheAccountIsNotClosedMeanwhile()
    {
        var (c, route) = await SetUpAsync(paid: true);
        await using var _ = c.L;
        var t = await c.L.Transfers.RequestAsync(Ask(c, route), default);
        await ((Func<Task>)(() => c.L.Transfers.RequestAsync(Ask(c, route), default))).Should().ThrowAsync<RuleException>().WithMessage($"*{t.TransferNumber}*");
        (await c.L.Closures.PreviewAsync(c.Ana.Id, default)).Blocker.Should().Contain(t.TransferNumber);

        await c.L.Transfers.InspectAsync(t.Id, new TransferInspectRequest(false, "No main line there"), default);
        (await c.L.Closures.PreviewAsync(c.Ana.Id, default)).CanClose.Should().BeTrue();
        (await c.L.Transfers.SearchAsync(new TransferQuery(Status: "Open"), default)).Total.Should().Be(0);
        (await c.L.Transfers.SearchAsync(new TransferQuery(Search: "San Roque"), default)).Items.Single().Status.Should().Be("Rejected");
    }

    [Fact]
    public async Task TheMove_IsNotDatedInTheFuture_InALockedMonth_OrBeforeTheDayAskedFor()
    {
        var (c, route) = await SetUpAsync(Quick, paid: true);
        await using var _ = c.L;
        var t = await c.L.Transfers.RequestAsync(Ask(c, route) with { WantedOn = Today }, default);
        (await c.L.Db.BillingPeriods.SingleAsync(p => p.Month == 11)).IsLocked = true;
        await c.L.Db.SaveChangesAsync();
        foreach (var day in new[] { Today.AddDays(1), Today.AddDays(-1) })
            await ((Func<Task>)(() => c.L.Transfers.MoveAsync(t.Id, new MoveRequest(day), default))).Should().ThrowAsync<RuleException>();
        (await c.L.Db.ConnectionTransfers.SingleAsync()).WantedOn = null;
        await c.L.Db.SaveChangesAsync();
        await ((Func<Task>)(() => c.L.Transfers.MoveAsync(t.Id, new MoveRequest(new DateOnly(2026, 11, 30)), default))).Should().ThrowAsync<RuleException>().WithMessage("*November 2026 is locked*");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OnRealMySql_ARequestIsMade_FoundAndMoved(bool otherMeter)
    {
        if (MySqlTestDatabase.ServerConnection is null) return;
        await using var database = await MySqlTestDatabase.CreateAsync();
        await using var l = await Location.CreateAsync(database, Guid.NewGuid());
        var c = await DisconnectionTests.SetUpAsync(l);
        await l.Transfers.SaveRulesAsync(Quick with { Unpaid = UnpaidRule.Nothing }, default);
        var t = await l.Transfers.RequestAsync(Ask(c, await l.AddRouteAsync("San Roque", "Zone 9", "Route Z")), default);
        (await l.Transfers.SearchAsync(new TransferQuery(Search: "san roque", Status: "Open"), default)).Total.Should().Be(1);
        var spare = otherMeter ? await SpareAsync(l) : null;
        (await l.Transfers.MoveAsync(t.Id, new MoveRequest(Reading: 130m, NewMeterId: spare?.Id), default)).Status.Should().Be("Completed");
    }
}
