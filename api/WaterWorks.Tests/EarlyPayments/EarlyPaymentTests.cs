using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Cashiering;
using WaterWorks.Core.Common;
using WaterWorks.Core.EarlyPayments;
using WaterWorks.Core.Reports;
using WaterWorks.Domain.Entities;
using WaterWorks.Tests.Penalties;
using WaterWorks.Tests.TestSupport;

namespace WaterWorks.Tests.EarlyPayments;

/// <summary>Ana's December bill (B-00000001) is 378.00, dated the 8th and due December 20. Today is December 18.</summary>
public class EarlyPaymentTests
{
    private static EarlyPaymentService Rules(Location l) => new(l.Uow);

    private static EarlyPaymentRequest Rule(EarlyPaymentTiming timing = EarlyPaymentTiming.BeforeDueDate, int lead = 2, EarlyPaymentMethod method = EarlyPaymentMethod.Percent, decimal value = 2m,
        decimal? max = null, string name = "Early payment incentive", bool enabled = true, DateOnly? from = null) =>
        new(name, enabled, timing, lead, method, value, max, null, from ?? new DateOnly(2026, 12, 1), null);

    private static async Task<PaymentDto> PayAsync(PenaltyTests.Setup s, decimal amount)
    {
        if (await s.L.Cashiering.GetMySessionAsync(default) is null) await s.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        return await s.L.Cashiering.ReceiveAsync(new ReceivePaymentRequest(s.Ana.Id, s.Cash.Id, amount, null, null, null, Guid.NewGuid().ToString()), default);
    }

    private static async Task<IReadOnlyList<decimal>> IncentivesAsync(Location l, RunSummary run) =>
        (await PenaltyTests.OnlyBillAsync(l, run)).Lines.Where(x => x.Kind == BillLineKind.EarlyPayment).Select(x => x.Amount).ToList();

    /// <summary>The incentives credited on Ana's ledger that were not taken back.</summary>
    private static async Task<IReadOnlyList<decimal>> CreditsAsync(PenaltyTests.Setup s) =>
        await s.L.Db.LedgerEntries.AsNoTracking().Where(l => l.ConsumerId == s.Ana.Id && l.Kind == LedgerEntryKind.EarlyPayment).NotReversed(s.L.Db)
            .OrderBy(l => l.Id).Select(l => l.Credit).ToListAsync();

    [Fact]
    public async Task ABillPaidEarly_IsCreditedWithThePayment_AndLowersTheNextBill_Once()
    {
        var s = await PenaltyTests.SetUpAsync(none: true);
        await using var _ = s.L;
        await Rules(s.L).SaveAsync(null, Rule(), default);
        var payment = await PayAsync(s, 378m);
        (payment.EarlyPaymentCredit, payment.BalanceAfter).Should().Be((7.56m, -7.56m));
        (await s.L.Db.LedgerEntries.SingleAsync(l => l.Kind == LedgerEntryKind.EarlyPayment)).Should().Match<LedgerEntry>(l =>
            l.Credit == 7.56m && l.Reference == "B-00000001" && l.EntryDate == new DateOnly(2026, 12, 18) && l.Description == "Early payment incentive for bill B-00000001");

        var january = await PenaltyTests.BillMonthAsync(s, 2027, 1, 131m);
        var bill = await PenaltyTests.OnlyBillAsync(s.L, january);
        bill.Lines.Should().NotContain(l => l.Kind == BillLineKind.EarlyPayment, "it was credited already");
        (bill.CurrentCharges, bill.PreviousBalance, bill.TotalDue, bill.Remarks!.EarlyCredited).Should().Be((150m, -7.56m, 142.44m, 7.56m));

        await s.L.BillRuns.PostAsync(january.Id, default);
        (await s.L.Cashiering.GetDueAsync(s.Ana.Id, default)).Balance.Should().Be(142.44m);

        var february = await PenaltyTests.BillMonthAsync(s, 2027, 2, 141m);
        (await IncentivesAsync(s.L, february)).Should().BeEmpty("December was already rewarded, and January is unpaid");

        var report = await new ReportService(s.L.Uow, s.L.Time).RunAsync("early-payments", new ReportQuery(From: new DateOnly(2026, 12, 1), To: new DateOnly(2027, 1, 31)), default);
        report.Rows.Should().ContainSingle();
        report.Totals![^1].Should().Be(7.56m);

        var ledger = await new ReportService(s.L.Uow, s.L.Time).RunAsync("consumer-ledger", new ReportQuery(ConsumerId: s.Ana.Id, From: new DateOnly(2026, 12, 1), To: new DateOnly(2027, 1, 31)), default);
        var column = ledger.Columns.ToList().IndexOf("Early payment discount");
        ledger.Rows.Select(r => r[column]).Should().Equal(7.56m, 0m);
        ledger.Totals![column].Should().Be(7.56m);
    }

