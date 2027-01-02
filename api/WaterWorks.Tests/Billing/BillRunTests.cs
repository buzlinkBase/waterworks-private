using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Core.Periods;
using WaterWorks.Core.Rates;
using WaterWorks.Core.Readings;
using WaterWorks.Core.Registry;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Billing;

public class BillRunTests
{
    private static readonly DateOnly Install = new(2026, 1, 1);

    private sealed class Scenario
    {
        public required Location L;
        public required RouteDto Route;
        public required ConsumerDetail Ana, Ben;
        public required PeriodDetail Dec;
        public required Guid Residential;
        public required RateSetDetail Rate;
        public GenerateRequest Whole => new(Dec.Id, BillRunScope.Location, null);
    }

    private static RateSetRequest Tariff(Guid classification, decimal rate = 18m, string name = "2026 tariff") =>
        new(name, RateMethod.WholeUsageBracket, RateScope.Location, null, Install, null, true,
            [new RateTierRequest(classification, null, 10, 0m, 150m), new RateTierRequest(classification, null, null, rate, 0m)]);

    private static async Task<ConsumerDetail> AddWithMeterAsync(Location l, string name, RouteDto route, string meterNo)
    {
        var consumer = await l.AddConsumerAsync(name, route);
        var meter = await l.Meters.SaveAsync(null, new MeterRequest(meterNo, null, "1/2", null), default);
        await l.Meters.AssignAsync(consumer.Id, new AssignMeterRequest(meter.Id, Install, 100m), default);
        return consumer;
    }

