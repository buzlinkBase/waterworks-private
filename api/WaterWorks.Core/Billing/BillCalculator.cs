using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Billing;

public sealed record BillInput(decimal Consumption, RateMethod Method, IReadOnlyList<TariffTier> Tiers, decimal PreviousBalance, IReadOnlyList<DiscountInput>? Discounts = null, IReadOnlyList<PenaltyInput>? Penalties = null,
    decimal? FlatAmount = null, IReadOnlyList<SurchargeInput>? Surcharges = null, IReadOnlyList<ConsumerChargeInput>? ConsumerCharges = null,
    IReadOnlyList<EarlyPaymentInput>? EarlyPayments = null, IReadOnlyList<UsagePart>? Parts = null);

/// <summary>One month's water on a bill that covers several, each priced on its own.</summary>
public sealed record UsagePart(string Label, decimal Consumption);

/// <summary>
/// A surcharge as the bill needs it: a fixed amount, a percentage of the water charge (with an optional floor and ceiling), or an amount
/// for each cubic metre. <paramref name="Id"/> is what a discount names when it waives the surcharge. <paramref name="Exempt"/>: this
/// consumer doesn't pay it, and the bill says so with a line of 0.00. <paramref name="IsVat"/>: a discount may exempt the bill from it.
/// </summary>
public sealed record SurchargeInput(string Name, decimal Amount, SurchargeMethod Method = SurchargeMethod.Fixed, decimal? Min = null, decimal? Max = null, Guid? Id = null, ChargeBase Base = ChargeBase.Water, bool Exempt = false, bool IsVat = false);

/// <summary>A charge set for this consumer, already worked out for this bill: its line reads, for example, "Installment (3 of 6)".</summary>
public sealed record ConsumerChargeInput(Guid Id, string Description, decimal Amount);

public sealed record ComputedLine(BillLineKind Kind, string Description, decimal Quantity, decimal Rate, decimal Amount, Guid? SourceLedgerEntryId = null, Guid? PenaltyRuleId = null, Guid? ConsumerChargeId = null, bool IsVat = false);

/// <summary>The bill as worked out: every line, the charges of this bill, what was owed before, and the total due.</summary>
public sealed record BillComputation(IReadOnlyList<ComputedLine> Lines, decimal CurrentCharges, decimal PreviousBalance, decimal TotalDue);

/// <summary>What the steps read and write while a bill is worked out.</summary>
public sealed class BillContext(BillInput input)
{
    public BillInput Input { get; } = input;
    public List<ComputedLine> Lines { get; } = [];
}

/// <summary>One step of the bill: it adds the lines it is responsible for. Later charges (surcharges, discounts, penalties) are more steps.</summary>
public interface IBillStep
{
    void Apply(BillContext context);
}

/// <summary>The water charge of the consumption, from the rate's price list.</summary>
public sealed class WaterChargeStep : IBillStep
{
    public void Apply(BillContext context)
    {
        if (context.Input.Parts is { Count: > 1 } parts)
            foreach (var part in parts)
                context.Lines.AddRange(LinesOf(context.Input, part.Consumption).Select(l => l with { Description = $"{part.Label}: {l.Description}" }));
        else context.Lines.AddRange(LinesOf(context.Input, context.Input.Consumption));
    }

    private static IEnumerable<ComputedLine> LinesOf(BillInput input, decimal consumption) =>
        input.FlatAmount is { } flat
            ? [new ComputedLine(BillLineKind.Water, "Flat rate", 1, flat, flat)]
            : TariffCalculator.Compute(input.Method, input.Tiers, consumption).Lines.Select(l => new ComputedLine(BillLineKind.Water, l.Description, l.Quantity, l.Rate, l.Amount));
}

/// <summary>
/// Add-on charges (garbage, sewer, VAT, power), one line each: a fixed amount, a percentage of the water charge (before or after
/// discounts), or an amount for each cubic metre. A surcharge a discount of this bill waives is left off.
/// </summary>
public sealed class SurchargeStep : IBillStep
{
    public void Apply(BillContext context)
    {
        var water = context.Lines.Where(l => l.Kind == BillLineKind.Water).Sum(l => l.Amount);
        foreach (var line in Lines(context.Input, water, ChargePlan.NetWater(context.Input, water))) context.Lines.Add(line);
    }

