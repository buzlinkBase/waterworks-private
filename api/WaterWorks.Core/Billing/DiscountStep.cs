using Microsoft.EntityFrameworkCore;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Billing;

/// <summary>
/// A discount that is valid for a consumer on the bill date, as the bill needs it. The first five values
/// are all a plain discount needs; the rest are how the location shaped it. <see cref="Waives"/> are the
/// surcharges a consumer holding the discount is not charged (a garbage fee, for example). <see cref="ExemptsVat"/>: nor VAT.
/// </summary>
public sealed record DiscountInput(
    string Name, DiscountMethod Method, decimal Value, decimal? MaxConsumption, DateOnly? ValidTo,
    string? Code = null, DiscountBase AppliesTo = DiscountBase.WaterCharge, bool CanStack = true,
    decimal? MaxAmountPerBill = null, string? LabelTemplate = null,
    DiscountConsumptionRule ConsumptionRule = DiscountConsumptionRule.OnlyIfBillAtMost, IReadOnlyList<Guid>? Waives = null, bool ExemptsVat = false);

/// <summary>
/// Takes the valid discounts off the bill, each as its own negative line, in the order the location set. A
/// discount comes off the water charge, or the water charge and the surcharges. It never takes more than what is
/// left of its base, nor more than its own ceiling. A discount that doesn't stack is given only alone: which
/// one the consumer gets is settled before the steps run, by <see cref="DiscountChoice"/>. Penalties are never discounted. A consumption limit either keeps the discount
/// off a bill above it, or limits it to the water charge of the first cubic metres.
/// </summary>
public sealed class DiscountStep : IBillStep
{
    public void Apply(BillContext context)
    {
        var input = context.Input;
        if (input.Discounts is not { Count: > 0 } discounts) return;
        var water = context.Lines.Where(l => l.Kind == BillLineKind.Water).Sum(l => l.Amount);
        var surcharges = SurchargeStep.Lines(input, water, ChargePlan.NetWater(input, water)).Sum(l => l.Amount);

        foreach (var (d, amount) in Compute(input, water, surcharges, discounts))
        {
            var shown = d.Method == DiscountMethod.Percent ? $"{d.Value:0.##}%" : $"{d.Value:0.00}";
            var description = d.LabelTemplate is { } template
                ? LabelTemplate.Apply(template, new Dictionary<string, string> { ["name"] = d.Name, ["code"] = d.Code ?? string.Empty, ["value"] = shown })
                : d.Method == DiscountMethod.Percent ? $"{d.Name} ({shown})" : d.Name;
            context.Lines.Add(new ComputedLine(BillLineKind.Discount, description, 1, d.Value, -amount));
        }
    }

    /// <summary>What each discount takes off, in the order given. A discount takes from the water charge first, then from the surcharges, so a later one can't take the same money twice.</summary>
    internal static IReadOnlyList<(DiscountInput Discount, decimal Amount)> Compute(BillInput input, decimal water, decimal surcharges, IEnumerable<DiscountInput> discounts)
    {
        var taken = new List<(DiscountInput, decimal)>();
        var restWater = water;
        var restSurcharges = surcharges;
        var given = 0;

        foreach (var d in discounts)
        {
            if (ChargePlan.OverLimit(d, input)) continue;
            if (!d.CanStack && given > 0) continue;

            // Limited to the first cubic metres: only that part of the water charge can be discounted.
            var eligibleWater = Math.Min(restWater, EligibleWater(d, input, water));
            var left = d.AppliesTo == DiscountBase.WaterCharge ? eligibleWater : eligibleWater + restSurcharges;
            if (left <= 0) continue;

            var amount = d.Method == DiscountMethod.Percent
                ? Math.Round(left * d.Value / 100m, 2, MidpointRounding.AwayFromZero)
                : d.Value;
            amount = Math.Min(amount, left);
            if (d.MaxAmountPerBill is { } ceiling) amount = Math.Min(amount, ceiling);
            if (amount <= 0) continue;

            var fromWater = Math.Min(amount, restWater);
            restWater -= fromWater;
            restSurcharges -= amount - fromWater;
            given++;
            taken.Add((d, amount));
            if (!d.CanStack) break;
        }
        return taken;
    }

    /// <summary>The part of the water charge the discount's consumption rule allows. On a bill of several months each month is judged on its own.</summary>
    private static decimal EligibleWater(DiscountInput d, BillInput input, decimal water)
    {
        if (d.MaxConsumption is not { } max || input.FlatAmount is not null) return water;
        if (input.Parts is not { Count: > 1 } parts)
            return d.ConsumptionRule == DiscountConsumptionRule.FirstCubicMetersOnly ? WaterChargeOfFirst(input, water, max) : water;
        decimal Charge(decimal use) => input.Tiers.Count == 0 ? 0m : TariffCalculator.Compute(input.Method, input.Tiers, use).Total;
        return d.ConsumptionRule == DiscountConsumptionRule.FirstCubicMetersOnly
            ? parts.Sum(p => Charge(Math.Min(p.Consumption, max)))
            : parts.Where(p => p.Consumption <= max).Sum(p => Charge(p.Consumption));
    }

    /// <summary>The water charge of the first <paramref name="cubicMeters"/> of the consumption: what the bill would charge for that much water alone.</summary>
    private static decimal WaterChargeOfFirst(BillInput input, decimal water, decimal cubicMeters)
    {
        if (input.FlatAmount is not null || input.Tiers.Count == 0 || input.Consumption <= cubicMeters) return water;
        return TariffCalculator.Compute(input.Method, input.Tiers, cubicMeters).Total;
    }
}

