using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Core.Discounts;
using WaterWorks.Core.Periods;
using WaterWorks.Core.Rates;
using WaterWorks.Core.Readings;
using WaterWorks.Core.Registry;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Discounts;

public class DiscountTests
{
    // Up to 10 m³ a fixed 150.00; above that the whole volume at 18.00 a m³ (21 m³ = 378.00).
    private static readonly TariffTier[] Tiers = [new(10, 0m, 150m), new(null, 18m, 0m)];
    private static readonly DateOnly Today = new(2026, 12, 18);

    private static DiscountInput Senior(decimal? max = 30m) => new("Senior citizen", DiscountMethod.Percent, 5m, max, null);

    private static BillComputation Bill(decimal consumption, params DiscountInput[] discounts) =>
        BillCalculator.Compute(new BillInput(consumption, RateMethod.WholeUsageBracket, Tiers, 0m, discounts));

    // ── The calculation ────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void APercentDiscount_TakesAShareOffTheWaterCharge_AsItsOwnLine()
    {
        var bill = Bill(21m, Senior());

        bill.Lines.Select(l => (l.Kind, l.Amount)).Should().Equal((BillLineKind.Water, 378m), (BillLineKind.Discount, -18.90m));
        bill.Lines[1].Description.Should().Be("Senior citizen (5%)");
        (bill.CurrentCharges, bill.TotalDue).Should().Be((359.10m, 359.10m));
    }

    [Theory]
    [InlineData(30, true)]
    [InlineData(31, false)]
    public void TheConsumptionLimit_IsInclusive(double consumption, bool applies) =>
        Bill((decimal)consumption, Senior(30m)).Lines.Any(l => l.Kind == BillLineKind.Discount).Should().Be(applies);

    [Fact]
    public void ADiscountWithoutALimit_AppliesAtAnyConsumption() =>
        Bill(80m, Senior(null)).Lines.Should().Contain(l => l.Kind == BillLineKind.Discount);

    [Fact]
    public void AFixedDiscount_NeverTakesMoreThanTheCharge()
    {
        var bill = Bill(5m, new DiscountInput("Negotiated", DiscountMethod.Fixed, 500m, null, null));

        bill.Lines.Last().Amount.Should().Be(-150m);
        bill.CurrentCharges.Should().Be(0m);
    }

    [Fact]
    public void SeveralDiscounts_AreTakenOneAfterTheOther_AndStopAtZero()
    {
        var bill = Bill(21m, new DiscountInput("A", DiscountMethod.Percent, 50m, null, null), new DiscountInput("B", DiscountMethod.Percent, 100m, null, null));

        bill.Lines.Where(l => l.Kind == BillLineKind.Discount).Select(l => l.Amount).Should().Equal(-189m, -189m);
        bill.CurrentCharges.Should().Be(0m);
    }

    [Fact]
    public void APercentOfAnOddAmount_RoundsToTheCentAwayFromZero()
    {
        // 150.00 × 0.5% = 0.75; 150.00 × 0.35% = 0.525 → 0.53
        Bill(5m, new DiscountInput("Small", DiscountMethod.Percent, 0.35m, null, null)).Lines.Last().Amount.Should().Be(-0.53m);
    }

    [Fact]
    public void WhatWasOwedBefore_IsNotDiscounted()
    {
        var bill = BillCalculator.Compute(new BillInput(21m, RateMethod.WholeUsageBracket, Tiers, 100m, [Senior()]));

        (bill.CurrentCharges, bill.PreviousBalance, bill.TotalDue).Should().Be((359.10m, 100m, 459.10m));
        bill.Lines.Last().Kind.Should().Be(BillLineKind.PreviousBalance);
    }

    // ── Types ──────────────────────────────────────────────────────────────────────────────────────

    private static DiscountTypeRequest SeniorType(string code = "SENIOR") =>
        new(code, "Senior citizen", DiscountMethod.Percent, 5m, 30m, ["Senior citizen ID", "Proof of residence"], 12, true);

