using WaterWorks.Core.Billing;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Tests.Billing;

public class BillCalculatorTests
{
    // Up to 10 m³ a fixed 150.00; above that the whole volume at 18.00 a m³.
    private static readonly TariffTier[] Tiers = [new(10, 0m, 150m), new(null, 18m, 0m)];

    private static BillComputation Bill(decimal consumption, decimal previous = 0m, RateMethod method = RateMethod.WholeUsageBracket) =>
        BillCalculator.Compute(new BillInput(consumption, method, Tiers, previous));

    [Fact]
    public void TheWaterCharge_IsTheTotalOfTheBill_WhenNothingWasOwedBefore()
    {
        var bill = Bill(21m);

        bill.Lines.Should().ContainSingle().Which.Should().Match<ComputedLine>(l => l.Kind == BillLineKind.Water && l.Amount == 378m && l.Description.Contains("21 m³ × 18"));
        (bill.CurrentCharges, bill.PreviousBalance, bill.TotalDue).Should().Be((378m, 0m, 378m));
    }

    [Fact]
    public void WhatWasOwedBefore_IsAddedToTheTotal_ButIsNotAChargeOfThisBill()
    {
        var bill = Bill(21m, previous: 100m);

        bill.Lines.Select(l => (l.Kind, l.Amount)).Should().Equal((BillLineKind.Water, 378m), (BillLineKind.PreviousBalance, 100m));
        (bill.CurrentCharges, bill.PreviousBalance, bill.TotalDue).Should().Be((378m, 100m, 478m));
    }

    [Fact]
    public void ACredit_ReducesWhatIsDue_AndIsNamedAsACredit()
    {
        var bill = Bill(21m, previous: -50m);

        bill.Lines.Last().Description.Should().Be("Credit from previous balance");
        (bill.CurrentCharges, bill.TotalDue).Should().Be((378m, 328m));
    }

    [Fact]
    public void NoConsumption_StillPaysTheMinimumCharge()
    {
        var bill = Bill(0m);

        bill.Lines.Should().ContainSingle().Which.Description.Should().Be("Fixed charge (up to 10 m³)");
        bill.TotalDue.Should().Be(150m);
    }

    [Fact]
    public void BothMethods_FlowThroughTheSameBill()
    {
        Bill(21m, method: RateMethod.Progressive).CurrentCharges.Should().Be(150m + 11m * 18m);
    }

    [Fact]
    public void ALaterChargeIsJustAnotherStep()
    {
        var maintenance = new FixedChargeStep("Meter maintenance", 25m);

        var bill = BillCalculator.Compute(new BillInput(21m, RateMethod.WholeUsageBracket, Tiers, 100m),
            [new WaterChargeStep(), maintenance, new PreviousBalanceStep()]);

        bill.Lines.Select(l => l.Description).Should().Equal(bill.Lines[0].Description, "Meter maintenance", "Previous balance");
        (bill.CurrentCharges, bill.TotalDue).Should().Be((403m, 503m));
    }

    private sealed class FixedChargeStep(string description, decimal amount) : IBillStep
    {
        public void Apply(BillContext context) => context.Lines.Add(new ComputedLine(BillLineKind.Water, description, 1, amount, amount));
    }
}