/// <summary>
/// No double discount: a consumer with a discount that doesn't combine gets either it alone, another such one alone,
/// or all the ones that combine, whichever makes the lowest bill (surcharges and VAT included).
/// </summary>
public static class DiscountChoice
{
    /// <param name="chargesWith">The charges of the bill when only these discounts are given.</param>
    public static IReadOnlyList<DiscountInput>? Best(BillInput input, Func<IReadOnlyList<DiscountInput>, decimal> chargesWith)
    {
        if (input.Discounts is not { Count: > 1 } all || all.All(d => d.CanStack)) return input.Discounts;

        // In the location's order, so on a tie its first choice wins (MinBy keeps the first of equals).
        var eligible = all.Where(d => !ChargePlan.OverLimit(d, input)).ToList();
        var together = eligible.Where(d => d.CanStack).ToList();
        var options = eligible.Where(d => !d.CanStack || d == together[0]).Select(d => d.CanStack ? together : new List<DiscountInput> { d }).ToList();
        return options.Count == 0 ? [] : options.MinBy(chargesWith);
    }
}

/// <summary>What the discounts of a bill decide about its other charges, worked out once from the input so every step agrees.</summary>
public static class ChargePlan
{
    /// <summary>The bill uses more water than this discount allows (every month of it does, when it covers several), so it isn't given at all.</summary>
    public static bool OverLimit(DiscountInput d, BillInput input) =>
        d.ConsumptionRule == DiscountConsumptionRule.OnlyIfBillAtMost && d.MaxConsumption is { } max
        && (input.Parts is { Count: > 1 } parts ? parts.All(p => p.Consumption > max) : input.Consumption > max);

    /// <summary>The discounts whose conditions are met on this bill (the consumption limit, and not stacking after another), in billing order.</summary>
    public static IReadOnlyList<DiscountInput> Given(BillInput input)
    {
        var given = new List<DiscountInput>();
        foreach (var d in input.Discounts ?? [])
        {
            if (ChargePlan.OverLimit(d, input)) continue;
            if (!d.CanStack && given.Count > 0) continue;
            given.Add(d);
            if (!d.CanStack) break;
        }
        return given;
    }

    /// <summary>The surcharges this consumer is not charged because a discount they are given waives them.</summary>
    public static HashSet<Guid> Waived(BillInput input) => Given(input).SelectMany(d => d.Waives ?? []).ToHashSet();

    /// <summary>A discount given on this bill leaves VAT off it.</summary>
    public static bool VatExempt(BillInput input) => Given(input).Any(d => d.ExemptsVat);

    /// <summary>
    /// The water charge after the discounts that come off the water charge alone (what a surcharge "on the water charge after
    /// discounts" is taken from). Discounts that also come off the surcharges are left out, so there is no circle to work out.
    /// </summary>
    public static decimal NetWater(BillInput input, decimal water)
    {
        if (input.Surcharges is not { Count: > 0 } || input.Surcharges.All(s => s.Base != ChargeBase.NetWater)) return water;
        var waterOnly = (input.Discounts ?? []).Where(d => d.AppliesTo == DiscountBase.WaterCharge);
        return water - DiscountStep.Compute(input, water, 0m, waterOnly).Sum(t => t.Amount);
    }
}

/// <summary>The approved discounts of a set of consumers, so a bill run asks the database once.</summary>
public sealed class DiscountBook
{
    public const int ExpiryWarningDays = 30;
    private readonly ILookup<Guid, (DiscountEnrollment Enrollment, DiscountType Type)> _byConsumer;

    private DiscountBook(ILookup<Guid, (DiscountEnrollment, DiscountType)> byConsumer) => _byConsumer = byConsumer;

    public static async Task<DiscountBook> LoadAsync(WaterWorksContext db, IReadOnlyCollection<Guid> consumerIds, CancellationToken token)
    {
        var rows = await db.DiscountEnrollments.AsNoTracking().Include(e => e.DiscountType).ThenInclude(t => t.Waivers)
            .Where(e => e.EnrollmentState == EnrollmentStatus.Approved && e.DiscountType.IsActive && consumerIds.Contains(e.ConsumerId))
            .ToListAsync(token);
        return new DiscountBook(rows.ToLookup(e => e.ConsumerId, e => (e, e.DiscountType)));
    }

    private IEnumerable<(DiscountEnrollment Enrollment, DiscountType Type)> ValidOn(Guid consumerId, DateOnly date) =>
        _byConsumer[consumerId].Where(x => x.Enrollment.ValidFrom <= date && x.Enrollment.ValidTo >= date).Where(x => (x.Type.EffectiveFrom is null || x.Type.EffectiveFrom <= date) && (x.Type.EffectiveTo is null || x.Type.EffectiveTo >= date)).OrderBy(x => x.Type.SortOrder).ThenBy(x => x.Type.Name);

    public IReadOnlyList<DiscountInput> For(Guid consumerId, DateOnly billDate) =>
        ValidOn(consumerId, billDate).Select(x => new DiscountInput(x.Type.Name, x.Type.Method, x.Type.Value, x.Type.MaxConsumption, x.Enrollment.ValidTo, x.Type.Code, x.Type.AppliesTo, x.Type.CanStack, x.Type.MaxAmountPerBill, x.Type.LabelTemplate, x.Type.ConsumptionRule, x.Type.Waivers.Select(w => w.SurchargeId).ToList(), x.Enrollment.VatExempt ?? x.Type.ExemptsVat)).ToList();

    /// <summary>True when a discount applied to this bill ends within the warning window: time to renew.</summary>
    public bool EndsSoon(Guid consumerId, DateOnly billDate) =>
        ValidOn(consumerId, billDate).Any(x => x.Enrollment.ValidTo <= billDate.AddDays(ExpiryWarningDays));
}