    [Fact]
    public async Task ATypeIsSaved_WithItsRequiredDocuments_AndTheCodeIsUnique()
    {
        await using var l = await Location.CreateAsync();

        var type = await l.Discounts.SaveTypeAsync(null, SeniorType("senior"), default);

        (type.Code, type.Value, type.MaxConsumption).Should().Be(("SENIOR", 5m, 30m));
        type.RequiredDocuments.Should().Equal("Senior citizen ID", "Proof of residence");
        var again = () => l.Discounts.SaveTypeAsync(null, SeniorType("SENIOR"), default);
        await again.Should().ThrowAsync<RuleException>().WithMessage("*already a discount with the code SENIOR*");
        (await l.Discounts.SaveTypeAsync(type.Id, SeniorType() with { Value = 10m }, default)).Value.Should().Be(10m);
    }

    [Theory]
    [InlineData(DiscountMethod.Percent, 0, "percentage")]
    [InlineData(DiscountMethod.Percent, 101, "percentage")]
    [InlineData(DiscountMethod.Fixed, 0, "amount")]
    public async Task ANonsenseValue_IsRefused(DiscountMethod method, double value, string message)
    {
        await using var l = await Location.CreateAsync();

        var act = () => l.Discounts.SaveTypeAsync(null, SeniorType() with { Method = method, Value = (decimal)value }, default);

        await act.Should().ThrowAsync<RuleException>().WithMessage($"*{message}*");
        var months = () => l.Discounts.SaveTypeAsync(null, SeniorType() with { ValidityMonths = 0 }, default);
        await months.Should().ThrowAsync<RuleException>();
    }

    // ── Enrollment ─────────────────────────────────────────────────────────────────────────────────

    private static async Task<(Location L, ConsumerDetail Ana, DiscountTypeDto Senior)> SetUpAsync()
    {
        var l = await Location.CreateAsync();
        var ana = await l.AddConsumerAsync("Ana Reyes", await l.AddRouteAsync());
        return (l, ana, await l.Discounts.SaveTypeAsync(null, SeniorType(), default));
    }

    [Fact]
    public async Task AnEnrollment_NeedsEveryRequiredDocument_BeforeItIsApproved_AndRunsForTheValidityPeriod()
    {
        var (l, ana, senior) = await SetUpAsync();
        await using var _ = l;

        var pending = await l.EnrollByClerkAsync(new EnrollRequest(ana.Id, senior.Id, ["senior citizen id"], null), default);
        (pending.Status, pending.RequestedBy).Should().Be(("Pending", "cashier@example.com"));
        pending.MissingDocuments.Should().Equal("Proof of residence");

        var early = () => l.Discounts.ApproveAsync(pending.Id, new ApproveRequest(null, null), default);
        await early.Should().ThrowAsync<RuleException>().WithMessage("*not on file yet: Proof of residence*");

        await l.Discounts.SetDocumentsAsync(pending.Id, new DocumentsRequest(["Senior citizen ID", "Proof of residence"]), default);
        var approved = await l.Discounts.ApproveAsync(pending.Id, new ApproveRequest(null, null), default);

        (approved.Status, approved.ValidFrom, approved.ValidTo, approved.MissingDocuments.Count).Should().Be(("Approved", Today, new DateOnly(2027, 12, 17), 0));
        (approved.DaysLeft, approved.EndsSoon, approved.DecidedBy).Should().Be((364, false, "cashier@example.com"));
    }

    [Fact]
    public async Task ADiscountCannotBeAskedTwice_WhileOneIsPendingOrInForce()
    {
        var (l, ana, senior) = await SetUpAsync();
        await using var _ = l;
        var first = await l.EnrollByClerkAsync(new EnrollRequest(ana.Id, senior.Id, null, null), default);

        var twice = () => l.EnrollByClerkAsync(new EnrollRequest(ana.Id, senior.Id, null, null), default);
        await twice.Should().ThrowAsync<RuleException>().WithMessage("*already enrolled in, or waiting for*");

        await l.Discounts.RejectAsync(first.Id, new DecisionRequest("ID is not clear"), default);
        (await l.EnrollByClerkAsync(new EnrollRequest(ana.Id, senior.Id, null, null), default)).Status.Should().Be("Pending"); // a rejected one doesn't block
    }