    [Fact]
    public async Task AtTheCounter_APenaltyIsMarked_AndItsBillEarnsNothingUntilItIsPaidToo()
    {
        var s = await PenaltyTests.SetUpAsync();
        await using var _ = s.L;
        await Rules(s.L).SaveAsync(null, Rule(from: new DateOnly(2027, 1, 1)), default);
        await s.L.BillRuns.PostAsync((await PenaltyTests.BillMonthAsync(s, 2027, 1, 131m)).Id, default);

        var until = new DateOnly(2027, 1, 18);
        (await s.L.Cashiering.GetDueAsync(s.Ana.Id, default)).OpenItems.Select(i => (i.Open, i.IsPenalty, i.EarlyDiscount, i.EarlyUntil))
            .Should().BeEquivalentTo(new (decimal, bool, decimal, DateOnly?)[] { (378m, false, 0m, null), (150m, false, 3m, until), (37.80m, true, 3m, until) });

        (await PayAsync(s, 528m)).EarlyPaymentCredit.Should().Be(0m);
        (await s.L.Cashiering.GetDueAsync(s.Ana.Id, default)).OpenItems.Sum(i => i.Open).Should().Be(37.80m);
        s.L.Time.Advance(TimeSpan.FromDays(32));
        (await s.L.Cashiering.GetDueAsync(s.Ana.Id, default)).OpenItems.Should().OnlyContain(i => i.EarlyDiscount == 0m && i.EarlyUntil == null, "January 18 has passed");
    }

    [Fact]
    public async Task TheDiscountOfAnOlderBill_PaysThePenaltyLeftOpen()
    {
        var s = await PenaltyTests.SetUpAsync();
        await using var _ = s.L;
        await Rules(s.L).SaveAsync(null, Rule(value: 10m), default);
        await s.L.BillRuns.PostAsync((await PenaltyTests.BillMonthAsync(s, 2027, 1, 131m)).Id, default);

        var paid = await PayAsync(s, 528m);
        (paid.EarlyPaymentCredit, paid.BalanceAfter).Should().Be((37.80m, 0m));
        (await s.L.Cashiering.GetDueAsync(s.Ana.Id, default)).OpenItems.Should().BeEmpty();
    }

    [Theory]
    [InlineData(378, 3, 0)] // paid two days early, three were asked
    [InlineData(377, 2, 0)] // not in full
    [InlineData(378, 2, 1)]
    public async Task ItIsGivenOnly_WhenPaidInFullAndInTime(int amount, int days, int expected)
    {
        var s = await PenaltyTests.SetUpAsync(none: true);
        await using var _ = s.L;
        await Rules(s.L).SaveAsync(null, Rule(lead: days), default);
        await PayAsync(s, amount);
        (await CreditsAsync(s)).Should().HaveCount(expected);
        (await IncentivesAsync(s.L, await PenaltyTests.BillMonthAsync(s, 2027, 1, 131m))).Should().BeEmpty();
    }

    [Theory]
    [InlineData(0, 1)] // paid on December 18, the day it is dated
    [InlineData(1, 0)] // a day later
    public async Task ABillMadeTooCloseToItsDueDate_EarnsItOnItsBillDate(int daysLater, int expected)
    {
        var s = await PenaltyTests.SetUpAsync(none: true);
        await using var _ = s.L;
        await Rules(s.L).SaveAsync(null, Rule(lead: 5), default);
        var bill = await s.L.Db.Bills.SingleAsync();
        bill.BillDate = new DateOnly(2026, 12, 18); // due the 20th: five days before is the 15th
        await s.L.Db.SaveChangesAsync();

        var remarks = (await s.L.BillRuns.GetBillAsync(bill.Id, default)).Remarks!;
        (remarks.EarlyDiscount, remarks.EarlyUntil).Should().Be((7.56m, new DateOnly(2026, 12, 18)));
        s.L.Time.Advance(TimeSpan.FromDays(daysLater));
        await PayAsync(s, 378m);
        (await CreditsAsync(s)).Should().HaveCount(expected);
    }

    [Fact]
    public async Task InParts_TheLastPaymentEarnsIt_AndReversingEitherTakesItBack_UntilItIsPaidAgain()
    {
        var s = await PenaltyTests.SetUpAsync(none: true);
        await using var _ = s.L;
        await Rules(s.L).SaveAsync(null, Rule(), default);
        var first = await PayAsync(s, 374m);
        first.EarlyPaymentCredit.Should().Be(0m);
        (await PayAsync(s, 4m)).EarlyPaymentCredit.Should().Be(7.56m);
        (await PayAsync(s, 10m)).EarlyPaymentCredit.Should().Be(0m, "the bill was settled before it");

        // The 10.00 and the 7.56 credit don't stand in for the 374.00.
        await s.L.Cashiering.ReverseAsync(first.Id, new ReversePaymentRequest("Bounced"), default);
        (await CreditsAsync(s)).Should().BeEmpty();
        (await s.L.Cashiering.GetDueAsync(s.Ana.Id, default)).Balance.Should().Be(364m);

        (await PayAsync(s, 364m)).EarlyPaymentCredit.Should().Be(7.56m);
        (await CreditsAsync(s)).Should().Equal(7.56m);
    }

