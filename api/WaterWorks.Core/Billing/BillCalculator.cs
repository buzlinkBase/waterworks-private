using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Billing;

public sealed record BillInput(decimal Consumption, RateMethod Method, IReadOnlyList<TariffTier> Tiers, decimal PreviousBalance, IReadOnlyList<DiscountInput>? Discounts = null, IReadOnlyList<PenaltyInput>? Penalties = null,
    decimal? FlatAmount = null, IReadOnlyList<SurchargeInput>? Surcharges = null);

public sealed record SurchargeInput(string Name, decimal Amount);

public sealed record ComputedLine(BillLineKind Kind, string Description, decimal Quantity, decimal Rate, decimal Amount, Guid? SourceLedgerEntryId = null);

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
        if (context.Input.FlatAmount is { } flat)
        {
            context.Lines.Add(new ComputedLine(BillLineKind.Water, "Flat rate", 1, flat, flat));
            return;
        }
        var result = TariffCalculator.Compute(context.Input.Method, context.Input.Tiers, context.Input.Consumption);
        context.Lines.AddRange(result.Lines.Select(l => new ComputedLine(BillLineKind.Water, l.Description, l.Quantity, l.Rate, l.Amount)));
    }
}

/// <summary>Fixed add-on charges (garbage, sewer, maintenance), one line each.</summary>
public sealed class SurchargeStep : IBillStep
{
    public void Apply(BillContext context)
    {
        foreach (var s in context.Input.Surcharges ?? [])
            context.Lines.Add(new ComputedLine(BillLineKind.Surcharge, s.Name, 1, s.Amount, s.Amount));
    }
}

/// <summary>What the consumer owed before this bill: shown on the bill, and part of the total due, but not a charge of this bill.</summary>
public sealed class PreviousBalanceStep : IBillStep
{
    public void Apply(BillContext context)
    {
        var previous = context.Input.PreviousBalance;
        if (previous == 0) return;
        context.Lines.Add(new ComputedLine(
            BillLineKind.PreviousBalance, previous > 0 ? "Previous balance" : "Credit from previous balance", 1, previous, previous));
    }
}

/// <summary>
/// Works a bill out from a consumption, a rate and the previous balance. A pure function: the same input
/// always gives the same bill, which is what lets it be tested against the client's real bills.
/// </summary>
public static class BillCalculator
{
    public static readonly IReadOnlyList<IBillStep> DefaultSteps = [new WaterChargeStep(), new DiscountStep(), new PenaltyStep(), new SurchargeStep(), new PreviousBalanceStep()];

    public static BillComputation Compute(BillInput input, IReadOnlyList<IBillStep>? steps = null)
    {
        var context = new BillContext(input);
        foreach (var step in steps ?? DefaultSteps) step.Apply(context);

        var charges = context.Lines.Where(l => l.Kind != BillLineKind.PreviousBalance).Sum(l => l.Amount);
        var previous = context.Lines.Where(l => l.Kind == BillLineKind.PreviousBalance).Sum(l => l.Amount);
        return new BillComputation(context.Lines, charges, previous, charges + previous);
    }
}
