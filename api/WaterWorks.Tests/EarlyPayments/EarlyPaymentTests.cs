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

    [Fact]
    public async Task ABillPaidEarly_TakesTheIncentiveOffTheNextBill_AndOnlyOnce()
    {
        var s = await PenaltyTests.SetUpAsync(none: true);
        await using var _ = s.L;
        await Rules(s.L).SaveAsync(null, Rule(), default);
        await PayAsync(s, 378m);

        var january = await PenaltyTests.BillMonthAsync(s, 2027, 1, 131m);
        var bill = await PenaltyTests.OnlyBillAsync(s.L, january);
        bill.Lines.Single(l => l.Kind == BillLineKind.EarlyPayment).Should().Match<BillLineDto>(l => l.Amount == -7.56m && l.Description == "Early payment incentive for bill B-00000001");
        bill.CurrentCharges.Should().Be(150m - 7.56m);

        await s.L.BillRuns.PostAsync(january.Id, default);
        (await s.L.Cashiering.GetDueAsync(s.Ana.Id, default)).Balance.Should().Be(142.44m);

        var february = await PenaltyTests.BillMonthAsync(s, 2027, 2, 141m);
        (await IncentivesAsync(s.L, february)).Should().BeEmpty("December was already rewarded, and January is unpaid");

        var report = await new ReportService(s.L.Uow, s.L.Time).RunAsync("early-payments", new ReportQuery(From: new DateOnly(2027, 1, 1), To: new DateOnly(2027, 1, 31)), default);
        report.Rows.Should().ContainSingle();
        report.Totals![^1].Should().Be(7.56m);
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
        (await IncentivesAsync(s.L, await PenaltyTests.BillMonthAsync(s, 2027, 1, 131m))).Should().HaveCount(expected);
    }

    [Fact]
    public async Task OldBills_TurnedOffRules_AndBillsSettledByAMemo_EarnNothing()
    {
        var s = await PenaltyTests.SetUpAsync(none: true);
        await using var _ = s.L;
        await Rules(s.L).SaveAsync(null, Rule(from: new DateOnly(2026, 12, 9)), default);
        await Rules(s.L).SaveAsync(null, Rule(name: "Off", enabled: false), default);
        await PayAsync(s, 378m);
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

        var january = await PenaltyTests.BillMonthAsync(s, 2027, 1, 131m);
        (await IncentivesAsync(s.L, january)).Should().Equal(-3.78m); // December was paid early, not a month ahead
        await s.L.BillRuns.PostAsync(january.Id, default);

        var february = await PenaltyTests.BillMonthAsync(s, 2027, 2, 141m);
        (await IncentivesAsync(s.L, february)).Should().Equal(-7.50m); // January, due the 20th, was paid a month ahead: 5% of 150, not also 1%
    }

    [Fact]
    public async Task APaymentReversedAfterTheDraft_StopsThePosting_UntilTheBillsAreMadeAgain()
    {
        var s = await PenaltyTests.SetUpAsync(none: true);
        await using var _ = s.L;
        await Rules(s.L).SaveAsync(null, Rule(), default);
        var payment = await PayAsync(s, 378m);
        var january = await PenaltyTests.BillMonthAsync(s, 2027, 1, 131m);
        await s.L.Cashiering.ReverseAsync(payment.Id, new ReversePaymentRequest("Bounced"), default);

        var post = () => s.L.BillRuns.PostAsync(january.Id, default);
        await post.Should().ThrowAsync<RuleException>().WithMessage("*out of date*");
        var again = await s.L.BillRuns.GenerateAsync(new GenerateRequest(january.PeriodId, BillRunScope.Location, null), default);
        (await IncentivesAsync(s.L, again)).Should().BeEmpty();
        await s.L.BillRuns.PostAsync(again.Id, default);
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
