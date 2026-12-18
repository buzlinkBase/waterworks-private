using Microsoft.EntityFrameworkCore;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Billing;

/// <summary>A discount that is valid for a consumer on the bill date, as the bill needs to know it.</summary>
public sealed record DiscountInput(string Name, DiscountMethod Method, decimal Value, decimal? MaxConsumption, DateOnly? ValidTo);

/// <summary>Takes the valid discounts off the water charge, each as its own negative line. Never more than the charge.</summary>
public sealed class DiscountStep : IBillStep
{
    public void Apply(BillContext context)
    {
        if (context.Input.Discounts is not { Count: > 0 } discounts) return;
        var remaining = context.Lines.Where(l => l.Kind == BillLineKind.Water).Sum(l => l.Amount);

        foreach (var d in discounts)
        {
            if (remaining <= 0) break;
            if (d.MaxConsumption is { } max && context.Input.Consumption > max) continue;
            var amount = d.Method == DiscountMethod.Percent
                ? Math.Round(remaining * d.Value / 100m, 2, MidpointRounding.AwayFromZero)
                : d.Value;
            amount = Math.Min(amount, remaining);
            if (amount <= 0) continue;
            remaining -= amount;
            var label = d.Method == DiscountMethod.Percent ? $"{d.Value:0.##}%" : null;
            context.Lines.Add(new ComputedLine(BillLineKind.Discount, label is null ? d.Name : $"{d.Name} ({label})", 1, d.Value, -amount));
        }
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
        var rows = await db.DiscountEnrollments.AsNoTracking().Include(e => e.DiscountType)
            .Where(e => e.EnrollmentState == EnrollmentStatus.Approved && e.DiscountType.IsActive && consumerIds.Contains(e.ConsumerId))
            .ToListAsync(token);
        return new DiscountBook(rows.ToLookup(e => e.ConsumerId, e => (e, e.DiscountType)));
    }

    private IEnumerable<(DiscountEnrollment Enrollment, DiscountType Type)> ValidOn(Guid consumerId, DateOnly date) =>
        _byConsumer[consumerId].Where(x => x.Enrollment.ValidFrom <= date && x.Enrollment.ValidTo >= date).OrderBy(x => x.Type.Name);

    public IReadOnlyList<DiscountInput> For(Guid consumerId, DateOnly billDate) =>
        ValidOn(consumerId, billDate).Select(x => new DiscountInput(x.Type.Name, x.Type.Method, x.Type.Value, x.Type.MaxConsumption, x.Enrollment.ValidTo)).ToList();

    /// <summary>True when a discount applied to this bill ends within the warning window: time to renew.</summary>
    public bool EndsSoon(Guid consumerId, DateOnly billDate) =>
        ValidOn(consumerId, billDate).Any(x => x.Enrollment.ValidTo <= billDate.AddDays(ExpiryWarningDays));
}