    [Fact]
    public async Task Rejecting_AndRevoking_NeedAReason_AndOnlyFromTheRightState()
    {
        var (l, ana, senior) = await SetUpAsync();
        await using var _ = l;
        var e = await l.EnrollByClerkAsync(new EnrollRequest(ana.Id, senior.Id, ["Senior citizen ID", "Proof of residence"], null), default);

        var noReason = () => l.Discounts.RejectAsync(e.Id, new DecisionRequest(" "), default);
        await noReason.Should().ThrowAsync<RuleException>().WithMessage("The reason is required.");
        var notYet = () => l.Discounts.RevokeAsync(e.Id, new DecisionRequest("x"), default);
        await notYet.Should().ThrowAsync<RuleException>().WithMessage("Only an approved enrollment*");

        await l.Discounts.ApproveAsync(e.Id, new ApproveRequest(null, null), default);
        var late = () => l.Discounts.RejectAsync(e.Id, new DecisionRequest("x"), default);
        await late.Should().ThrowAsync<RuleException>().WithMessage("Only a pending enrollment*");
        var revoked = await l.Discounts.RevokeAsync(e.Id, new DecisionRequest("Moved away"), default);
        (revoked.Status, revoked.DecisionReason).Should().Be(("Revoked", "Moved away"));
        var after = () => l.Discounts.SetDocumentsAsync(e.Id, new DocumentsRequest([]), default);
        await after.Should().ThrowAsync<RuleException>().WithMessage("*closed*");
    }

    [Fact]
    public async Task ARenewal_ExtendsTheDate_NeedsTheDocuments_AndAnExpiredOneStartsAgainFromToday()
    {
        var (l, ana, senior) = await SetUpAsync();
        await using var _ = l;
        var e = await l.EnrollByClerkAsync(new EnrollRequest(ana.Id, senior.Id, ["Senior citizen ID", "Proof of residence"], null), default);
        await l.Discounts.ApproveAsync(e.Id, new ApproveRequest(null, null), default);
        await SetDatesAsync(l, e.Id, Today.AddDays(-400), Today.AddDays(-10));
        var lapsed = await l.Discounts.GetAsync(e.Id, default);
        (lapsed.Status, lapsed.DaysLeft).Should().Be(("Expired", -10));

        await l.Discounts.SetDocumentsAsync(e.Id, new DocumentsRequest(["Senior citizen ID"]), default);
        var missing = () => l.Discounts.RenewAsync(e.Id, new RenewRequest(null), default);
        await missing.Should().ThrowAsync<RuleException>().WithMessage("*not on file yet*");

        await l.Discounts.SetDocumentsAsync(e.Id, new DocumentsRequest(["Senior citizen ID", "Proof of residence"]), default);
        var renewed = await l.Discounts.RenewAsync(e.Id, new RenewRequest(null), default);
        (renewed.Status, renewed.ValidFrom, renewed.ValidTo).Should().Be(("Approved", Today, new DateOnly(2027, 12, 17)));
        var backwards = () => l.Discounts.RenewAsync(e.Id, new RenewRequest(Today), default);
        await backwards.Should().ThrowAsync<RuleException>().WithMessage("*after the current one*");
    }