    [Fact]
    public async Task TheSamePaymentSentTwice_IsCreditedOnce()
    {
        var s = await PenaltyTests.SetUpAsync(none: true);
        await using var _ = s.L;
        await Rules(s.L).SaveAsync(null, Rule(), default);
        await s.L.Cashiering.OpenSessionAsync(new OpenSessionRequest(0m), default);
        var request = new ReceivePaymentRequest(s.Ana.Id, s.Cash.Id, 378m, null, null, null, "same-key");
        await s.L.Cashiering.ReceiveAsync(request, default);

        var again = await s.L.Cashiering.ReceiveAsync(request, default);

        (again.Repeated, again.EarlyPaymentCredit).Should().Be((true, 7.56m));
        (await CreditsAsync(s)).Should().Equal(7.56m);
    }

    [Theory]
    [InlineData("378", 1)]
    [InlineData("377.99", 0)]
    public async Task AnUploadedPayment_IsCreditedToo_WhenItSettlesTheBill(string amount, int expected)
    {
        var s = await PenaltyTests.SetUpAsync(none: true);
        await using var _ = s.L;
        await Rules(s.L).SaveAsync(null, Rule(), default);

        var result = await s.L.Billers.CommitAsync(Cashiering.BillerPaymentTests.File(Cashiering.BillerPaymentTests.Row(2, s.Ana.AccountNo, amount)), default);

        result.Imported.Should().Be(1);
        (await CreditsAsync(s)).Should().HaveCount(expected);
    }

    [Fact]
    public async Task ReversingAPaymentTheBillDidNotNeed_KeepsTheCredit()
    {
        var s = await PenaltyTests.SetUpAsync(none: true);
        await using var _ = s.L;
        await Rules(s.L).SaveAsync(null, Rule(), default);
        await PayAsync(s, 378m);
        var extra = await PayAsync(s, 50m);
        await s.L.Cashiering.ReverseAsync(extra.Id, new ReversePaymentRequest("Wrong account"), default);
        (await CreditsAsync(s)).Should().Equal(7.56m);
    }

    [Fact]
    public async Task UndoingAReversal_GivesTheCreditBack_EvenAfterTheDeadline()
    {
        var s = await PenaltyTests.SetUpAsync(none: true);
        await using var _ = s.L;
        await Rules(s.L).SaveAsync(null, Rule(), default);
        var payment = await PayAsync(s, 378m);
        await s.L.Cashiering.ReverseAsync(payment.Id, new ReversePaymentRequest("Mistake"), default);
        (await CreditsAsync(s)).Should().BeEmpty();
        s.L.Time.Advance(TimeSpan.FromDays(30));

        var restored = await s.L.Cashiering.UndoReversalAsync(payment.Id, new UndoReversalRequest("Wrong receipt"), default);

        (restored.EarlyPaymentCredit, restored.BalanceAfter).Should().Be((7.56m, -7.56m));
        (await CreditsAsync(s)).Should().Equal(7.56m);
    }

    [Fact]
    public async Task UndoingAReversal_GivesNoSecondCredit_WhenTheBillWasPaidAgain()
    {
        var s = await PenaltyTests.SetUpAsync(none: true);
        await using var _ = s.L;
        await Rules(s.L).SaveAsync(null, Rule(), default);
        var payment = await PayAsync(s, 378m);
        await s.L.Cashiering.ReverseAsync(payment.Id, new ReversePaymentRequest("Mistake"), default);
        await PayAsync(s, 378m);

        await s.L.Cashiering.UndoReversalAsync(payment.Id, new UndoReversalRequest("Both are real"), default);

        (await CreditsAsync(s)).Should().Equal(7.56m);
        (await s.L.Cashiering.GetDueAsync(s.Ana.Id, default)).Balance.Should().Be(-385.56m);
    }

