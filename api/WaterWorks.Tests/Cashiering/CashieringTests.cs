using Microsoft.EntityFrameworkCore;
using System.Text;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Cashiering;
using WaterWorks.Core.Common;
using WaterWorks.Core.Documents;
using WaterWorks.Core.Periods;
using WaterWorks.Core.Rates;
using WaterWorks.Core.Readings;
using WaterWorks.Core.Registry;
using WaterWorks.Domain.Entities;
using WaterWorks.Domain.Setup;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.Cashiering;

public class CashieringTests
{
    // The test clock is 2026-12-18 (08:00 UTC, 16:00 in Manila).
    private static readonly DateOnly Today = new(2026, 12, 18);

    internal sealed record Counter(Location L, ConsumerDetail Ana, ChannelDto Cash, ChannelDto Check);

    /// <summary>
    /// Ana owes 478.00: an opening balance of 100.00 from October, and the December bill of 378.00 (21 m³), posted.
    /// </summary>
    internal static async Task<Counter> SetUpAsync(Location? existing = null)
    {
        var l = existing ?? await Location.CreateAsync();
        var route = await l.AddRouteAsync();
        var ana = await l.AddConsumerAsync("Ana Reyes", route);
        var meter = await l.Meters.SaveAsync(null, new MeterRequest("M-1", null, "1/2", null), default);
        await l.Meters.AssignAsync(ana.Id, new AssignMeterRequest(meter.Id, new DateOnly(2026, 1, 1), 100m), default);
        await l.Consumers.AddOpeningBalanceAsync(ana.Id, new OpeningBalanceRequest(new DateOnly(2026, 10, 31), 100m, "Opening balance"), default);
        var residential = (await l.ResidentialAsync()).Id;
        await l.Rates.SaveAsync(null, new RateSetRequest("2026", RateMethod.WholeUsageBracket, RateScope.Location, null, new DateOnly(2026, 1, 1), null, true,
            [new RateTierRequest(residential, null, 10m, 0m, 150m), new RateTierRequest(residential, null, null, 18m, 0m)]), default);
        var period = await l.Periods.CreateAsync(2026, 12, default);
        await l.Periods.SaveScheduleAsync(period.Id, new ScheduleRequest(route.ZoneId, "Juan", new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 5),
            new DateOnly(2026, 12, 8), new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 25), new DateOnly(2026, 12, 28)), default);
        var reading = (await l.Readings.CaptureAsync(new CaptureRequest(period.Id, [new CaptureEntry(ana.Id, 121m, null, null, null, null)]), default)).Single();
        await l.Readings.ApproveAsync([reading.ReadingId!.Value], default);
        var run = await l.BillRuns.GenerateAsync(new GenerateRequest(period.Id, BillRunScope.Location, null), default);
        await l.BillRuns.PostAsync(run.Id, default);

        var channels = await l.Cashiering.GetChannelsAsync(default);
        return new Counter(l, ana, channels.Single(c => c.Code == "CASH"), channels.Single(c => c.Code == "CHECK"));
    }

    private static ReceivePaymentRequest Pay(Counter c, decimal amount, string? key = null, ChannelDto? channel = null, string? reference = null, DateOnly? date = null) =>
        new(c.Ana.Id, (channel ?? c.Cash).Id, amount, date, reference, null, key ?? Guid.NewGuid().ToString());

    // ── Sessions ───────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ACashierOpensASession_OneAtATime_WithAnOpeningFloat()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        (await c.L.Cashiering.GetMySessionAsync(default)).Should().BeNull();

        var session = await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(500m), default);

        (session.Status, session.OpeningFloat, session.ExpectedCash, session.BusinessDate, session.CashierName).Should().Be(("Open", 500m, 500m, Today, "cashier@example.com"));
        (await c.L.Cashiering.GetMySessionAsync(default))!.Id.Should().Be(session.Id);
        var twice = () => c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        await twice.Should().ThrowAsync<RuleException>().WithMessage("You already have an open session*");
        var negative = async () => { c.L.User.UserId = Guid.NewGuid(); await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(-1m), default); };
        await negative.Should().ThrowAsync<RuleException>().WithMessage("*0 or more*");
    }

    [Fact]
    public async Task APaymentNeedsAnOpenSession()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;

        var act = () => c.L.Cashiering.ReceiveAsync(Pay(c, 100m), default);

        await act.Should().ThrowAsync<RuleException>().WithMessage("Open your cash session before receiving payments.");
    }

    // ── Receiving ──────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task AnOpenItem_PointsToItsBill_AndAnOpeningBalanceToNone()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var bill = await c.L.Db.Bills.SingleAsync(b => b.ConsumerId == c.Ana.Id);

        var due = await c.L.Cashiering.GetDueAsync(c.Ana.Id, default);

        due.OpenItems.Select(i => i.BillId).Should().Equal(null, bill.Id);
    }

    [Fact]
    public async Task APayment_PaysTheOldestFirst_GetsAnOfficialReceiptNumber_AndCreditsTheLedger()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);

        var payment = await c.L.Cashiering.ReceiveAsync(Pay(c, 150m), default);

        (payment.ReceiptNumber, payment.Amount, payment.AdvanceAmount, payment.Status, payment.BalanceAfter).Should().Be(("00000001", 150m, 0m, "Posted", 328m));
        payment.Allocations.Select(a => a.Amount).Should().BeEquivalentTo([100m, 50m]);
        payment.Allocations.Single(a => a.Amount == 100m).Description.Should().Contain("Opening balance");
        payment.Allocations.Single(a => a.Amount == 50m).Description.Should().Contain("Water bill December 2026").And.Contain("B-00000001");

        var ledger = (await c.L.Consumers.LedgerAsync(c.Ana.Id, new LedgerQuery(), default)).Items;
        ledger.Single(l => l.Kind == "Payment").Should().Match<LedgerLine>(l => l.Credit == 150m && l.Reference == "00000001" && l.EntryDate == Today);

        var due = await c.L.Cashiering.GetDueAsync(c.Ana.Id, default);
        (due.Balance, due.AdvanceCredit).Should().Be((328m, 0m));
        due.OpenItems.Should().ContainSingle().Which.Open.Should().Be(328m);
    }

    [Fact]
    public async Task APaymentLargerThanWhatIsOwed_KeepsTheExcessAsAdvanceCredit()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);

        var payment = await c.L.Cashiering.ReceiveAsync(Pay(c, 500m), default);

        (payment.AdvanceAmount, payment.BalanceAfter).Should().Be((22m, -22m));
        payment.Allocations.Sum(a => a.Amount).Should().Be(478m);
        (await c.L.Cashiering.GetDueAsync(c.Ana.Id, default)).Should().Match<DueDto>(d => d.AdvanceCredit == 22m && d.OpenItems.Count == 0 && d.Balance == -22m);
    }

    [Fact]
    public async Task ReceiptNumbers_AreSequential_AndNeverRepeat()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);

        var first = await c.L.Cashiering.ReceiveAsync(Pay(c, 10m), default);
        var second = await c.L.Cashiering.ReceiveAsync(Pay(c, 10m), default);

        (first.ReceiptNumber, second.ReceiptNumber).Should().Be(("00000001", "00000002"));
    }

    [Fact]
    public async Task ACheck_NeedsItsNumber_ACashPayment_DoesNot()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);

        var noNumber = () => c.L.Cashiering.ReceiveAsync(Pay(c, 100m, channel: c.Check), default);
        await noNumber.Should().ThrowAsync<RuleException>().WithMessage("Enter the check number or reference.");

        var paid = await c.L.Cashiering.ReceiveAsync(Pay(c, 100m, channel: c.Check, reference: "BDO 0012345"), default);
        (paid.ChannelName, paid.Reference, paid.IsCash).Should().Be(("Check", "BDO 0012345", false));
    }

    [Theory]
    [InlineData(0, "Enter the amount")]
    [InlineData(-5, "Enter the amount")]
    [InlineData(10.005, "two decimals")]
    [InlineData(200000000, "too large")]
    public async Task AnAmountThatMakesNoSense_IsRefused(double amount, string message)
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);

        var act = () => c.L.Cashiering.ReceiveAsync(Pay(c, (decimal)amount), default);

        await act.Should().ThrowAsync<RuleException>().WithMessage($"*{message}*");
        (await c.L.Db.Payments.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task ARetriedAttempt_WithTheSameKey_TakesTheMoneyOnce()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        var request = Pay(c, 150m, key: "attempt-1");

        var first = await c.L.Cashiering.ReceiveAsync(request, default);
        var retry = await c.L.Cashiering.ReceiveAsync(request, default);

        (first.Repeated, retry.Repeated).Should().Be((false, true));
        retry.Id.Should().Be(first.Id);
        retry.ReceiptNumber.Should().Be(first.ReceiptNumber);
        (await c.L.Db.Payments.CountAsync()).Should().Be(1);
        (await c.L.Db.LedgerEntries.CountAsync(e => e.Kind == LedgerEntryKind.Payment)).Should().Be(1);

        var different = () => c.L.Cashiering.ReceiveAsync(Pay(c, 999m, key: "attempt-1"), default);
        await different.Should().ThrowAsync<RuleException>().WithMessage("*different payment*");
        var noKey = () => c.L.Cashiering.ReceiveAsync(request with { IdempotencyKey = " " }, default);
        await noKey.Should().ThrowAsync<RuleException>().WithMessage("*no key*");
    }

    [Fact]
    public async Task ThePaymentDate_IsToday_UnlessTheLocationAllowsBackdating_AndNeverTheFuture()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);

        (await c.L.Cashiering.ReceiveAsync(Pay(c, 10m), default)).TransactionDate.Should().Be(Today);
        var yesterday = () => c.L.Cashiering.ReceiveAsync(Pay(c, 10m, date: Today.AddDays(-1)), default);
        await yesterday.Should().ThrowAsync<RuleException>().WithMessage("*dated today*");
        var future = () => c.L.Cashiering.ReceiveAsync(Pay(c, 10m, date: Today.AddDays(1)), default);
        await future.Should().ThrowAsync<RuleException>().WithMessage("*future*");

        (await c.L.Db.LocationSettings.SingleAsync(x => x.Key == SettingKeys.BackdatingMaxDays)).Value = "2";
        await c.L.Db.SaveChangesAsync();
        (await c.L.Cashiering.ReceiveAsync(Pay(c, 10m, date: Today.AddDays(-2)), default)).TransactionDate.Should().Be(Today.AddDays(-2));
        var tooFar = () => c.L.Cashiering.ReceiveAsync(Pay(c, 10m, date: Today.AddDays(-3)), default);
        await tooFar.Should().ThrowAsync<RuleException>().WithMessage("*at most 2 days back*");
    }

    [Fact]
    public async Task APayorsNameAndANoteOnTheChannel_AreKept()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);

        var payment = await c.L.Cashiering.ReceiveAsync(Pay(c, 50m) with { PayorName = "  Maria Reyes (daughter) " }, default);

        payment.PayorName.Should().Be("Maria Reyes (daughter)");
    }

    // ── Reversal ───────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task AReversal_WritesTheOppositeEntry_AndMakesTheChargesOpenAgain()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        var payment = await c.L.Cashiering.ReceiveAsync(Pay(c, 478m), default);
        (await c.L.Cashiering.GetDueAsync(c.Ana.Id, default)).OpenItems.Should().BeEmpty();

        var reversed = await c.L.Cashiering.ReverseAsync(payment.Id, new ReversePaymentRequest("Keyed the wrong account"), default);

        (reversed.Status, reversed.ReversalReason, reversed.BalanceAfter).Should().Be(("Reversed", "Keyed the wrong account", 478m));
        var due = await c.L.Cashiering.GetDueAsync(c.Ana.Id, default);
        due.OpenItems.Select(i => i.Open).Should().Equal(100m, 378m);
        var ledger = (await c.L.Consumers.LedgerAsync(c.Ana.Id, new LedgerQuery(), default)).Items;
        ledger.Single(l => l.Kind == "Reversal").Should().Match<LedgerLine>(l => l.Debit == 478m && l.Description.StartsWith("Reversal of OR 00000001"));
        (await c.L.Db.Payments.CountAsync()).Should().Be(1, "the payment stays, marked reversed: nothing is deleted");
    }

    [Fact]
    public async Task AReversal_NeedsAReason_AnOpenSession_AndCanBeDoneOnce()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        var payment = await c.L.Cashiering.ReceiveAsync(Pay(c, 100m), default);

        var noReason = () => c.L.Cashiering.ReverseAsync(payment.Id, new ReversePaymentRequest(" "), default);
        await noReason.Should().ThrowAsync<RuleException>().WithMessage("The reason is required.");

        await c.L.Cashiering.ReverseAsync(payment.Id, new ReversePaymentRequest("Mistake"), default);
        var twice = () => c.L.Cashiering.ReverseAsync(payment.Id, new ReversePaymentRequest("Again"), default);
        await twice.Should().ThrowAsync<RuleException>().WithMessage("OR 00000001 was already reversed.");

        await c.L.Cashiering.CloseSessionAsync(new CloseSessionRequest(0m, null), default);
        var closed = () => c.L.Cashiering.ReverseAsync(payment.Id, new ReversePaymentRequest("Late"), default);
        await closed.Should().ThrowAsync<RuleException>();
    }

    [Fact]
    public async Task UndoingAReversal_MakesThePaymentCountAgain_AndItCanBeReversedAgain()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        var payment = await c.L.Cashiering.ReceiveAsync(Pay(c, 200m), default);
        await c.L.Cashiering.ReverseAsync(payment.Id, new ReversePaymentRequest("Mistake"), default);
        (await c.L.Cashiering.GetMySessionAsync(default))!.ExpectedCash.Should().Be(0m);

        var noReason = () => c.L.Cashiering.UndoReversalAsync(payment.Id, new UndoReversalRequest(" "), default);
        await noReason.Should().ThrowAsync<RuleException>().WithMessage("The reason is required.");
        var restored = await c.L.Cashiering.UndoReversalAsync(payment.Id, new UndoReversalRequest("Reversed the wrong receipt"), default);

        (restored.Status, restored.ReceiptNumber, restored.BalanceAfter, restored.ReversedAt, restored.ReversalReason).Should().Be(("Posted", payment.ReceiptNumber, 278m, null, null));
        (await c.L.Cashiering.GetDueAsync(c.Ana.Id, default)).OpenItems.Select(i => i.Open).Should().Equal([278m], "the opening balance is paid again");
        var session = (await c.L.Cashiering.GetMySessionAsync(default))!;
        (session.CashCollected, session.CashReversed, session.ExpectedCash).Should().Be((200m, 0m, 200m));
        (await c.L.Consumers.LedgerAsync(c.Ana.Id, new LedgerQuery(), default)).Items.Where(l => l.Kind == "Reversal").Should().HaveCount(2, "nothing is deleted from the ledger");
        var twice = () => c.L.Cashiering.UndoReversalAsync(payment.Id, new UndoReversalRequest("Again"), default);
        await twice.Should().ThrowAsync<RuleException>().WithMessage("OR 00000001 is not reversed.");

        (await c.L.Cashiering.ReverseAsync(payment.Id, new ReversePaymentRequest("Bounced after all"), default)).BalanceAfter.Should().Be(478m);
        (await c.L.Cashiering.GetDueAsync(c.Ana.Id, default)).OpenItems.Select(i => i.Open).Should().Equal(100m, 378m);
        (await c.L.Cashiering.UndoReversalAsync(payment.Id, new UndoReversalRequest("No, it was fine"), default)).BalanceAfter.Should().Be(278m);
        (await c.L.Cashiering.GetDueAsync(c.Ana.Id, default)).OpenItems.Select(i => i.Open).Should().Equal(278m);
    }

    [Fact]
    public async Task AReversalInAClosedSession_CanBeUndoneOnlyWhenNoCashWasCounted()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        var cash = await c.L.Cashiering.ReceiveAsync(Pay(c, 100m), default);
        var check = await c.L.Cashiering.ReceiveAsync(Pay(c, 50m, channel: c.Check, reference: "CHK-1"), default);
        await c.L.Cashiering.ReverseAsync(cash.Id, new ReversePaymentRequest("Mistake"), default);
        await c.L.Cashiering.ReverseAsync(check.Id, new ReversePaymentRequest("Mistake"), default);
        await c.L.Cashiering.CloseSessionAsync(new CloseSessionRequest(0m, null), default);

        var late = () => c.L.Cashiering.UndoReversalAsync(cash.Id, new UndoReversalRequest("Oops"), default);
        await late.Should().ThrowAsync<RuleException>().WithMessage("*closed*Receive the payment again*");
        (await c.L.Cashiering.UndoReversalAsync(check.Id, new UndoReversalRequest("Oops"), default)).BalanceAfter.Should().Be(428m);
    }

    // ── Closing the day ────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheDrawer_ShouldHoldTheFloatPlusTheCashReceived_ChecksAreNotCash()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(500m), default);
        await c.L.Cashiering.ReceiveAsync(Pay(c, 200m), default);
        await c.L.Cashiering.ReceiveAsync(Pay(c, 100m, channel: c.Check, reference: "CHK-1"), default);

        var session = (await c.L.Cashiering.GetMySessionAsync(default))!;

        (session.CashCollected, session.ExpectedCash, session.Payments).Should().Be((200m, 700m, 2));
        session.Channels.Select(x => (x.Name, x.Count, x.Amount)).Should().BeEquivalentTo([("Cash", 1, 200m), ("Check", 1, 100m)]);
    }

    [Fact]
    public async Task ClosingTheSession_ComparesCountedWithExpectedCash_AndItIsFinal()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(500m), default);
        await c.L.Cashiering.ReceiveAsync(Pay(c, 200m), default);

        var closed = await c.L.Cashiering.CloseSessionAsync(new CloseSessionRequest(700m, null), default);

        (closed.Status, closed.ExpectedCash, closed.CountedCash, closed.Variance).Should().Be(("Closed", 700m, 700m, 0m));
        closed.ClosedAt.Should().NotBeNull();
        (await c.L.Cashiering.GetMySessionAsync(default)).Should().BeNull();
        var late = () => c.L.Cashiering.ReceiveAsync(Pay(c, 10m), default);
        await late.Should().ThrowAsync<RuleException>().WithMessage("Open your cash session*");

        // A new session can open after.
        (await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default)).Status.Should().Be("Open");
    }

    [Fact]
    public async Task AShortageOrOverage_MustBeExplained()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        await c.L.Cashiering.ReceiveAsync(Pay(c, 200m), default);

        var silent = () => c.L.Cashiering.CloseSessionAsync(new CloseSessionRequest(195m, null), default);
        await silent.Should().ThrowAsync<RuleException>().WithMessage("*differs from what is expected by 5.00*");

        var closed = await c.L.Cashiering.CloseSessionAsync(new CloseSessionRequest(195m, "Gave 5.00 change from my own pocket"), default);
        (closed.Variance, closed.Notes).Should().Be((-5m, "Gave 5.00 change from my own pocket"));
        (await c.L.Cashiering.CloseSessionAsync(new CloseSessionRequest(0m, null), default).ContinueWith(t => t.IsFaulted)).Should().BeTrue("there is no session left to close");
    }

    [Fact]
    public async Task APaymentReversedInTheSameSession_NetsToNothing_InALaterSessionItComesOutOfThatDrawer()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        var kept = await c.L.Cashiering.ReceiveAsync(Pay(c, 200m), default);
        var undone = await c.L.Cashiering.ReceiveAsync(Pay(c, 50m), default);
        await c.L.Cashiering.ReverseAsync(undone.Id, new ReversePaymentRequest("Mistake"), default);
        (await c.L.Cashiering.GetMySessionAsync(default))!.ExpectedCash.Should().Be(200m, "the 50.00 came in and went back out");
        await c.L.Cashiering.CloseSessionAsync(new CloseSessionRequest(200m, null), default);

        // Next day: the 200.00 is refunded out of the new drawer, which started with 500.00.
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(500m), default);
        await c.L.Cashiering.ReverseAsync(kept.Id, new ReversePaymentRequest("Paid twice"), default);

        var second = (await c.L.Cashiering.GetMySessionAsync(default))!;
        (second.CashReversed, second.ExpectedCash).Should().Be((200m, 300m));
        var sessions = await c.L.Cashiering.ListSessionsAsync(true, null, null, default);
        sessions.Single(s => s.Status == "Closed").ExpectedCash.Should().Be(200m, "the first session still counted the cash it took in");
    }

    // ── Finding people and payments ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheCounterFindsAConsumerByNameAccountOrMeter_WithTheBalance()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;

        (await c.L.Cashiering.LookupAsync("Reyes", default)).Single().Should().Match<ConsumerHit>(h => h.Name == "Ana Reyes" && h.Balance == 478m && h.MeterNo == "M-1");
        (await c.L.Cashiering.LookupAsync(c.Ana.AccountNo, default)).Should().ContainSingle();
        (await c.L.Cashiering.LookupAsync("M-1", default)).Should().ContainSingle();
        (await c.L.Cashiering.LookupAsync("R", default)).Should().BeEmpty("one letter finds nothing useful");
        (await c.L.Cashiering.LookupAsync("nobody", default)).Should().BeEmpty();
    }

    [Fact]
    public async Task ShowAll_ListsEveryConsumerAPageAtATime_AndTheSearchNarrowsIt()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        for (var i = 1; i <= 11; i++)
            c.L.Db.Consumers.Add(new Consumer { AccountNo = $"ZZ-{i:00}", Name = $"Extra {i:00}", ClassificationId = c.Ana.ClassificationId, RouteId = c.Ana.RouteId });
        await c.L.Db.SaveChangesAsync();
        var everyone = await c.L.Db.Consumers.OrderBy(x => x.AccountNo).Select(x => x.AccountNo).ToListAsync();

        var first = await c.L.Cashiering.BrowseAsync(null, 1, default);
        var second = await c.L.Cashiering.BrowseAsync(" ", 2, default);

        first.Total.Should().Be(everyone.Count);
        first.Items.Should().HaveCount(10);
        first.Items.Concat(second.Items).Select(h => h.AccountNo).Should().Equal(everyone.Take(20));
        first.Items.Concat(second.Items).Single(h => h.Id == c.Ana.Id).Balance.Should().Be(478m);
        (await c.L.Cashiering.BrowseAsync("Extra", 2, default)).Should().Match<PagedResult<ConsumerHit>>(p => p.Total == 11 && p.Items.Single().Name == "Extra 11");
    }

    [Fact]
    public async Task ACashierSeesOnlyTheirOwnPayments_AManagerSeesThemAll()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        var mine = c.L.User.UserId;
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        await c.L.Cashiering.ReceiveAsync(Pay(c, 10m), default);
        await c.L.Cashiering.CloseSessionAsync(new CloseSessionRequest(10m, null), default);
        c.L.User.UserId = Guid.NewGuid();
        c.L.User.Name = "other@example.com";
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        await c.L.Cashiering.ReceiveAsync(Pay(c, 20m), default);

        (await c.L.Cashiering.SearchPaymentsAsync(new PaymentQuery(), allCashiers: false, default)).Items.Select(p => p.Amount).Should().Equal(20m);
        (await c.L.Cashiering.SearchPaymentsAsync(new PaymentQuery(), allCashiers: true, default)).Total.Should().Be(2);
        (await c.L.Cashiering.ListSessionsAsync(false, null, null, default)).Should().ContainSingle();
        (await c.L.Cashiering.ListSessionsAsync(true, null, null, default)).Should().HaveCount(2);
        (await c.L.Cashiering.SearchPaymentsAsync(new PaymentQuery(Search: "00000001"), true, default)).Items.Single().Amount.Should().Be(10m);
        mine.Should().NotBeNull();
    }

    [Fact]
    public async Task TheCollectionsReport_AddsUpPostedPaymentsByDayChannelAndCashier_NotReversedOnes()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        await c.L.Cashiering.ReceiveAsync(Pay(c, 100m), default);
        await c.L.Cashiering.ReceiveAsync(Pay(c, 50m), default);
        await c.L.Cashiering.ReceiveAsync(Pay(c, 70m, channel: c.Check, reference: "CHK-9"), default);
        var undone = await c.L.Cashiering.ReceiveAsync(Pay(c, 999m), default);
        await c.L.Cashiering.ReverseAsync(undone.Id, new ReversePaymentRequest("Mistake"), default);

        var report = await c.L.Cashiering.GetCollectionsAsync(Today, Today, default);

        (report.Count, report.Total).Should().Be((3, 220m));
        report.ByChannel.Select(x => (x.ChannelName, x.Count, x.Amount)).Should().Equal(("Cash", 2, 150m), ("Check", 1, 70m));
        report.Rows.Single(r => r.ChannelName == "Cash").Should().Match<CollectionRow>(r => r.Date == Today && r.CashierName == "cashier@example.com" && r.Count == 2 && r.Amount == 150m);
        var backwards = () => c.L.Cashiering.GetCollectionsAsync(Today, Today.AddDays(-1), default);
        await backwards.Should().ThrowAsync<RuleException>();
    }

    [Fact]
    public async Task AnotherLocation_NeverSeesThePayments_OrTheConsumer()
    {
        var database = new TestDatabase();
        var a = await Location.CreateAsync(database, Guid.Parse("aaaaaaaa-0000-0000-0000-00000000000a"));
        await using var _a = a;
        await using var b = await Location.CreateAsync(database, Guid.Parse("bbbbbbbb-0000-0000-0000-00000000000b"));
        var c = await SetUpAsync(a);
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        var payment = await c.L.Cashiering.ReceiveAsync(Pay(c, 100m), default);
        await b.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);

        (await b.Cashiering.SearchPaymentsAsync(new PaymentQuery(), true, default)).Total.Should().Be(0);
        (await b.Cashiering.LookupAsync("Reyes", default)).Should().BeEmpty();
        (await b.Cashiering.BrowseAsync(null, 1, default)).Total.Should().Be(0);
        var read = () => b.Cashiering.GetPaymentAsync(payment.Id, default);
        await read.Should().ThrowAsync<NotFoundException>();
        var pay = () => b.Cashiering.ReceiveAsync(Pay(c, 5m), default);
        await pay.Should().ThrowAsync<RuleException>().WithMessage("Choose the consumer.");
    }

    // ── The receipt ────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheReceipt_RendersAsAPdf_AlsoWhenCancelled()
    {
        var c = await SetUpAsync();
        await using var _ = c.L;
        await c.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        var payment = await c.L.Cashiering.ReceiveAsync(Pay(c, 500m), default);
        var options = new BillDocumentOptions("JDA Water District", "Poblacion", "Thank you");

        var pdf = ReceiptPdf.Render(payment, options);
        var cancelled = ReceiptPdf.Render(await c.L.Cashiering.ReverseAsync(payment.Id, new ReversePaymentRequest("Mistake"), default), options);

        Encoding.ASCII.GetString(pdf, 0, 5).Should().Be("%PDF-");
        Encoding.ASCII.GetString(cancelled, 0, 5).Should().Be("%PDF-");
        pdf.Length.Should().BeGreaterThan(1000);
    }
}
