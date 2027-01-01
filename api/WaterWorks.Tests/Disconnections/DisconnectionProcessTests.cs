using System.Text;
using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Cashiering;
using WaterWorks.Core.Common;
using WaterWorks.Core.Disconnections;
using WaterWorks.Core.Documents;
using WaterWorks.Core.Periods;
using WaterWorks.Core.Readings;
using WaterWorks.Core.Registry;
using WaterWorks.Core.Surcharges;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Disconnections;

/// <summary>
/// The whole process around the cut. Today is 2026-12-18. Ana's last bill stopped at 121 and is unpaid (378.00, due 20
/// November, may be cut from 29 November). The rate: 150.00 for the first 10 m³, then 18.00 for every m³.
/// </summary>
public class DisconnectionProcessTests
{
    private static readonly DateOnly Today = new(2026, 12, 18);

    internal static async Task<OrderDto> ApprovedAsync(DisconnectionTests.Ctx c, DisconnectionReason reason = DisconnectionReason.UnpaidBills, string? notes = null)
    {
        var order = await c.L.Disconnections.CreateForConsumerAsync(c.Ana.Id, new ConsumerOrderRequest(reason, notes), default);
        var (id, name) = (c.L.User.UserId, c.L.User.Name);
        (c.L.User.UserId, c.L.User.Name) = (Guid.Parse("aaaaaaaa-2222-2222-2222-222222222222"), "manager@example.com");
        try { return await c.L.Disconnections.ApproveAsync(order.Id, default); }
        finally { (c.L.User.UserId, c.L.User.Name) = (id, name); }
    }

    private static async Task<PaymentDto> PayAsync(DisconnectionTests.Ctx c, decimal amount)
    {
        if (await c.L.Cashiering.GetMySessionAsync(default) is null) await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        return await c.L.Cashiering.ReceiveAsync(new ReceivePaymentRequest(c.Ana.Id, c.Cash.Id, amount, null, null, null, Guid.NewGuid().ToString()), default);
    }

    private static Task<OrderDto> CutAsync(DisconnectionTests.Ctx c, Guid id, decimal reading) => c.L.Disconnections.DisconnectAsync(id, new DisconnectRequest(null, reading), default);