    [Fact]
    public async Task OldBills_TurnedOffRules_AndBillsSettledByAMemo_EarnNothing()
    {
        var s = await PenaltyTests.SetUpAsync(none: true);
        await using var _ = s.L;
        await Rules(s.L).SaveAsync(null, Rule(from: new DateOnly(2026, 12, 9)), default);
        await Rules(s.L).SaveAsync(null, Rule(name: "Off", enabled: false), default);
        await PayAsync(s, 378m);
        (await CreditsAsync(s)).Should().BeEmpty();
        (await IncentivesAsync(s.L, await PenaltyTests.BillMonthAsync(s, 2027, 1, 131m))).Should().BeEmpty();

        var memo = new EarlyPaymentRule { Method = EarlyPaymentMethod.Flat, Value = 10m };
        EarlyPaymentBook.Price(memo, 378m, paid: 0m).Should().Be(0m);
    }

    [Fact]
    public async Task PayingMonthsAhead_EarnsOnEachBillPaidThatFarAhead_AndTheBestRuleWins()
    {
        var s = await PenaltyTests.SetUpAsync(none: true);
        await using var _ = s.L;
        await Rules(s.L).SaveAsync(null, Rule(lead: 0, value: 1m), default);
        await Rules(s.L).SaveAsync(null, Rule(EarlyPaymentTiming.MonthsAhead, 1, value: 5m, name: "Advance payment incentive"), default);
        await PayAsync(s, 378m + 1000m); // December 18: December, and advance for the next bills

        (await CreditsAsync(s)).Should().Equal(3.78m); // December was paid early, not a month ahead

        var january = await PenaltyTests.BillMonthAsync(s, 2027, 1, 131m);
        (await IncentivesAsync(s.L, january)).Should().BeEmpty();
        await s.L.BillRuns.PostAsync(january.Id, default);

        var february = await PenaltyTests.BillMonthAsync(s, 2027, 2, 141m);
        (await IncentivesAsync(s.L, february)).Should().Equal(-7.50m); // January, due the 20th, was paid a month ahead: 5% of 150, not also 1%
    }

    [Fact]
    public async Task APaymentReversedAfterTheDraft_TakesItsCreditBack_AndThePostedBillCountsIt()
    {
        var s = await PenaltyTests.SetUpAsync(none: true);
        await using var _ = s.L;
        await Rules(s.L).SaveAsync(null, Rule(), default);
        var payment = await PayAsync(s, 378m);
        var january = await PenaltyTests.BillMonthAsync(s, 2027, 1, 131m);
        await s.L.Cashiering.ReverseAsync(payment.Id, new ReversePaymentRequest("Bounced"), default);

        (await CreditsAsync(s)).Should().BeEmpty();
        await s.L.BillRuns.PostAsync(january.Id, default);
        (await PenaltyTests.OnlyBillAsync(s.L, january)).TotalDue.Should().Be(528m);
    }

    [Fact]
    public void TheIncentive_NeverTakesMoreThanTheCharges_AndLeavesPenaltiesAlone()
    {
        var bill = BillCalculator.Compute(new BillInput(5m, RateMethod.WholeUsageBracket, [new(10, 0m, 150m), new(null, 18m, 0m)], 0m, null, [new PenaltyInput(Guid.NewGuid(), "Penalty", 20m)],
            EarlyPayments: [new EarlyPaymentInput(Guid.NewGuid(), "A", 100m), new EarlyPaymentInput(Guid.NewGuid(), "B", 100m)]));
        bill.Lines.Where(l => l.Kind == BillLineKind.EarlyPayment).Select(l => l.Amount).Should().Equal(-100m, -50m);
        bill.CurrentCharges.Should().Be(20m);
    }

    [Fact]
    public async Task TheRule_IsValidated_AndHasItsCeiling()
    {
        await using var l = await Location.CreateAsync();
        foreach (var bad in new[]
        {
            Rule(lead: -1), Rule(lead: 61), Rule(EarlyPaymentTiming.MonthsAhead, 0), Rule(EarlyPaymentTiming.MonthsAhead, 25), Rule(value: 0m), Rule(value: 101m), Rule(max: 0m), Rule(name: " "),
            Rule() with { EffectiveFrom = null }, Rule() with { EffectiveTo = new DateOnly(2026, 1, 1) }, Rule() with { ClassificationId = Guid.NewGuid() },
        })
            await ((Func<Task>)(() => Rules(l).SaveAsync(null, bad, default))).Should().ThrowAsync<RuleException>();

        var saved = await Rules(l).SaveAsync(null, Rule(), default);
        await ((Func<Task>)(() => Rules(l).SaveAsync(null, Rule(), default))).Should().ThrowAsync<RuleException>().WithMessage("*already an incentive*");
        (await Rules(l).SaveAsync(saved.Id, Rule(value: 3m), default)).Value.Should().Be(3m);
        (await l.Db.EarlyPaymentRules.CountAsync()).Should().Be(1);
        EarlyPaymentBook.Price(new EarlyPaymentRule { Value = 10m, MaxAmount = 50m }, 1000m, 1000m).Should().Be(50m);
    }
}