    /// <summary>Ana used 21 m³ (378.00) and Ben 5 m³ (150.00), both approved, in a scheduled December.</summary>
    private static async Task<Scenario> SetUpAsync(Location? existing = null)
    {
        var l = existing ?? await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var ana = await AddWithMeterAsync(l, "Ana", route, "M-1");
        var ben = await AddWithMeterAsync(l, "Ben", route, "M-2");
        var residential = (await l.ResidentialAsync()).Id;
        var rate = await l.Rates.SaveAsync(null, Tariff(residential), default);
        var dec = await l.Periods.CreateAsync(2026, 12, default);
        await l.Periods.SaveScheduleAsync(dec.Id, new ScheduleRequest(route.ZoneId, "Juan", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 5),
            new DateOnly(2026, 12, 8), new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 25), new DateOnly(2026, 12, 28)), default);
        var s = new Scenario { L = l, Route = route, Ana = ana, Ben = ben, Dec = dec, Residential = residential, Rate = rate };
        await ReadAsync(s, ana, 121m);
        await ReadAsync(s, ben, 105m);
        return s;
    }

    private static async Task<Guid> ReadAsync(Scenario s, ConsumerDetail consumer, decimal current, bool approve = true)
    {
        var outcome = (await s.L.Readings.CaptureAsync(new CaptureRequest(s.Dec.Id, [new CaptureEntry(consumer.Id, current, null, null, null, null)]), default)).Single();
        outcome.Error.Should().BeNull();
        if (approve) await s.L.Readings.ApproveAsync([outcome.ReadingId!.Value], default);
        return outcome.ReadingId!.Value;
    }

    [Fact]
    public async Task APostedBill_KeepsTheStartingReadingItCountedFrom()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var run = await s.L.BillRuns.GenerateAsync(s.Whole, default);
        await s.L.BillRuns.PostAsync(run.Id, default);
        var assignment = await s.L.Db.MeterAssignments.AsNoTracking().FirstAsync(a => a.ConsumerId == s.Ana.Id);

        var correct = () => s.L.Meters.CorrectInstallationAsync(assignment.Id, new CorrectInstallationRequest(Install, 90m), default);

        await correct.Should().ThrowAsync<RuleException>().WithMessage("*posted bill*");
    }

    // ── Generate ───────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Generate_MakesADraftBillForEveryApprovedReading_WithTheLinesThatExplainIt()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;

        var run = await s.L.BillRuns.GenerateAsync(s.Whole, default);

        (run.Status, run.Drafts, run.Exceptions, run.TotalCharges, run.TotalDue).Should().Be(("Draft", 2, 0, 528m, 528m));
        var bills = (await s.L.BillRuns.GetBillsAsync(run.Id, new BillQuery(), default)).Items;
        bills.Select(b => (b.ConsumerName, b.Consumption, b.CurrentCharges, b.State, b.BillNumber)).Should().Equal(("Ana", 21m, 378m, "Draft", null), ("Ben", 5m, 150m, "Draft", null));

        var detail = await s.L.BillRuns.GetBillAsync(bills[0].Id, default);
        (detail.PeriodName, detail.RateSetName, detail.MeterNo, detail.Classification).Should().Be(("December 2026", "2026 tariff", "M-1", "Residential"));
        (detail.PreviousReading, detail.CurrentReading).Should().Be((100m, 121m));
        (detail.BillDate, detail.DueDate, detail.DisconnectionDate).Should().Be((new DateOnly(2026, 12, 8), new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 28)));
        detail.Lines.Single().Description.Should().Contain("21 m³ × 18");
    }

    [Fact]
    public async Task Generate_ListsWhoCouldNotBeBilled_AndWhy()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var noReading = await AddWithMeterAsync(s.L, "Cora", s.Route, "M-3");
        var notApproved = await AddWithMeterAsync(s.L, "Dan", s.Route, "M-4");
        var unread = await AddWithMeterAsync(s.L, "Eve", s.Route, "M-5");
        var rejected = await AddWithMeterAsync(s.L, "Fay", s.Route, "M-6");
        var noMeter = await s.L.AddConsumerAsync("Gus", s.Route);
        await ReadAsync(s, notApproved, 110m, approve: false);
        await s.L.Readings.CaptureAsync(new CaptureRequest(s.Dec.Id, [new CaptureEntry(unread.Id, null, null, null, "No access", null)]), default);
        var rejectedId = await ReadAsync(s, rejected, 110m);
        await s.L.Readings.RejectAsync([rejectedId], "Photo does not match", default);

        var run = await s.L.BillRuns.GenerateAsync(s.Whole, default);

        run.Drafts.Should().Be(2);
        var exceptions = await s.L.BillRuns.GetExceptionsAsync(run.Id, default);
        exceptions.ToDictionary(e => e.ConsumerName, e => e.Kind).Should().BeEquivalentTo(new Dictionary<string, string>
        {
            ["Cora"] = "NoReading", ["Dan"] = "ReadingNotApproved", ["Eve"] = "NotRead", ["Fay"] = "ReadingRejected", ["Gus"] = "NoMeter",
        });
        exceptions.Single(e => e.ConsumerName == "Eve").Message.Should().Contain("No access");
        exceptions.Single(e => e.ConsumerName == "Fay").Message.Should().Contain("Photo does not match");
        noReading.AccountNo.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task AZoneWithoutASchedule_OrAClassWithoutARate_IsAnException_NotACrash()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var other = await s.L.AddRouteAsync("Poblacion", "Zone 2", "Route B");
        var unscheduled = await AddWithMeterAsync(s.L, "Hal", other, "M-7");
        var commercial = (await s.L.Master.GetClassificationsAsync(default)).Single(c => c.Code == "COM");
        var shop = await s.L.Consumers.CreateAsync(new ConsumerRequest(null, "Shop", null, null, null, null, commercial.Id, s.Route.Id, null, null, null, null), default);
        var meter = await s.L.Meters.SaveAsync(null, new MeterRequest("M-8", null, "1/2", null), default);
        await s.L.Meters.AssignAsync(shop.Id, new AssignMeterRequest(meter.Id, Install, 0m), default);
        await ReadAsync(s, shop, 30m);

        var run = await s.L.BillRuns.GenerateAsync(s.Whole, default);

        var exceptions = (await s.L.BillRuns.GetExceptionsAsync(run.Id, default)).ToDictionary(e => e.ConsumerName, e => e);
        exceptions["Hal"].Kind.Should().Be("NoSchedule");
        exceptions["Shop"].Kind.Should().Be("NoRate");
        exceptions["Shop"].Message.Should().Contain("Commercial");
        unscheduled.Id.Should().NotBeEmpty();
        run.Drafts.Should().Be(2);
    }

    [Fact]
    public async Task NoRate_SaysWhetherTheDatesTheClassOrTheMeterSizeIsWhatIsMissing()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;

        // The only rate set starts after the bill date (Dec 8, 2026): nothing is in force.
        await s.L.Rates.SaveAsync(s.Rate.Id, Tariff(s.Residential) with { EffectiveFrom = new DateOnly(2027, 1, 1) }, default);
        var late = await s.L.BillRuns.GenerateAsync(s.Whole, default);
        var lateMessage = (await s.L.BillRuns.GetExceptionsAsync(late.Id, default)).First(e => e.ConsumerName == "Ana").Message;
        lateMessage.Should().Contain("in force on 2026-12-08").And.Contain("first and last day");

        // In force, but its price lists are for another meter size: the message names both sizes.
        await s.L.Rates.SaveAsync(s.Rate.Id, new RateSetRequest("2026 tariff", RateMethod.WholeUsageBracket, RateScope.Location, null, Install, null, true,
            [new RateTierRequest(s.Residential, "3/4", 10, 0m, 150m), new RateTierRequest(s.Residential, "3/4", null, 18m, 0m)]), default);
        var wrongSize = await s.L.BillRuns.GenerateAsync(s.Whole, default);
        var sizeMessage = (await s.L.BillRuns.GetExceptionsAsync(wrongSize.Id, default)).First(e => e.ConsumerName == "Ana").Message;
        sizeMessage.Should().Contain("meter size 3/4").And.Contain("1/2 meter").And.Contain("or for any size");
    }

    [Fact]
    public async Task Generating_Again_ChangesNothingWhenNothingChanged()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var first = await s.L.BillRuns.GenerateAsync(s.Whole, default);

        var again = await s.L.BillRuns.GenerateAsync(s.Whole, default);

        again.Id.Should().Be(first.Id);
        (again.Drafts, again.TotalDue).Should().Be((2, 528m));
        (await s.L.Db.Bills.CountAsync()).Should().Be(2);
        (await s.L.Db.BillLines.CountAsync()).Should().Be(2);
        (await s.L.Db.BillRuns.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task Generating_Again_PicksUpAChangedRate_AReadingNowRejected_AndANewApprovedReading()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var cora = await AddWithMeterAsync(s.L, "Cora", s.Route, "M-3");
        await s.L.BillRuns.GenerateAsync(s.Whole, default);

        await s.L.Rates.SaveAsync(s.Rate.Id, Tariff(s.Residential, rate: 20m), default);   // 21 m³ is now 420.00
        var anaReading = (await s.L.Readings.SearchAsync(new ReadingQuery(Search: "Ben"), default)).Items.Single().Id;
        await s.L.Readings.RejectAsync([anaReading], "Typo", default);                      // Ben drops out
        await ReadAsync(s, cora, 112m);                                                     // Cora comes in: 12 m³ = 240.00

        var run = await s.L.BillRuns.GenerateAsync(s.Whole, default);

        var bills = (await s.L.BillRuns.GetBillsAsync(run.Id, new BillQuery(), default)).Items;
        bills.Select(b => (b.ConsumerName, b.CurrentCharges)).Should().Equal(("Ana", 420m), ("Cora", 240m));
        (await s.L.BillRuns.GetExceptionsAsync(run.Id, default)).Single().ConsumerName.Should().Be("Ben");
        (await s.L.Db.Bills.IgnoreQueryFilters().CountAsync()).Should().Be(2, "a draft that no longer applies is really deleted, not hidden");
    }

    [Fact]
    public async Task ABill_RecordsWarnings_ForNoUse_AndForACredit()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var cora = await AddWithMeterAsync(s.L, "Cora", s.Route, "M-3");
        await ReadAsync(s, cora, 100m);                                                    // no use
        await s.L.Consumers.AddOpeningBalanceAsync(s.Ana.Id, new OpeningBalanceRequest(new DateOnly(2026, 11, 30), -50m, "Advance"), default);

        var run = await s.L.BillRuns.GenerateAsync(s.Whole, default);

        var bills = (await s.L.BillRuns.GetBillsAsync(run.Id, new BillQuery(), default)).Items.ToDictionary(b => b.ConsumerName);
        bills["Cora"].Warnings.Should().Equal("No use");
        bills["Ana"].Warnings.Should().Equal("Credit balance");
        (bills["Ana"].PreviousBalance, bills["Ana"].TotalDue).Should().Be((-50m, 328m));
        bills["Ben"].Warnings.Should().BeEmpty();
        (await s.L.BillRuns.GetBillsAsync(run.Id, new BillQuery(WarningsOnly: true), default)).Total.Should().Be(2);
    }

    [Fact]
    public async Task ARunForOneZone_BillsOnlyThatZone_AndALaterWholeRun_SkipsWhatIsPosted()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var otherRoute = await s.L.AddRouteAsync("Poblacion", "Zone 2", "Route B");
        var zoneTwo = await AddWithMeterAsync(s.L, "Ivy", otherRoute, "M-9");
        await s.L.Periods.SaveScheduleAsync(s.Dec.Id, new ScheduleRequest(otherRoute.ZoneId, "Maria", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 5),
            new DateOnly(2026, 12, 8), new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 25), new DateOnly(2026, 12, 28)), default);
        await ReadAsync(s, zoneTwo, 111m);

        var zone = await s.L.BillRuns.GenerateAsync(new GenerateRequest(s.Dec.Id, BillRunScope.Zone, s.Route.ZoneId), default);
        zone.Drafts.Should().Be(2);
        zone.ScopeName.Should().Be("Zone 1");
        await s.L.BillRuns.PostAsync(zone.Id, default);

        var whole = await s.L.BillRuns.GenerateAsync(s.Whole, default);

        (whole.Drafts, whole.Posted).Should().Be((1, 0));                       // only Ivy is new; Ana and Ben stay in their posted run
        (await s.L.Db.Bills.CountAsync()).Should().Be(3);
        (await s.L.BillRuns.GetRunAsync(zone.Id, default)).Status.Should().Be("Posted");
    }

    [Fact]
    public async Task AScopeMustExist_AndALockedPeriodMakesNoBills()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;

        var noZone = () => s.L.BillRuns.GenerateAsync(new GenerateRequest(s.Dec.Id, BillRunScope.Zone, null), default);
        var unknown = () => s.L.BillRuns.GenerateAsync(new GenerateRequest(s.Dec.Id, BillRunScope.Route, Guid.NewGuid()), default);
        var wholeWithId = () => s.L.BillRuns.GenerateAsync(new GenerateRequest(s.Dec.Id, BillRunScope.Location, Guid.NewGuid()), default);
        await noZone.Should().ThrowAsync<RuleException>().WithMessage("Choose the zone*");
        await unknown.Should().ThrowAsync<RuleException>().WithMessage("*was not found*");
        await wholeWithId.Should().ThrowAsync<RuleException>();

        await s.L.Periods.SetLockedAsync(s.Dec.Id, true, default, "Test");
        var locked = () => s.L.BillRuns.GenerateAsync(s.Whole, default);
        await locked.Should().ThrowAsync<RuleException>().WithMessage("*is locked*");
    }

    // ── Post ───────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Post_NumbersTheBillsInRouteOrder_WritesTheLedger_AndLocksTheRate()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var run = await s.L.BillRuns.GenerateAsync(s.Whole, default);

        var result = await s.L.BillRuns.PostAsync(run.Id, default);

        (result.Posted, result.TotalCharges, result.TotalDue).Should().Be((2, 528m, 528m));
        var bills = (await s.L.BillRuns.GetBillsAsync(run.Id, new BillQuery(), default)).Items;
        bills.Select(b => (b.ConsumerName, b.BillNumber, b.State)).Should().Equal(("Ana", "B-00000001", "Posted"), ("Ben", "B-00000002", "Posted"));

        var ana = await s.L.Consumers.GetAsync(s.Ana.Id, includeBalance: true, default);
        ana.Balance.Should().Be(378m);
        (await s.L.Consumers.LedgerAsync(ana.Id, new LedgerQuery(), default)).Items.Single().Should().Match<LedgerLine>(l => l.Kind == "Bill" && l.Debit == 378m && l.Reference == "B-00000001" && l.Description == "Water bill December 2026" && l.EntryDate == new DateOnly(2026, 12, 8));
        (await s.L.Rates.GetAsync(s.Rate.Id, default)).IsLocked.Should().BeTrue();
        var edit = () => s.L.Rates.SaveAsync(s.Rate.Id, Tariff(s.Residential, 99m), default);
        await edit.Should().ThrowAsync<RuleException>().WithMessage("Bills already use this rate set*");
    }

    [Fact]
    public async Task ABill_NamesWhoReceivesItNow_EvenWhenSetAfterPosting()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var run = await s.L.BillRuns.GenerateAsync(s.Whole, default);
        await s.L.BillRuns.PostAsync(run.Id, default);
        (await s.L.BillRuns.GetRunBillDetailsAsync(run.Id, default)).Should().OnlyContain(b => b.CareOf == null);

        (await s.L.Db.Consumers.SingleAsync(c => c.Id == s.Ana.Id)).CareOf = "Jordz";
        await s.L.Db.SaveChangesAsync();

        var bills = await s.L.BillRuns.GetRunBillDetailsAsync(run.Id, default);
        bills.Select(b => (b.ConsumerName, b.CareOf)).Should().Equal(("Ana", "Jordz"), ("Ben", null));
        (await s.L.BillRuns.GetBillAsync(bills[0].Id, default)).CareOf.Should().Be("Jordz");
    }

    [Fact]
    public async Task Post_AddsWhatTheConsumerOwesAtThatMoment_NotWhatTheProofListSaid()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        await s.L.Consumers.AddOpeningBalanceAsync(s.Ana.Id, new OpeningBalanceRequest(new DateOnly(2026, 11, 30), 100m, null), default);
        var run = await s.L.BillRuns.GenerateAsync(s.Whole, default);
        (await s.L.BillRuns.GetBillsAsync(run.Id, new BillQuery(Search: "Ana"), default)).Items.Single().TotalDue.Should().Be(478m);

        // A payment arrives between the proof list and the posting.
        s.L.Db.LedgerEntries.Add(new LedgerEntry { ConsumerId = s.Ana.Id, EntryDate = new DateOnly(2026, 12, 2), Kind = LedgerEntryKind.Payment, Description = "Payment", Credit = 40m });
        await s.L.Db.SaveChangesAsync();
        await s.L.BillRuns.PostAsync(run.Id, default);

        var bill = await s.L.BillRuns.GetBillAsync((await s.L.BillRuns.GetBillsAsync(run.Id, new BillQuery(Search: "Ana"), default)).Items.Single().Id, default);
        (bill.PreviousBalance, bill.CurrentCharges, bill.TotalDue).Should().Be((60m, 378m, 438m));
        bill.Lines.Select(l => l.Kind).Should().Equal(BillLineKind.Water, BillLineKind.PreviousBalance);
        (await s.L.Consumers.GetAsync(s.Ana.Id, true, default)).Balance.Should().Be(438m, "the ledger gained only this bill's 378.00");
    }

    [Fact]
    public async Task AnAdvancePaidAfterTheDrafts_IsAppliedAtPosting_AndTheRestGoesToTheNextBill()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var run = await s.L.BillRuns.GenerateAsync(s.Whole, default);
        s.L.Db.LedgerEntries.Add(new LedgerEntry { ConsumerId = s.Ana.Id, EntryDate = new DateOnly(2026, 12, 2), Kind = LedgerEntryKind.Payment, Description = "Payment", Credit = 1000m });
        await s.L.Db.SaveChangesAsync();
        await s.L.BillRuns.PostAsync(run.Id, default);

        var bill = await s.L.BillRuns.GetBillAsync((await s.L.BillRuns.GetBillsAsync(run.Id, new BillQuery(Search: "Ana"), default)).Items.Single().Id, default);
        (bill.AdvanceBefore, bill.AdvanceApplied, bill.AdvanceLeft, bill.AmountToPay).Should().Be((1000m, 378m, 622m, 0m));
        bill.Lines.Last().Should().Match<BillLineDto>(l => l.Kind == BillLineKind.PreviousBalance && l.Amount == -1000m && l.Description == "Advance payment or credit");
        (await s.L.Receivables.GetDueAsync(s.Ana.Id, default)).AdvanceCredit.Should().Be(622m, "that is what the next bill starts from");

        // Ana's advance has its own figure and never lowers what Ben owes.
        var row = (await s.L.BillRuns.GetBillsAsync(run.Id, new BillQuery(Search: "Ana"), default)).Items.Single();
        (row.TotalDue, row.AdvanceLeft).Should().Be((0m, 622m));
        var summary = await s.L.BillRuns.GetRunAsync(run.Id, default);
        (summary.TotalDue, summary.AdvanceLeft).Should().Be((150m, 622m));
        var reports = new WaterWorks.Core.Reports.ReportService(s.L.Uow, s.L.Time);
        foreach (var (key, due) in new[] { ("bill-summary", 150m), ("revenue-by-class", 150m), ("consumer-ledger", 0m) })
        {
            var report = await reports.RunAsync(key, new WaterWorks.Core.Reports.ReportQuery(PeriodId: s.Dec.Id, ConsumerId: s.Ana.Id), default);
            var columns = report.Columns.ToList();
            decimal Total(string name) => report.Rows.Sum(r => Convert.ToDecimal(r[columns.IndexOf(name)]));
            (Total("Total due"), Total("Advance left")).Should().Be((due, 622m), key);
            report.Totals!.Count.Should().Be(columns.Count, key);
        }
    }

    [Fact]
    public async Task Post_IsAllOrNothing_AndTwiceIsRefused()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var run = await s.L.BillRuns.GenerateAsync(s.Whole, default);
        await s.L.BillRuns.PostAsync(run.Id, default);

        var again = () => s.L.BillRuns.PostAsync(run.Id, default);

        await again.Should().ThrowAsync<RuleException>().WithMessage("There are no draft bills to post*");
        (await s.L.Db.LedgerEntries.CountAsync(e => e.Kind == LedgerEntryKind.Bill)).Should().Be(2);
    }

    [Fact]
    public async Task Post_RefusesBillsThatAreOutOfDate_ARejectedReadingOrAChangedRate()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var run = await s.L.BillRuns.GenerateAsync(s.Whole, default);
        var benReading = (await s.L.Readings.SearchAsync(new ReadingQuery(Search: "Ben"), default)).Items.Single().Id;
        await s.L.Readings.RejectAsync([benReading], "Typo", default);

        var rejected = () => s.L.BillRuns.PostAsync(run.Id, default);
        await rejected.Should().ThrowAsync<RuleException>().WithMessage("1 bill is out of date*Generate the bills again*");

        await s.L.BillRuns.GenerateAsync(s.Whole, default);
        await s.L.Rates.SaveAsync(s.Rate.Id, Tariff(s.Residential, 25m), default);
        var rate = () => s.L.BillRuns.PostAsync(run.Id, default);
        await rate.Should().ThrowAsync<RuleException>().WithMessage("*out of date*");

        (await s.L.Db.Bills.CountAsync(b => b.BillState != BillStatus.Draft)).Should().Be(0);
        (await s.L.Db.LedgerEntries.CountAsync(e => e.Kind == LedgerEntryKind.Bill)).Should().Be(0);
    }

    [Fact]
    public async Task APostedBillsReading_CanNoLongerChange()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var run = await s.L.BillRuns.GenerateAsync(s.Whole, default);
        await s.L.BillRuns.PostAsync(run.Id, default);
        var anaReading = (await s.L.Readings.SearchAsync(new ReadingQuery(Search: "Ana"), default)).Items.Single().Id;

        var reject = (await s.L.Readings.RejectAsync([anaReading], "Changed my mind", default)).Single();
        var capture = (await s.L.Readings.CaptureAsync(new CaptureRequest(s.Dec.Id, [new CaptureEntry(s.Ana.Id, 130m, null, null, null, null)]), default)).Single();

        reject.Error.Should().Contain("posted bill");
        capture.Error.Should().Contain("already posted");
    }

    // ── Release, board, usage ──────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Release_HandsOutThePostedBills_AndNeedsThemPostedFirst()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var run = await s.L.BillRuns.GenerateAsync(s.Whole, default);
        var early = () => s.L.BillRuns.ReleaseAsync(run.Id, default);
        await early.Should().ThrowAsync<RuleException>().WithMessage("There are no posted bills to release*");

        await s.L.BillRuns.PostAsync(run.Id, default);
        (await s.L.BillRuns.ReleaseAsync(run.Id, default)).Released.Should().Be(2);

        var summary = await s.L.BillRuns.GetRunAsync(run.Id, default);
        (summary.Status, summary.Released, summary.Posted, summary.Drafts).Should().Be(("Released", 2, 0, 0));
        (await s.L.Db.Bills.AllAsync(b => b.ReleasedAt != null)).Should().BeTrue();
    }

    [Fact]
    public async Task TheBoard_ShowsEachZonesProgressThroughTheMonth()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        await s.L.AddRouteAsync("Poblacion", "Zone 2", "Route B");
        var cora = await AddWithMeterAsync(s.L, "Cora", s.Route, "M-3");
        await ReadAsync(s, cora, 100m, approve: false);      // entered, flagged (no use), not approved
        var run = await s.L.BillRuns.GenerateAsync(s.Whole, default);

        var board = await s.L.BillRuns.GetBoardAsync(s.Dec.Id, default);

        var one = board.Single(z => z.ZoneName == "Zone 1");
        (one.HasSchedule, one.Consumers, one.WithMeter, one.Read, one.Approved, one.Flagged).Should().Be((true, 3, 3, 3, 2, 1));
        (one.Drafts, one.Posted, one.Exceptions).Should().Be((2, 0, 1));
        var two = board.Single(z => z.ZoneName == "Zone 2");
        (two.HasSchedule, two.Consumers, two.Read, two.Drafts).Should().Be((false, 0, 0, 0));
        run.Id.Should().NotBeEmpty();
    }

    [Fact]
    public async Task BillsIssued_CountsPostedAndReleasedBillsOfEachMonth_NotDrafts()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var run = await s.L.BillRuns.GenerateAsync(s.Whole, default);
        (await s.L.BillRuns.GetUsageAsync(default)).Should().BeEmpty("drafts are not issued");

        await s.L.BillRuns.PostAsync(run.Id, default);

        (await s.L.BillRuns.GetUsageAsync(default)).Should().ContainSingle().Which.Should().Match<UsageRow>(u => u.Year == 2026 && u.Month == 12 && u.BillsIssued == 2 && u.Name == "December 2026");
    }

    [Fact]
    public async Task AnotherLocation_NeverSeesTheBills()
    {
        var database = new TestDatabase();
        var a = await Location.CreateAsync(database, Guid.Parse("aaaaaaaa-0000-0000-0000-00000000000a"));
        await using var _a = a;
        await using var b = await Location.CreateAsync(database, Guid.Parse("bbbbbbbb-0000-0000-0000-00000000000b"));
        var s = await SetUpAsync(a);
        var run = await s.L.BillRuns.GenerateAsync(s.Whole, default);
        await s.L.BillRuns.PostAsync(run.Id, default);

        (await b.BillRuns.ListRunsAsync(null, default)).Should().BeEmpty();
        (await b.BillRuns.GetUsageAsync(default)).Should().BeEmpty();
        var read = () => b.BillRuns.GetRunAsync(run.Id, default);
        await read.Should().ThrowAsync<NotFoundException>();
    }

    // ── Remove ─────────────────────────────────────────────────────────────────────────────────────

    private static async Task<RunSummary> ReleasedAsync(Scenario s, GenerateRequest? request = null)
    {
        var run = await s.L.BillRuns.GenerateAsync(request ?? s.Whole, default);
        await s.L.BillRuns.PostAsync(run.Id, default);
        await s.L.BillRuns.ReleaseAsync(run.Id, default);
        return run;
    }

    [Fact]
    public async Task Remove_TakesAReleasedRunBack_SoTheMonthCanBeCorrectedAndBilledAgain()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        await s.L.Consumers.AddOpeningBalanceAsync(s.Ana.Id, new OpeningBalanceRequest(new DateOnly(2026, 11, 30), 100m, null), default);
        var run = await ReleasedAsync(s, new GenerateRequest(s.Dec.Id, BillRunScope.Zone, s.Route.ZoneId));

        var result = await s.L.BillRuns.RemoveAsync(run.Id, new RemoveRunRequest("Wrong rate"), default);

        (result.Removed, result.RunRemoved, result.Kept.Count).Should().Be((2, true, 0));
        (await s.L.BillRuns.ListRunsAsync(null, default)).Should().BeEmpty();
        (await s.L.Db.BillLines.CountAsync()).Should().Be(0);
        var ana = await s.L.Consumers.GetAsync(s.Ana.Id, true, default);
        ana.Balance.Should().Be(100m, "only the opening balance is left");
        (await s.L.Consumers.LedgerAsync(ana.Id, new LedgerQuery(), default)).Items.Should().HaveCount(3, "the ledger keeps the bill and what cancelled it");
        (await s.L.Consumers.LedgerAsync(ana.Id, new LedgerQuery(), default)).Items.Should().ContainSingle(l => l.Kind == "Reversal" && l.Credit == 378m && l.Description == "Bill B-00000001 removed: Wrong rate");
        var due = await s.L.Receivables.GetDueAsync(s.Ana.Id, default);
        due.OpenItems.Sum(i => i.Open).Should().Be(100m);

        // The rate and the readings can be corrected, and the same place billed anew with new numbers.
        await s.L.Rates.SaveAsync(s.Rate.Id, Tariff(s.Residential, 20m), default);
        var benReading = (await s.L.Readings.SearchAsync(new ReadingQuery(Search: "Ben"), default)).Items.Single().Id;
        (await s.L.Readings.RejectAsync([benReading], "Misread", default)).Should().OnlyContain(o => o.Done);
        await ReadAsync(s, s.Ben, 130m);
        var again = await ReleasedAsync(s, new GenerateRequest(s.Dec.Id, BillRunScope.Zone, s.Route.ZoneId));
        var bills = (await s.L.BillRuns.GetBillsAsync(again.Id, new BillQuery(), default)).Items;
        bills.Select(b => (b.ConsumerName, b.BillNumber, b.CurrentCharges, b.PreviousBalance)).Should().Equal(("Ana", "B-00000003", 420m, 100m), ("Ben", "B-00000004", 600m, 0m));
        (await s.L.Consumers.GetAsync(s.Ana.Id, true, default)).Balance.Should().Be(520m);
    }

    [Fact]
    public async Task Remove_KeepsAPaidBill_AndTheRunWithIt()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var run = await ReleasedAsync(s);
        var payment = new LedgerEntry { Id = Guid.NewGuid(), ConsumerId = s.Ana.Id, EntryDate = new DateOnly(2026, 12, 10), Kind = LedgerEntryKind.Payment, Description = "Payment", Credit = 50m };
        s.L.Db.LedgerEntries.Add(payment);
        await s.L.Db.SaveChangesAsync();

        var result = await s.L.BillRuns.RemoveAsync(run.Id, new RemoveRunRequest("Wrong reading"), default);

        (result.Removed, result.RunRemoved).Should().Be((1, false));
        result.Kept.Single().Should().Match<KeptBill>(k => k.ConsumerName == "Ana" && k.Reason.Contains("Reverse the payment"));
        (await s.L.Consumers.GetAsync(s.Ana.Id, true, default)).Balance.Should().Be(328m);
        (await s.L.Consumers.GetAsync(s.Ben.Id, true, default)).Balance.Should().Be(0m);
        (await s.L.Rates.GetAsync(s.Rate.Id, default)).IsLocked.Should().BeTrue("the bill that stayed still uses it");
        var only = () => s.L.BillRuns.RemoveAsync(run.Id, new RemoveRunRequest("Again"), default);
        await only.Should().ThrowAsync<RuleException>().WithMessage("No bill of this run can be removed. Ana*payment*");

        // Once the payment is reversed, the bill can go too.
        s.L.Db.LedgerEntries.Add(new LedgerEntry { ConsumerId = s.Ana.Id, EntryDate = new DateOnly(2026, 12, 11), Kind = LedgerEntryKind.Reversal, Description = "Reversal", Debit = 50m, ReversesEntryId = payment.Id });
        await s.L.Db.SaveChangesAsync();
        (await s.L.BillRuns.RemoveAsync(run.Id, new RemoveRunRequest("Again"), default)).RunRemoved.Should().BeTrue();
        (await s.L.Consumers.GetAsync(s.Ana.Id, true, default)).Balance.Should().Be(0m);
    }

    [Fact]
    public async Task Remove_NeedsTheLaterMonthRemovedFirst()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var december = await ReleasedAsync(s);
        var jan = await s.L.Periods.CreateAsync(2027, 1, default);
        await s.L.Periods.SaveScheduleAsync(jan.Id, new ScheduleRequest(s.Route.ZoneId, "Juan", new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 5),
            new DateOnly(2027, 1, 8), new DateOnly(2027, 1, 20), new DateOnly(2027, 1, 25), new DateOnly(2027, 1, 28)), default);
        foreach (var (consumer, reading) in new[] { (s.Ana, 130m), (s.Ben, 110m) })
        {
            var outcome = (await s.L.Readings.CaptureAsync(new CaptureRequest(jan.Id, [new CaptureEntry(consumer.Id, reading, null, null, null, null)]), default)).Single();
            await s.L.Readings.ApproveAsync([outcome.ReadingId!.Value], default);
        }
        var january = await s.L.BillRuns.GenerateAsync(new GenerateRequest(jan.Id, BillRunScope.Location, null), default);

        var early = () => s.L.BillRuns.RemoveAsync(december.Id, new RemoveRunRequest("Wrong"), default);
        await early.Should().ThrowAsync<RuleException>().WithMessage("*Remove the later bill first*");

        await s.L.BillRuns.RemoveAsync(january.Id, new RemoveRunRequest(null), default); // drafts: no reason asked
        (await s.L.BillRuns.RemoveAsync(december.Id, new RemoveRunRequest("Wrong"), default)).Removed.Should().Be(2);
    }

    [Fact]
    public async Task Remove_AsksForAReason_AndLeavesALockedMonthAlone()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var run = await ReleasedAsync(s);

        var noReason = () => s.L.BillRuns.RemoveAsync(run.Id, new RemoveRunRequest(" "), default);
        await noReason.Should().ThrowAsync<RuleException>().WithMessage("The reason is required*");
        await s.L.Periods.SetLockedAsync(s.Dec.Id, true, default);
        var locked = () => s.L.BillRuns.RemoveAsync(run.Id, new RemoveRunRequest("Wrong"), default);
        await locked.Should().ThrowAsync<RuleException>().WithMessage("*is locked*");
        (await s.L.Db.Bills.CountAsync()).Should().Be(2);
    }

    [Fact]
    public async Task RemoveBill_TakesOneReleasedBillBack_AndMakingTheRunAgainBillsOnlyThatConsumer()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var run = await ReleasedAsync(s);
        var ana = (await s.L.BillRuns.GetBillsAsync(run.Id, new BillQuery(Search: "Ana"), default)).Items.Single();

        var noReason = () => s.L.BillRuns.RemoveBillAsync(ana.Id, new RemoveRunRequest(null), default);
        await noReason.Should().ThrowAsync<RuleException>().WithMessage("The reason is required*");
        var left = await s.L.BillRuns.RemoveBillAsync(ana.Id, new RemoveRunRequest("Misread"), default);

        (left.Id, left.Drafts, left.Released).Should().Be((run.Id, 0, 1));
        (await s.L.Consumers.GetAsync(s.Ana.Id, true, default)).Balance.Should().Be(0m);
        (await s.L.Consumers.GetAsync(s.Ben.Id, true, default)).Balance.Should().Be(150m, "the other bill is untouched");
        (await s.L.Rates.GetAsync(s.Rate.Id, default)).IsLocked.Should().BeTrue("the other bill still uses it");

        var again = await s.L.BillRuns.GenerateAsync(s.Whole, default);
        (again.Id, again.Drafts, again.Released).Should().Be((run.Id, 1, 1));
        await s.L.BillRuns.PostAsync(run.Id, default);
        (await s.L.BillRuns.GetBillsAsync(run.Id, new BillQuery(Search: "Ana"), default)).Items.Single().BillNumber.Should().Be("B-00000003");
        (await s.L.Consumers.GetAsync(s.Ana.Id, true, default)).Balance.Should().Be(378m);
    }

    [Fact]
    public async Task RemoveBill_DeletesDraftsWithoutAReason_AndKeepsTheRunWhenItsLastBillGoes()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var run = await s.L.BillRuns.GenerateAsync(s.Whole, default);

        RunSummary? left = null;
        foreach (var bill in (await s.L.BillRuns.GetBillsAsync(run.Id, new BillQuery(), default)).Items)
            left = await s.L.BillRuns.RemoveBillAsync(bill.Id, new RemoveRunRequest(null), default);

        (left!.Status, left.TotalDue).Should().Be(("No bills", 0m));
        (await s.L.Db.BillLines.CountAsync()).Should().Be(0);
        (await s.L.Db.LedgerEntries.CountAsync()).Should().Be(0, "a draft never reached the ledger");
        (await s.L.BillRuns.GenerateAsync(s.Whole, default)).Drafts.Should().Be(2);
    }

    [Fact]
    public async Task RemoveBill_LeavesAPaidBillAndALockedMonthAlone()
    {
        var s = await SetUpAsync();
        await using var _ = s.L;
        var run = await ReleasedAsync(s);
        s.L.Db.LedgerEntries.Add(new LedgerEntry { ConsumerId = s.Ana.Id, EntryDate = new DateOnly(2026, 12, 10), Kind = LedgerEntryKind.Payment, Description = "Payment", Credit = 50m });
        await s.L.Db.SaveChangesAsync();
        var bills = (await s.L.BillRuns.GetBillsAsync(run.Id, new BillQuery(), default)).Items;

        var paid = () => s.L.BillRuns.RemoveBillAsync(bills.Single(b => b.ConsumerName == "Ana").Id, new RemoveRunRequest("Wrong"), default);
        await paid.Should().ThrowAsync<RuleException>().WithMessage("Bill B-00000001 can't be removed: a payment*");
        await s.L.Periods.SetLockedAsync(s.Dec.Id, true, default);
        var locked = () => s.L.BillRuns.RemoveBillAsync(bills.Single(b => b.ConsumerName == "Ben").Id, new RemoveRunRequest("Wrong"), default);
        await locked.Should().ThrowAsync<RuleException>().WithMessage("*is locked*");
        (await s.L.Db.Bills.CountAsync()).Should().Be(2);
    }
}
