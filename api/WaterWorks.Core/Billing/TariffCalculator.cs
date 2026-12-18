using System.Globalization;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Billing;

/// <summary>One step of a price list, as the calculator reads it (see <see cref="RateTier"/>).</summary>
public sealed record TariffTier(decimal? UpTo, decimal Rate, decimal FixedAmount);

/// <summary>One line of a charge, so a bill can say how its water charge was worked out (REQ-BIL-1).</summary>
public sealed record ChargeLine(string Description, decimal Quantity, decimal Rate, decimal Amount);

public sealed record TariffResult(decimal Total, IReadOnlyList<ChargeLine> Lines);

/// <summary>
/// Turns a consumption into a water charge. A pure function (no database, no clock): the same tiers and
/// consumption always give the same lines, which is what lets the bill be tested against the client's real
/// bills. Every line is rounded to the centavo, away from zero, and the total is the sum of the lines.
/// </summary>
public static class TariffCalculator
{
    public const string Unit = "m³";

    public static TariffResult Compute(RateMethod method, IReadOnlyList<TariffTier> tiers, decimal consumption)
    {
        if (consumption < 0) throw new RuleException("The consumption can't be negative.");
        var ordered = Validate(tiers);

        var lines = method switch
        {
            RateMethod.WholeUsageBracket => WholeUsage(ordered, consumption),
            RateMethod.Progressive => Progressive(ordered, consumption),
            _ => throw new RuleException("Unknown rate method."),
        };
        return new TariffResult(lines.Sum(l => l.Amount), lines);
    }

    /// <summary>
    /// Checks a price list and returns it in order. A list needs at least one tier, tiers must end at
    /// different volumes going up, the last one has no limit (or a big consumption would be unpriced), and
    /// no price is negative.
    /// </summary>
    public static IReadOnlyList<TariffTier> Validate(IReadOnlyList<TariffTier> tiers)
    {
        if (tiers.Count == 0) throw new RuleException("A price list needs at least one tier.");
        var ordered = tiers.OrderBy(t => t.UpTo ?? decimal.MaxValue).ToList();

        for (var i = 0; i < ordered.Count; i++)
        {
            var tier = ordered[i];
            var last = i == ordered.Count - 1;
            if (tier.Rate < 0 || tier.FixedAmount < 0) throw new RuleException("A rate or a fixed charge can't be negative.");
            if (tier.Rate != decimal.Round(tier.Rate, 4)) throw new RuleException("A rate can have at most four decimals.");
            if (tier.FixedAmount != decimal.Round(tier.FixedAmount, 2)) throw new RuleException("A fixed charge can have at most two decimals.");
            if (last && tier.UpTo is not null) throw new RuleException("The last tier must have no upper limit, so every consumption is priced.");
            if (!last && tier.UpTo is null) throw new RuleException("Only the last tier can have no upper limit.");
            if (tier.UpTo is <= 0) throw new RuleException("A tier must end above 0 m³.");
            if (i > 0 && tier.UpTo is { } up && ordered[i - 1].UpTo == up) throw new RuleException($"Two tiers end at {Number(up)} m³.");
        }
        return ordered;
    }

    // The whole volume is charged at the rate of the tier it falls in: the first tier it fits under.
    private static List<ChargeLine> WholeUsage(IReadOnlyList<TariffTier> tiers, decimal consumption)
    {
        var index = 0;
        while (index < tiers.Count - 1 && consumption > tiers[index].UpTo) index++;
        var tier = tiers[index];
        var range = Range(tiers, index);

        var lines = new List<ChargeLine>();
        if (tier.FixedAmount > 0) lines.Add(Fixed(tier, range));
        if (tier.Rate > 0) lines.Add(Volume(consumption, tier.Rate, range));
        return lines;
    }

    // Each tier prices only the volume inside it; a tier's fixed charge applies once the consumption reaches it.
    private static List<ChargeLine> Progressive(IReadOnlyList<TariffTier> tiers, decimal consumption)
    {
        var lines = new List<ChargeLine>();
        decimal from = 0;
        for (var i = 0; i < tiers.Count; i++)
        {
            var tier = tiers[i];
            var reached = i == 0 || consumption > from;
            if (!reached) break;

            var range = Range(tiers, i);
            if (tier.FixedAmount > 0) lines.Add(Fixed(tier, range));
            var top = tier.UpTo ?? consumption;
            var volume = Math.Max(0, Math.Min(consumption, top) - from);
            if (tier.Rate > 0 && volume > 0) lines.Add(Volume(volume, tier.Rate, range));

            if (tier.UpTo is not { } up) break;
            from = up;
        }
        return lines;
    }

    private static ChargeLine Fixed(TariffTier tier, string range) =>
        new($"Fixed charge ({range})", 1, tier.FixedAmount, tier.FixedAmount);

    private static ChargeLine Volume(decimal volume, decimal rate, string range) =>
        new($"{Number(volume)} {Unit} × {Number(rate)} ({range})", volume, rate, Money(volume * rate));

    private static decimal Money(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);

    private static string Range(IReadOnlyList<TariffTier> tiers, int index)
    {
        var from = index == 0 ? 0 : tiers[index - 1].UpTo!.Value;
        return tiers[index].UpTo is { } up
            ? (index == 0 ? $"up to {Number(up)} {Unit}" : $"over {Number(from)} to {Number(up)} {Unit}")
            : $"over {Number(from)} {Unit}";
    }

    private static string Number(decimal value) => value.ToString("0.####", CultureInfo.InvariantCulture);
}