    [Fact]
    public async Task TheList_FiltersByStatus_AndFindsWhatEndsSoon()
    {
        var (l, ana, senior) = await SetUpAsync();
        await using var _ = l;
        var ben = await l.AddConsumerAsync("Ben Cruz", await l.AddRouteAsync());
        var cora = await l.AddConsumerAsync("Cora Dela Cruz", await l.AddRouteAsync());
        var docs = new[] { "Senior citizen ID", "Proof of residence" };
        var a = await l.EnrollByClerkAsync(new EnrollRequest(ana.Id, senior.Id, docs, null), default);
        var b = await l.EnrollByClerkAsync(new EnrollRequest(ben.Id, senior.Id, docs, null), default);
        await l.EnrollByClerkAsync(new EnrollRequest(cora.Id, senior.Id, docs, null), default);
        await l.Discounts.ApproveAsync(a.Id, new ApproveRequest(Today, Today.AddDays(10)), default);
        await l.Discounts.ApproveAsync(b.Id, new ApproveRequest(Today.AddDays(-30), Today.AddDays(200)), default);

        (await l.Discounts.SearchAsync(new EnrollmentQuery(Status: "Pending"), default)).Items.Select(x => x.ConsumerName).Should().Equal("Cora Dela Cruz");
        (await l.Discounts.SearchAsync(new EnrollmentQuery(Status: "Approved"), default)).Total.Should().Be(2);
        (await l.Discounts.SearchAsync(new EnrollmentQuery(EndingSoon: true), default)).Items.Single().ConsumerName.Should().Be("Ana Reyes");
        (await l.Discounts.SearchAsync(new EnrollmentQuery(Search: "Cruz"), default)).Total.Should().Be(2);
        (await l.Discounts.SearchAsync(new EnrollmentQuery(ConsumerId: ben.Id), default)).Items.Single().Status.Should().Be("Approved");
    }

    [Fact]
    public async Task AnotherLocation_SeesNeitherTheTypesNorTheEnrollments()
    {
        var database = new TestDatabase();
        await using var a = await Location.CreateAsync(database, Guid.Parse("aaaaaaaa-0000-0000-0000-00000000000a"));
        await using var b = await Location.CreateAsync(database, Guid.Parse("bbbbbbbb-0000-0000-0000-00000000000b"));
        var ana = await a.AddConsumerAsync("Ana", await a.AddRouteAsync());
        var type = await a.Discounts.SaveTypeAsync(null, SeniorType(), default);
        var e = await a.EnrollByClerkAsync(new EnrollRequest(ana.Id, type.Id, null, null), default);

        (await b.Discounts.GetTypesAsync(default)).Should().BeEmpty();
        (await b.Discounts.SearchAsync(new EnrollmentQuery(), default)).Total.Should().Be(0);
        var read = () => b.Discounts.GetAsync(e.Id, default);
        await read.Should().ThrowAsync<NotFoundException>();
        var enroll = () => b.Discounts.EnrollAsync(new EnrollRequest(ana.Id, type.Id, null, null), default);
        await enroll.Should().ThrowAsync<RuleException>();
    }

    // ── In the bill run ────────────────────────────────────────────────────────────────────────────