    /// <summary>The surcharge lines for a given water charge. Also what a discount on "water and surcharges" is taken from.</summary>
    public static IReadOnlyList<ComputedLine> Lines(BillInput input, decimal water, decimal netWater)
    {
        var lines = new List<ComputedLine>();
        var waived = ChargePlan.Waived(input);
        var vatExempt = ChargePlan.VatExempt(input);
        foreach (var s in input.Surcharges ?? [])
        {
            if (s.Exempt || (s.IsVat && vatExempt)) { lines.Add(new ComputedLine(BillLineKind.Surcharge, $"{s.Name} (exempt)", 1, 0m, 0m, IsVat: s.IsVat)); continue; }
            if (s.Id is { } id && waived.Contains(id)) continue;
            if (s.Method == SurchargeMethod.Fixed) { lines.Add(new ComputedLine(BillLineKind.Surcharge, s.Name, 1, s.Amount, s.Amount, IsVat: s.IsVat)); continue; }
            if (s.Method == SurchargeMethod.PerCubicMeter)
            {
                var perMeter = Math.Round(input.Consumption * s.Amount, 2, MidpointRounding.AwayFromZero);
                if (perMeter > 0) lines.Add(new ComputedLine(BillLineKind.Surcharge, $"{s.Name} ({input.Consumption:0.##} m³ × {s.Amount:0.##})", input.Consumption, s.Amount, perMeter));
                continue;
            }
            var amount = Math.Round((s.Base == ChargeBase.NetWater ? netWater : water) * s.Amount / 100m, 2, MidpointRounding.AwayFromZero);
            if (s.Min is { } min) amount = Math.Max(amount, min);
            if (s.Max is { } max) amount = Math.Min(amount, max);
            if (amount <= 0) continue;
            lines.Add(new ComputedLine(BillLineKind.Surcharge, $"{s.Name} ({s.Amount:0.##}%)", 1, s.Amount, amount, IsVat: s.IsVat));
        }
        return lines;
    }
}

/// <summary>The charges set for this consumer (installments, promissory notes), one line each. What each line says and its amount are worked out before the bill.</summary>
public sealed class ConsumerChargeStep : IBillStep
{
    public void Apply(BillContext context)
    {
        foreach (var c in context.Input.ConsumerCharges ?? [])
            context.Lines.Add(new ComputedLine(BillLineKind.ConsumerCharge, c.Description, 1, c.Amount, c.Amount, ConsumerChargeId: c.Id));
    }
}

/// <summary>What the consumer owed before this bill: shown on the bill, and part of the total due, but not a charge of this bill.</summary>
public sealed class PreviousBalanceStep : IBillStep
{
    /// <summary>What the line is called: money owed from before, or money held in advance (an advance payment or a credit memo).</summary>
    public static string Label(decimal previous) => previous > 0 ? "Previous balance" : "Advance payment or credit";

    public void Apply(BillContext context)
    {
        var previous = context.Input.PreviousBalance;
        if (previous == 0) return;
        context.Lines.Add(new ComputedLine(
            BillLineKind.PreviousBalance, Label(previous), 1, previous, previous));
    }
}

/// <summary>
/// Works a bill out from a consumption, a rate and the previous balance. A pure function: the same input
/// always gives the same bill, which is what lets it be tested against the client's real bills.
/// </summary>
public static class BillCalculator
{
    public static readonly IReadOnlyList<IBillStep> DefaultSteps = [new WaterChargeStep(), new DiscountStep(), new PenaltyStep(), new SurchargeStep(), new ConsumerChargeStep(), new EarlyPaymentStep(), new PreviousBalanceStep()];

    public static BillComputation Compute(BillInput input, IReadOnlyList<IBillStep>? steps = null)
    {
        var discounts = DiscountChoice.Best(input, option => Work(input with { Discounts = option }, steps).CurrentCharges);
        return Work(input with { Discounts = discounts }, steps);
    }

    private static BillComputation Work(BillInput input, IReadOnlyList<IBillStep>? steps)
    {
        var context = new BillContext(input);
        foreach (var step in steps ?? DefaultSteps) step.Apply(context);

        var charges = context.Lines.Where(l => l.Kind != BillLineKind.PreviousBalance).Sum(l => l.Amount);
        var previous = context.Lines.Where(l => l.Kind == BillLineKind.PreviousBalance).Sum(l => l.Amount);
        // VAT reads right after the water. It is worked out later, as a discount can lower it, so only its place changes.
        var lines = context.Lines.OrderBy(l => l.Kind == BillLineKind.Water ? 0 : l.IsVat ? 1 : 2).ToList();
        return new BillComputation(lines, charges, previous, charges + previous);
    }
}
