using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Tests.Rates;

/// <summary>
/// Golden tests: the expected amounts are worked out by hand from the price list below, so a rule change
/// that moves a bill fails here first. Tiers: up to 10 m³ a fixed 150.00, then 18.00, 20.00 and 25.00 a m³.
/// </summary>
public class TariffCalculatorTests
{
    private static readonly TariffTier[] Residential =
    [
        new(10, 0m, 150m),
        new(20, 18m, 0m),
        new(30, 20m, 0m),
        new(null, 25m, 0m),
    ];

    [Theory]
    [InlineData(0, 150.00)]    // the minimum charge covers the first 10 m³, even none
    [InlineData(10, 150.00)]
    [InlineData(11, 198.00)]   // the whole 11 m³ at 18.00
    [InlineData(20, 360.00)]
    [InlineData(21, 420.00)]   // the whole 21 m³ at 20.00
    [InlineData(30, 600.00)]
    [InlineData(31, 775.00)]   // the whole 31 m³ at 25.00
    [InlineData(100, 2500.00)]
    public void WholeUsageBracket_ChargesTheWholeVolumeAtTheRateOfItsTier(decimal consumption, decimal expected)
    {
        TariffCalculator.Compute(RateMethod.WholeUsageBracket, Residential, consumption).Total.Should().Be(expected);
    }

    [Theory]
    [InlineData(0, 150.00)]
    [InlineData(10, 150.00)]
    [InlineData(11, 168.00)]   // 150 + 1 × 18
    [InlineData(20, 330.00)]   // 150 + 10 × 18
    [InlineData(21, 350.00)]   // 330 + 1 × 20
    [InlineData(30, 530.00)]   // 330 + 10 × 20
    [InlineData(31, 555.00)]   // 530 + 1 × 25
    [InlineData(100, 2280.00)] // 530 + 70 × 25
    public void Progressive_ChargesEachBlockOnlyForTheVolumeInsideIt(decimal consumption, decimal expected)
    {
        TariffCalculator.Compute(RateMethod.Progressive, Residential, consumption).Total.Should().Be(expected);
    }

    [Fact]
    public void AFractionOfACubicMetre_FallsInTheTierItIsUnder()
    {
        // 10.5 m³ is over 10, so it is in the second tier: 10.5 × 18.00.
        TariffCalculator.Compute(RateMethod.WholeUsageBracket, Residential, 10.5m).Total.Should().Be(189.00m);
        TariffCalculator.Compute(RateMethod.Progressive, Residential, 10.5m).Total.Should().Be(159.00m);
    }

    [Fact]
    public void EveryLineIsRoundedToTheCentavo_AwayFromZero_AndTheTotalIsTheirSum()
    {
        TariffTier[] oddRate = [new(null, 18.125m, 0m)];

        var result = TariffCalculator.Compute(RateMethod.WholeUsageBracket, oddRate, 3m); // 54.375

        result.Lines.Should().ContainSingle().Which.Amount.Should().Be(54.38m);
        result.Total.Should().Be(54.38m);
    }

    [Fact]
    public void TheLines_SayHowTheChargeWasWorkedOut()
    {
        var whole = TariffCalculator.Compute(RateMethod.WholeUsageBracket, Residential, 25m);
        whole.Lines.Should().ContainSingle().Which.Should().Match<ChargeLine>(l =>
            l.Quantity == 25 && l.Rate == 20 && l.Amount == 500 && l.Description.Contains("over 20 to 30 m³"));

        var progressive = TariffCalculator.Compute(RateMethod.Progressive, Residential, 25m);
        progressive.Lines.Select(l => l.Amount).Should().Equal(150m, 180m, 100m);
        progressive.Lines[0].Description.Should().Be("Fixed charge (up to 10 m³)");
        progressive.Lines[2].Description.Should().Be("5 m³ × 20 (over 20 to 30 m³)");
    }

    [Fact]
    public void ATierWithBothAFixedChargeAndARate_AddsThem()
    {
        TariffTier[] tiers = [new(10, 0m, 100m), new(null, 12m, 30m)];

        TariffCalculator.Compute(RateMethod.WholeUsageBracket, tiers, 15m).Total.Should().Be(210m); // 30 + 15 × 12
        TariffCalculator.Compute(RateMethod.Progressive, tiers, 15m).Total.Should().Be(190m);       // 100 + 30 + 5 × 12
    }

    [Fact]
    public void ANegativeConsumption_IsRefused()
    {
        var act = () => TariffCalculator.Compute(RateMethod.Progressive, Residential, -1);
        act.Should().Throw<RuleException>();
    }

    [Theory]
    [MemberData(nameof(BrokenPriceLists))]
    public void ABrokenPriceList_IsRefusedWithAReason(TariffTier[] tiers, string reason)
    {
        var act = () => TariffCalculator.Validate(tiers);
        act.Should().Throw<RuleException>().WithMessage($"*{reason}*");
    }

    public static IEnumerable<object[]> BrokenPriceLists() =>
    [
        [Array.Empty<TariffTier>(), "at least one tier"],
        [new[] { new TariffTier(10, 1m, 0m) }, "last tier must have no upper limit"],
        [new[] { new TariffTier(null, 1m, 0m), new TariffTier(null, 2m, 0m) }, "Only the last tier"],
        [new[] { new TariffTier(10, 1m, 0m), new TariffTier(10, 2m, 0m), new TariffTier(null, 3m, 0m) }, "end at 10"],
        [new[] { new TariffTier(null, -1m, 0m) }, "negative"],
        [new[] { new TariffTier(null, 1.00001m, 0m) }, "four decimals"],
        [new[] { new TariffTier(null, 1m, 0.005m) }, "two decimals"],
        [new[] { new TariffTier(0, 1m, 0m), new TariffTier(null, 1m, 0m) }, "above 0"],
    ];

    [Fact]
    public void TheTiersMayArriveInAnyOrder()
    {
        var shuffled = new[] { Residential[3], Residential[0], Residential[2], Residential[1] };

        TariffCalculator.Compute(RateMethod.WholeUsageBracket, shuffled, 21m).Total.Should().Be(420m);
    }
}