    /// <summary>Ana reads 21 m³ in December 2026 on the 18.00 tariff. Returns the location, Ana and the run's period.</summary>
    private static async Task<(Location L, ConsumerDetail Ana, Guid PeriodId)> ReadyToBillAsync(decimal reading = 121m)
    {
        var l = await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var ana = await l.AddConsumerAsync("Ana Reyes", route);
        var meter = await l.Meters.SaveAsync(null, new MeterRequest("M-1", null, "1/2", null), default);
        await l.Meters.AssignAsync(ana.Id, new AssignMeterRequest(meter.Id, new DateOnly(2026, 1, 1), 100m), default);
        var residential = (await l.ResidentialAsync()).Id;
        await l.Rates.SaveAsync(null, new RateSetRequest("2026", RateMethod.WholeUsageBracket, RateScope.Location, null, new DateOnly(2026, 1, 1), null, true,
            [new RateTierRequest(residential, null, 10m, 0m, 150m), new RateTierRequest(residential, null, null, 18m, 0m)]), default);
        var period = await l.Periods.CreateAsync(2026, 12, default);
        await l.Periods.SaveScheduleAsync(period.Id, new ScheduleRequest(route.ZoneId, "Juan", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 5),
            new DateOnly(2026, 12, 8), new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 25), new DateOnly(2026, 12, 28)), default);
        var outcome = (await l.Readings.CaptureAsync(new CaptureRequest(period.Id, [new CaptureEntry(ana.Id, reading, null, null, null, null)]), default)).Single();
        await l.Readings.ApproveAsync([outcome.ReadingId!.Value], default);
        return (l, ana, period.Id);
    }

    /// <summary>Sets an enrollment's dates directly: a lapsed one can't be approved, it has to get there by time passing.</summary>
    private static async Task SetDatesAsync(Location l, Guid id, DateOnly from, DateOnly to)
    {
        var e = await l.Db.DiscountEnrollments.SingleAsync(x => x.Id == id);
        e.ValidFrom = from; e.ValidTo = to;
        await l.Db.SaveChangesAsync();
    }

    private static async Task EnrollAsync(Location l, Guid consumerId, DateOnly from, DateOnly to)
    {
        var type = await l.Discounts.SaveTypeAsync(null, SeniorType(), default);
        var e = await l.EnrollByClerkAsync(new EnrollRequest(consumerId, type.Id, ["Senior citizen ID", "Proof of residence"], null), default);
        await l.Discounts.ApproveAsync(e.Id, new ApproveRequest(Today, Today.AddYears(1)), default);
        await SetDatesAsync(l, e.Id, from, to);
    }

    [Fact]
    public async Task ABillShowsTheDiscount_WhileTheEnrollmentCoversTheBillDate()
    {
        var (l, ana, periodId) = await ReadyToBillAsync();
        await using var _ = l;
        await EnrollAsync(l, ana.Id, new DateOnly(2026, 1, 1), new DateOnly(2027, 6, 30));

        var run = await l.BillRuns.GenerateAsync(new GenerateRequest(periodId, BillRunScope.Location, null), default);
        var bill = await l.BillRuns.GetBillAsync((await l.BillRuns.GetBillsAsync(run.Id, new BillQuery(), default)).Items.Single().Id, default);

        (run.TotalCharges, bill.CurrentCharges).Should().Be((359.10m, 359.10m));
        bill.Lines.Select(x => (x.Kind, x.Amount)).Should().Equal((BillLineKind.Water, 378m), (BillLineKind.Discount, -18.90m));
        await l.BillRuns.PostAsync(run.Id, default);
        (await l.Consumers.GetAsync(ana.Id, true, default)).Balance.Should().Be(359.10m, "the ledger is charged what the bill says");
    }

    [Theory]
    [InlineData("2026-12-09", "2027-06-30")] // starts after the bill date
    [InlineData("2026-01-01", "2026-12-07")] // ended before the bill date
    public async Task ADiscountOutsideItsDates_IsNotApplied(string from, string to)
    {
        var (l, ana, periodId) = await ReadyToBillAsync();
        await using var _ = l;
        await EnrollAsync(l, ana.Id, DateOnly.Parse(from), DateOnly.Parse(to));

        (await l.BillRuns.GenerateAsync(new GenerateRequest(periodId, BillRunScope.Location, null), default)).TotalCharges.Should().Be(378m);
    }

    [Fact]
    public async Task ARevokedOrPendingDiscount_IsNotApplied_AndAConsumerOverTheLimitDoesNotGetIt()
    {
        var (l, ana, periodId) = await ReadyToBillAsync(reading: 141m); // 41 m³ is over the 30 m³ limit
        await using var _ = l;
        await EnrollAsync(l, ana.Id, new DateOnly(2026, 1, 1), new DateOnly(2027, 6, 30));

        (await l.BillRuns.GenerateAsync(new GenerateRequest(periodId, BillRunScope.Location, null), default)).TotalCharges.Should().Be(738m);

        var (l2, ana2, period2) = await ReadyToBillAsync();
        await using var _2 = l2;
        var type = await l2.Discounts.SaveTypeAsync(null, SeniorType(), default);
        await l2.Discounts.EnrollAsync(new EnrollRequest(ana2.Id, type.Id, null, null), default); // never approved
        (await l2.BillRuns.GenerateAsync(new GenerateRequest(period2, BillRunScope.Location, null), default)).TotalCharges.Should().Be(378m);
    }

    [Fact]
    public async Task ADiscountThatEndsSoon_IsWarnedOnTheProofList()
    {
        var (l, ana, periodId) = await ReadyToBillAsync();
        await using var _ = l;
        await EnrollAsync(l, ana.Id, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 20));

        var run = await l.BillRuns.GenerateAsync(new GenerateRequest(periodId, BillRunScope.Location, null), default);

        (await l.BillRuns.GetBillsAsync(run.Id, new BillQuery(), default)).Items.Single().Warnings.Should().Contain("Discount ends soon");
    }

    [Fact]
    public async Task RevokingAfterTheProofList_MakesThePostAskForNewBills()
    {
        var (l, ana, periodId) = await ReadyToBillAsync();
        await using var _ = l;
        await EnrollAsync(l, ana.Id, new DateOnly(2026, 1, 1), new DateOnly(2027, 6, 30));
        var run = await l.BillRuns.GenerateAsync(new GenerateRequest(periodId, BillRunScope.Location, null), default);
        var enrollment = (await l.Discounts.SearchAsync(new EnrollmentQuery(), default)).Items.Single();
        await l.Discounts.RevokeAsync(enrollment.Id, new DecisionRequest("Moved away"), default);

        var post = () => l.BillRuns.PostAsync(run.Id, default);

        await post.Should().ThrowAsync<RuleException>().WithMessage("*out of date*");
        (await l.BillRuns.GenerateAsync(new GenerateRequest(periodId, BillRunScope.Location, null), default)).TotalCharges.Should().Be(378m);
        await l.BillRuns.PostAsync(run.Id, default);
    }

    // ── Waived surcharges and charges set for one consumer, through a whole bill run ───────────────

    [Fact]
    public async Task ADiscountThatWaivesASurcharge_LeavesItOffTheBill_AndTheLedgerIsChargedWhatTheBillSays()
    {
        var (l, ana, periodId) = await ReadyToBillAsync();
        await using var _ = l;
        var fee = await new WaterWorks.Core.Surcharges.SurchargeService(l.Uow).SaveAsync(null, new WaterWorks.Core.Surcharges.SurchargeRequest("Environmental fee", 12m, null, true, SurchargeMethod.Percent), default);
        var type = await l.Discounts.SaveTypeAsync(null, SeniorType() with { WaivedSurchargeIds = [fee.Id] }, default);
        var e = await l.EnrollByClerkAsync(new EnrollRequest(ana.Id, type.Id, ["Senior citizen ID", "Proof of residence"], null), default);
        await l.Discounts.ApproveAsync(e.Id, new ApproveRequest(new DateOnly(2026, 1, 1), new DateOnly(2027, 6, 30)), default);

        var run = await l.BillRuns.GenerateAsync(new GenerateRequest(periodId, BillRunScope.Location, null), default);
        var bill = await l.BillRuns.GetBillAsync((await l.BillRuns.GetBillsAsync(run.Id, new BillQuery(), default)).Items.Single().Id, default);

        bill.Lines.Select(x => (x.Kind, x.Amount)).Should().Equal((BillLineKind.Water, 378m), (BillLineKind.Discount, -18.90m));
        await l.BillRuns.PostAsync(run.Id, default);
        (await l.Consumers.GetAsync(ana.Id, true, default)).Balance.Should().Be(359.10m);
    }

    [Fact]
    public async Task ADiscountThatWaivesNothing_LeavesTheSurchargeOnTheBill()
    {
        var (l, ana, periodId) = await ReadyToBillAsync();
        await using var _ = l;
        await new WaterWorks.Core.Surcharges.SurchargeService(l.Uow).SaveAsync(null, new WaterWorks.Core.Surcharges.SurchargeRequest("Environmental fee", 12m, null, true, SurchargeMethod.Percent), default);
        await EnrollAsync(l, ana.Id, new DateOnly(2026, 1, 1), new DateOnly(2027, 6, 30));

        var run = await l.BillRuns.GenerateAsync(new GenerateRequest(periodId, BillRunScope.Location, null), default);

        run.TotalCharges.Should().Be(378m - 18.90m + 45.36m);
    }

    [Fact]
    public async Task ADiscountAndAnInstallment_FromTheMigrationFiles_AreOnTheFirstBill()
    {
        var (l, ana, periodId) = await ReadyToBillAsync();
        await using var _ = l;
        await l.Discounts.SaveTypeAsync(null, SeniorType(), default);
        Task Load(string kind, Dictionary<string, string?> row) => l.Masters.CommitAsync(kind, new WaterWorks.Core.Import.MasterImportRequest(kind, "f.xlsx", false, [new(2, row)]), default);
        await Load(ImportKinds.ConsumerDiscounts, new() { ["Account no."] = ana.AccountNo, ["Discount"] = "Senior citizen", ["Documents"] = "All", ["Valid from"] = "2026-01-15", ["Valid until"] = "2027-01-14" });
        await Load(ImportKinds.ConsumerInstallments, new() { ["Account no."] = ana.AccountNo, ["What it is for"] = "Connection fee", ["Amount per bill"] = "100", ["Bills left"] = "4", ["Start date"] = "2026-12-01" });

        var run = await l.BillRuns.GenerateAsync(new GenerateRequest(periodId, BillRunScope.Location, null), default);
        var bill = await l.BillRuns.GetBillAsync((await l.BillRuns.GetBillsAsync(run.Id, new BillQuery(), default)).Items.Single().Id, default);

        bill.CurrentCharges.Should().Be(378m - 18.90m + 100m);
        bill.Lines.Single(x => x.Kind == BillLineKind.ConsumerCharge).Description.Should().Be("Connection fee (1 of 4)");
    }

    [Fact]
    public async Task AnInstallment_IsOnTheBill_CountedFromPostedBills_AndNotDoubledByMakingTheBillsAgain()
    {
        var (l, ana, periodId) = await ReadyToBillAsync();
        await using var _ = l;
        var charges = new WaterWorks.Core.ConsumerCharges.ConsumerChargeService(l.Uow);
        await charges.SaveAsync(null, new WaterWorks.Core.ConsumerCharges.ConsumerChargeRequest(ana.Id, "Installment", 100m, 3, new DateOnly(2026, 12, 1)), default);

        var first = await l.BillRuns.GenerateAsync(new GenerateRequest(periodId, BillRunScope.Location, null), default);
        var again = await l.BillRuns.GenerateAsync(new GenerateRequest(periodId, BillRunScope.Location, null), default);
        var bill = await l.BillRuns.GetBillAsync((await l.BillRuns.GetBillsAsync(again.Id, new BillQuery(), default)).Items.Single().Id, default);

        again.Id.Should().Be(first.Id);
        bill.Lines.Single(x => x.Kind == BillLineKind.ConsumerCharge).Description.Should().Be("Installment (1 of 3)");
        again.TotalCharges.Should().Be(478m);
        (await charges.ListAsync(ana.Id, default)).Single().Billed.Should().Be(0, "a draft does not count");

        await l.BillRuns.PostAsync(again.Id, default);

        (await charges.ListAsync(ana.Id, default)).Single().Billed.Should().Be(1);
        (await l.Consumers.GetAsync(ana.Id, true, default)).Balance.Should().Be(478m);
        var changed = () => charges.SaveAsync((charges.ListAsync(ana.Id, default).Result).Single().Id, new WaterWorks.Core.ConsumerCharges.ConsumerChargeRequest(ana.Id, "Installment", 120m, 3, new DateOnly(2026, 12, 1)), default);
        await changed.Should().ThrowAsync<RuleException>().WithMessage("*already carried*");
    }
}