    private static async Task<PeriodDetail> DecemberAsync(DisconnectionTests.Ctx c)
    {
        var period = await c.L.Periods.CreateAsync(2026, 12, default);
        await c.L.Periods.SaveScheduleAsync(period.Id, new ScheduleRequest(c.Route.ZoneId, "Juan", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 5),
            new DateOnly(2026, 12, 8), new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 25), new DateOnly(2026, 12, 28)), default);
        return period;
    }

    private static async Task<CaptureOutcome> ReadAsync(DisconnectionTests.Ctx c, Guid periodId, decimal value)
    {
        var read = (await c.L.Readings.CaptureAsync(new CaptureRequest(periodId, [new CaptureEntry(c.Ana.Id, value, null, null, null, null)]), default)).Single();
        if (read.ReadingId is { } id) await c.L.Readings.ApproveAsync([id], default);
        return read;
    }

    // ── The last charge ────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(121, 0, 0)]
    [InlineData(126, 5, 150)]    // the minimum charge
    [InlineData(142.5, 21.5, 387)]
    public async Task TheWaterUsedSinceTheLastBill_IsChargedAtTheCut_AsThePreviewSaid(decimal reading, decimal usage, decimal amount)
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var order = await ApprovedAsync(c);

        var preview = await c.L.Disconnections.PreviewFinalChargeAsync(order.Id, null, reading, default);
        var done = await CutAsync(c, order.Id, reading);

        (preview.BilledUpTo, preview.Usage, preview.Amount, preview.BalanceAfter).Should().Be((121m, usage, amount, 378m + amount));
        (done.FinalUsage, done.FinalCharge, done.Balance).Should().Be((usage, amount, 378m + amount));
        var entries = await c.L.Db.LedgerEntries.Where(e => e.Reference == order.OrderNumber).ToListAsync();
        entries.Sum(e => e.Debit).Should().Be(amount);
        entries.Should().HaveCount(amount == 0 ? 0 : 1);
    }

    [Fact]
    public async Task TheLastCharge_HasVat_ButNoMonthlyAddOn_AndAnExemptConsumerPaysNoVat()
    {
        foreach (var exempt in new[] { false, true })
        {
            var c = await DisconnectionTests.SetUpAsync(await Location.CreateAsync(vat: true));
            await using var _ = c.L;
            await new SurchargeService(c.L.Uow).SaveAsync(null, new SurchargeRequest("Garbage", 50m, null, true), default);
            (await c.L.Db.Consumers.SingleAsync(x => x.Id == c.Ana.Id)).VatExempt = exempt;
            await c.L.Db.SaveChangesAsync();
            var order = await ApprovedAsync(c);

            var preview = await c.L.Disconnections.PreviewFinalChargeAsync(order.Id, null, 141m, default); // 20 m³ = 360.00

            preview.Amount.Should().Be(exempt ? 360m : 403.20m);
            preview.Lines.Should().NotContain(l => l.Description.Contains("Garbage"));
        }
    }

    [Fact]
    public async Task TheLastCharge_HasTheConsumersDiscount()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var type = new DiscountType { Id = Guid.NewGuid(), Code = "T5", Name = "Test discount", Method = DiscountMethod.Percent, Value = 5m, IsActive = true };
        c.L.Db.DiscountTypes.Add(type);
        c.L.Db.DiscountEnrollments.Add(new DiscountEnrollment { ConsumerId = c.Ana.Id, DiscountTypeId = type.Id, EnrollmentState = EnrollmentStatus.Approved,
            ValidFrom = new DateOnly(2026, 1, 1), ValidTo = new DateOnly(2027, 1, 1), RequestedBy = "x" });
        await c.L.Db.SaveChangesAsync();
        var order = await ApprovedAsync(c);

        (await c.L.Disconnections.PreviewFinalChargeAsync(order.Id, null, 141m, default)).Amount.Should().Be(342m);
    }

    [Fact]
    public async Task AReadingNotBilledYet_IsCoveredByTheLastCharge_AndTheNextBillStartsFromTheCut()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var december = await DecemberAsync(c);
        await ReadAsync(c, december.Id, 130m);
        var run = await c.L.BillRuns.GenerateAsync(new GenerateRequest(december.Id, BillRunScope.Location, null), default);
        run.Drafts.Should().Be(1);
        var order = await ApprovedAsync(c);

        var below = () => CutAsync(c, order.Id, 129m);
        await below.Should().ThrowAsync<RuleException>().WithMessage("*below the last one, 130*");
        var done = await CutAsync(c, order.Id, 133m);

        (done.FinalUsage, done.FinalCharge).Should().Be((12m, 216m), "121 to 133, the unbilled December reading included");
        (await c.L.Db.Bills.CountAsync(b => b.BillState == BillStatus.Draft)).Should().Be(0);
        (await c.L.Db.Readings.AsNoTracking().SingleAsync(r => r.BillingPeriodId == december.Id)).Should()
            .Match<Reading>(r => r.ReadingState == ReadingStatus.Rejected && r.RejectionReason!.Contains(order.OrderNumber));

        // Reconnected in the same month and read again: only what was used after the cut is billed.
        await c.L.Disconnections.RequestReconnectionAsync(order.Id, default);
        await PayAsync(c, 594m);
        await c.L.Disconnections.ReconnectAsync(order.Id, new ReconnectRequest(null), default);
        var again = await ReadAsync(c, december.Id, 145m);
        (again.PreviousReading, again.Consumption).Should().Be((133m, 12m));
        await c.L.BillRuns.GenerateAsync(new GenerateRequest(december.Id, BillRunScope.Location, null), default);
        (await c.L.Db.Bills.AsNoTracking().SingleAsync(b => b.BillingPeriodId == december.Id)).Should().Match<Bill>(b => b.PreviousReading == 133m && b.CurrentCharges == 216m);
    }

    [Fact]
    public async Task AMeterThatCantBeRead_NeedsAReason_AndItsUsageGoesOnTheNextBill()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var december = await DecemberAsync(c);
        await ReadAsync(c, december.Id, 130m);
        var order = await ApprovedAsync(c);

        var silent = () => c.L.Disconnections.DisconnectAsync(order.Id, new DisconnectRequest(null, null), default);
        await silent.Should().ThrowAsync<RuleException>().WithMessage("Enter the meter reading, or say why*");
        var done = await c.L.Disconnections.DisconnectAsync(order.Id, new DisconnectRequest(null, null, "Under water"), default);

        (done.UnreadableReason, done.FinalCharge, done.Balance).Should().Be(("Under water", 0m, 378m));
        await c.L.Disconnections.RequestReconnectionAsync(order.Id, default);
        await PayAsync(c, 378m);
        await c.L.Disconnections.ReconnectAsync(order.Id, new ReconnectRequest(null), default);
        (await ReadAsync(c, december.Id, 145m)).PreviousReading.Should().Be(121m);
    }

    [Fact]
    public async Task AFlatRateConsumer_NeedsNoReading_AndIsChargedNothing()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        (await c.L.Db.Consumers.SingleAsync(x => x.Id == c.Ana.Id)).FlatRateAmount = 200m;
        await c.L.Db.SaveChangesAsync();
        var order = await ApprovedAsync(c);

        (await c.L.Disconnections.DisconnectAsync(order.Id, new DisconnectRequest(null, null), default)).FinalCharge.Should().Be(0m);
    }

    [Fact]
    public async Task ACutInALockedMonth_OrWithoutARate_IsRefused()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var order = await ApprovedAsync(c);
        (await c.L.Db.BillingPeriods.SingleAsync()).IsLocked = true;
        await c.L.Db.SaveChangesAsync();

        var november = () => c.L.Disconnections.DisconnectAsync(order.Id, new DisconnectRequest(new DateOnly(2026, 11, 30), 130m), default);
        await november.Should().ThrowAsync<RuleException>().WithMessage("November 2026 is locked*");

        (await c.L.Db.RateSets.SingleAsync()).IsActive = false;
        await c.L.Db.SaveChangesAsync();
        var unrated = () => CutAsync(c, order.Id, 130m);
        await unrated.Should().ThrowAsync<RuleException>().WithMessage("The last usage can't be charged.*");
    }

    // ── Reasons ────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ARequestOrAViolation_NeedsNoOverdueBill_AndIgnoresTheNoCutDays()
    {
        foreach (var reason in new[] { DisconnectionReason.ConsumerRequest, DisconnectionReason.Violation })
        {
            var c = await DisconnectionTests.SetUpAsync();
            await using var _ = c.L;
            await PayAsync(c, 378m);
            await c.L.Disconnections.SaveRulesAsync(new DisconnectionRulesDto(0, 100m, 0, "Fri"), default); // today is a Friday
            if (reason == DisconnectionReason.Violation)
            {
                var silent = () => c.L.Disconnections.CreateForConsumerAsync(c.Ana.Id, new ConsumerOrderRequest(reason, " "), default);
                await silent.Should().ThrowAsync<RuleException>().WithMessage("*violation*required*");
            }
            var order = await ApprovedAsync(c, reason, "Bypassed the meter");
            var twice = () => c.L.Disconnections.CreateForConsumerAsync(c.Ana.Id, new ConsumerOrderRequest(reason, "again"), default);
            await twice.Should().ThrowAsync<RuleException>().WithMessage($"*already on order {order.OrderNumber}*");

            (await CutAsync(c, order.Id, 126m)).Balance.Should().Be(150m);
            (await c.L.Disconnections.RequestReconnectionAsync(order.Id, default)).Balance.Should().Be(250m);
            await PayAsync(c, 250m);
            (await c.L.Disconnections.ReconnectAsync(order.Id, new ReconnectRequest(null), default)).ConsumerState.Should().Be("Active");
        }
    }

    [Fact]
    public async Task AnApplication_SaysWhyAndWho_AndIsNotCutBeforeTheDayAsked()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var past = () => c.L.Disconnections.CreateForConsumerAsync(c.Ana.Id, new ConsumerOrderRequest(DisconnectionReason.ConsumerRequest, null, "Moving out", WantedOn: Today.AddDays(-1)), default);
        await past.Should().ThrowAsync<RuleException>().WithMessage("*can't be in the past*");

        var made = await c.L.Disconnections.CreateForConsumerAsync(c.Ana.Id,
            new ConsumerOrderRequest(DisconnectionReason.ConsumerRequest, "Gate key next door", "Moving out", "Ben, her son", Today.AddDays(5)), default);
        (made.Status, made.Reason, made.AppliedBy, made.WantedOn).Should().Be(("Pending", "Consumer's request: Moving out", "Ben, her son", Today.AddDays(5)));

        (c.L.User.UserId, c.L.User.Name) = (Guid.Parse("aaaaaaaa-2222-2222-2222-222222222222"), "manager@example.com");
        (await c.L.Disconnections.GetApplicationFormAsync(made.Id, default)).ApprovedBy.Should().BeNull();
        await c.L.Disconnections.ApproveAsync(made.Id, default);
        var form = await c.L.Disconnections.GetApplicationFormAsync(made.Id, default);
        (form.OrderNumber, form.Reason, form.AppliedBy, form.WantedOn, form.ApprovedBy).Should()
            .Be((made.OrderNumber, "Moving out", "Ben, her son", Today.AddDays(5), "manager@example.com"));
        form.Balance.Should().Be(made.Balance);
        form.MeterNo.Should().NotBeNullOrEmpty();
        (await c.L.Disconnections.GetCrewSheetAsync(default)).Single().Reason.Should().Be("Consumer's request: Moving out, not before Dec 23, 2026");
        var early = () => CutAsync(c, made.Id, 126m);
        await early.Should().ThrowAsync<RuleException>().WithMessage("*until December 23, 2026*");

        c.L.Time.Advance(TimeSpan.FromDays(5));
        (await CutAsync(c, made.Id, 126m)).Status.Should().Be("Disconnected");
    }

    [Fact]
    public async Task OnlyAConsumersRequest_HasAnApplicationForm()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var order = await c.L.Disconnections.CreateForConsumerAsync(c.Ana.Id, new ConsumerOrderRequest(DisconnectionReason.Violation, "Bypass pipe"), default);
        var act = () => c.L.Disconnections.GetApplicationFormAsync(order.Id, default);
        await act.Should().ThrowAsync<RuleException>().WithMessage("*own request*");
    }

    [Fact]
    public async Task AnOrderForUnpaidBills_StillNeedsAnOverdueBill()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        await PayAsync(c, 378m);
        foreach (var reason in new[] { DisconnectionReason.UnpaidBills, DisconnectionReason.AlreadyDisconnected })
        {
            var act = () => c.L.Disconnections.CreateForConsumerAsync(c.Ana.Id, new ConsumerOrderRequest(reason, null), default);
            await act.Should().ThrowAsync<RuleException>();
        }
    }

    // ── Visits, cancelling, undo ───────────────────────────────────────────────────────────────────

    [Fact]
    public async Task AVisitWithoutACut_IsKept_AndTheOrderStaysOpen()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var order = await ApprovedAsync(c);

        var other = () => c.L.Disconnections.RecordVisitAsync(order.Id, new VisitRequest(null, VisitResult.Other, null), default);
        await other.Should().ThrowAsync<RuleException>();
        var after = await c.L.Disconnections.RecordVisitAsync(order.Id, new VisitRequest(null, VisitResult.NobodyHome, "Gate locked"), default);

        after.Status.Should().Be("Approved");
        after.Visits.Should().ContainSingle().Which.Should().Match<VisitDto>(v => v.On == Today && v.Result == "NobodyHome" && v.Note == "Gate locked");
        await CutAsync(c, order.Id, 126m);
        var late = () => c.L.Disconnections.RecordVisitAsync(order.Id, new VisitRequest(null, VisitResult.NoAccess, null), default);
        await late.Should().ThrowAsync<RuleException>();
    }

    [Fact]
    public async Task OncePaid_AnyoneWhoMakesOrdersMayCancel()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var order = await ApprovedAsync(c);
        order.OverdueNow.Should().Be(378m);
        await PayAsync(c, 378m);
        c.L.User.UserId = Guid.NewGuid();

        (await c.L.Disconnections.GetAsync(order.Id, default)).OverdueNow.Should().Be(0m);
        (await c.L.Disconnections.CancelAsync(order.Id, default)).Status.Should().Be("Cancelled");
    }

    [Fact]
    public async Task UndoingARequest_CancelsItsFee_UnlessItWasPaid()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        await c.L.Disconnections.SaveRulesAsync(new DisconnectionRulesDto(0, 100m), default);
        var order = await ApprovedAsync(c);
        await CutAsync(c, order.Id, 121m);
        await c.L.Disconnections.RequestReconnectionAsync(order.Id, default);

        var undone = await c.L.Disconnections.UndoReconnectionRequestAsync(order.Id, default);
        (undone.Status, undone.ReconnectionFee, undone.Balance, undone.ReconnectionRequestedBy).Should().Be(("Disconnected", 0m, 378m, null));

        (await c.L.Disconnections.RequestReconnectionAsync(order.Id, default)).Balance.Should().Be(478m);
        var payment = await PayAsync(c, 478m);
        var paid = () => c.L.Disconnections.UndoReconnectionRequestAsync(order.Id, default);
        await paid.Should().ThrowAsync<RuleException>().WithMessage("*fee was already paid*");
        await c.L.Cashiering.ReverseAsync(payment.Id, new ReversePaymentRequest("Wrong account"), default);
        (await c.L.Disconnections.UndoReconnectionRequestAsync(order.Id, default)).Balance.Should().Be(378m);
    }

    // ── Cut before Water Works, and closed accounts ────────────────────────────────────────────────

    [Fact]
    public async Task AConsumerCutBeforeWaterWorks_CanBeReconnected()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var active = () => c.L.Disconnections.RequestReconnectionForConsumerAsync(c.Ana.Id, default);
        await active.Should().ThrowAsync<RuleException>().WithMessage("Only a disconnected consumer*");
        (await c.L.Db.Consumers.SingleAsync(x => x.Id == c.Ana.Id)).ConsumerState = ConsumerStatus.Disconnected;
        await c.L.Db.SaveChangesAsync();

        var order = await c.L.Disconnections.RequestReconnectionForConsumerAsync(c.Ana.Id, default);

        (order.Status, order.ReasonKind, order.DisconnectedOn).Should().Be(("Reconnecting", "AlreadyDisconnected", null));
        await active.Should().ThrowAsync<RuleException>().WithMessage("*already on order*");
        await PayAsync(c, 378m);
        (await c.L.Disconnections.ReconnectAsync(order.Id, new ReconnectRequest(null), default)).ConsumerState.Should().Be("Active");
    }

    [Fact]
    public async Task AClosedAccount_IsNotMadeActiveByAnOldOrder()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        var order = await ApprovedAsync(c);
        await CutAsync(c, order.Id, 121m);
        await PayAsync(c, 378m);
        (await c.L.Db.Consumers.SingleAsync(x => x.Id == c.Ana.Id)).ConsumerState = ConsumerStatus.Closed;
        await c.L.Db.SaveChangesAsync();

        var ask = () => c.L.Disconnections.RequestReconnectionAsync(order.Id, default);
        await ask.Should().ThrowAsync<RuleException>().WithMessage("This account is closed*");
    }

    // ── Printing ───────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ANotice_SaysWhatIsUnpaid_AndTheFirstDayServiceMayBeCut()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        await c.L.Disconnections.SaveRulesAsync(new DisconnectionRulesDto(0, 100m, 24, "Wed"), default); // 28 Nov + 24 = 22 Dec, so from 23 Dec, a Wednesday

        var notice = (await c.L.Disconnections.GetNoticesAsync(null, default)).Single();

        (notice.AmountDue, notice.CutFrom).Should().Be((378m, new DateOnly(2026, 12, 24)));
        notice.Bills.Should().ContainSingle().Which.Should().Be(new NoticeBill("B-00000001", "November 2026", new DateOnly(2026, 11, 20), 378m));
        (await c.L.Disconnections.GetCandidatesAsync(default)).Should().BeEmpty("the notice comes before the list");
        await PayAsync(c, 378m);
        (await c.L.Disconnections.GetNoticesAsync([c.Ana.Id], default)).Should().BeEmpty();
    }

    [Fact]
    public async Task TheCrewSheet_ListsApprovedOrders_AndMarksThePaidOnes()
    {
        var c = await DisconnectionTests.SetUpAsync();
        await using var _ = c.L;
        (await c.L.Disconnections.GetCrewSheetAsync(default)).Should().BeEmpty();
        await ApprovedAsync(c);

        (await c.L.Disconnections.GetCrewSheetAsync(default)).Should().ContainSingle().Which.Should().Match<CrewStop>(s => s.MeterNo == "M-1" && s.LastReading == 121m && s.Overdue == 378m && !s.Paid);
        await PayAsync(c, 378m);
        (await c.L.Disconnections.GetCrewSheetAsync(default)).Single().Paid.Should().BeTrue();
    }

    [Fact]
    public void ThePrintouts_Render()
    {
        var options = new BillDocumentOptions("Sample Water District", "Poblacion, Sample City", "Questions? Visit the office, Monday to Friday, 8 to 5.");
        NoticeDto Notice(DateOnly cut) => new(Guid.NewGuid(), "000001", "Ana Reyes", "Purok 1, Poblacion", "Route A",
            [new NoticeBill("B-00000001", "October 2026", new DateOnly(2026, 10, 20), 412.5m), new NoticeBill("B-00000014", "November 2026", new DateOnly(2026, 11, 20), 378m)], 790.5m, 790.5m, cut);
        CrewStop Stop(int i, string route, bool paid = false, decimal? overdue = 790.5m, string reason = "Unpaid bills", string? notes = null) =>
            new($"WO-{i:000000}", $"{i:000000}", $"Consumer {i}", $"Purok {i}, Poblacion", "0917 000 0000", "Zone 1", route, $"M-{i}", 121.5m + i, reason, paid ? 0m : overdue, paid, notes);

        var notices = DisconnectionNoticePdf.Render([Notice(new DateOnly(2026, 12, 24)), Notice(Today)], 150m, Today, options);
        var stops = Enumerable.Range(1, 14).Select(i => Stop(i, i < 9 ? "Route A" : "Route B", paid: i == 3)).Append(Stop(15, "Route B", overdue: null, reason: "Violation", notes: "Bypass pipe beside the meter")).ToList();
        var sheet = CrewSheetPdf.Render(stops, Today, options);

        var application = DisconnectionApplicationPdf.Render(new ApplicationForm("WO-000016", Today, "Ana Reyes", "000001", "Purok 1, Poblacion", "0917 000 0000", "M-1", "Moving out",
            Today.AddDays(5), "Ben Reyes, her son", 790.5m, "clerk@example.com", null), 150m, Today, options);
        var blank = DisconnectionApplicationPdf.Render(null, 150m, Today, options);
        // The longest text each field takes still fits on one page.
        var longest = DisconnectionApplicationPdf.Render(new ApplicationForm("WO-000017", Today, new string('N', 60), "000002", string.Join(' ', Enumerable.Repeat("Barangay", 25)), "0917 000 0000", "M-2",
            string.Join(' ', Enumerable.Repeat("reason", 21)), null, string.Join(' ', Enumerable.Repeat("name", 40)), 790.5m, "clerk@example.com", "manager@example.com"), 150m, Today, options);

        foreach (var pdf in new[] { notices, sheet, application, blank }) Encoding.ASCII.GetString(pdf, 0, 5).Should().Be("%PDF-");
        if (Environment.GetEnvironmentVariable("WATERWORKS_PDF_DIR") is { } dir)
        {
            File.WriteAllBytes(Path.Combine(dir, "notice.pdf"), notices);
            File.WriteAllBytes(Path.Combine(dir, "crew.pdf"), sheet);
            File.WriteAllBytes(Path.Combine(dir, "application.pdf"), application);
            File.WriteAllBytes(Path.Combine(dir, "application-blank.pdf"), blank);
            File.WriteAllBytes(Path.Combine(dir, "application-longest.pdf"), longest);
        }
        foreach (var pdf in new[] { application, blank, longest }) System.Text.RegularExpressions.Regex.Count(Encoding.Latin1.GetString(pdf), @"/Type\s*/Page\b").Should().Be(1);
    }

    [Fact]
    public async Task AnotherLocation_SeesAndTouchesNothing()
    {
        var database = new TestDatabase();
        await using var a = await Location.CreateAsync(database, Guid.Parse("aaaaaaaa-0000-0000-0000-00000000000a"));
        await using var b = await Location.CreateAsync(database, Guid.Parse("bbbbbbbb-0000-0000-0000-00000000000b"));
        var c = await DisconnectionTests.SetUpAsync(a);
        (await b.Disconnections.GetNoticesAsync(null, default)).Should().BeEmpty();
        var order = await ApprovedAsync(c);

        (await b.Disconnections.GetCrewSheetAsync(default)).Should().BeEmpty();
        Func<Task>[] acts =
        [
            () => b.Disconnections.PreviewFinalChargeAsync(order.Id, null, 130m, default),
            () => b.Disconnections.RecordVisitAsync(order.Id, new VisitRequest(null, VisitResult.Paid, null), default),
            () => b.Disconnections.CreateForConsumerAsync(c.Ana.Id, new ConsumerOrderRequest(DisconnectionReason.ConsumerRequest, null), default),
            () => b.Disconnections.RequestReconnectionForConsumerAsync(c.Ana.Id, default),
        ];
        foreach (var act in acts) await act.Should().ThrowAsync<NotFoundException>();
    }
}
