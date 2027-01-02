using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Core.Rates;
using WaterWorks.Domain.Entities;
using WaterWorks.Domain.Setup;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Charges;

public interface IChargesService
{
    Task<Terminology> GetTerminologyAsync(CancellationToken token);
    Task<Terminology> SaveTerminologyAsync(Terminology request, CancellationToken token);
    Task<ChargePreview> PreviewAsync(ChargePreviewRequest request, CancellationToken token);
}

/// <summary>What the setup of charges needs beyond each kind's own list: the location's words, presets, and a try-out bill.</summary>
public sealed class ChargesService(IUnitOfWorkService uow, TimeProvider clock) : IChargesService
{
    private readonly WaterWorksContext db = uow.Context;

    private const int MaxWord = 40;

    public async Task<Terminology> GetTerminologyAsync(CancellationToken token)
    {
        var rows = await db.LocationSettings.AsNoTracking()
            .Where(s => s.Key == SettingKeys.LabelPenalty || s.Key == SettingKeys.LabelDiscount || s.Key == SettingKeys.LabelSurcharge)
            .ToDictionaryAsync(s => s.Key, s => s.Value, token);
        var d = Terminology.Default;
        return new(Pick(rows, SettingKeys.LabelPenalty, d.Penalty), Pick(rows, SettingKeys.LabelDiscount, d.Discount), Pick(rows, SettingKeys.LabelSurcharge, d.Surcharge));
    }

    private static string Pick(Dictionary<string, string> rows, string key, string fallback) =>
        rows.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v) ? v : fallback;

    public async Task<Terminology> SaveTerminologyAsync(Terminology request, CancellationToken token)
    {
        var words = new Dictionary<string, string>
        {
            [SettingKeys.LabelPenalty] = Text.Required(request.Penalty, "The word for penalties", MaxWord),
            [SettingKeys.LabelDiscount] = Text.Required(request.Discount, "The word for discounts", MaxWord),
            [SettingKeys.LabelSurcharge] = Text.Required(request.Surcharge, "The word for surcharges", MaxWord),
        };
        var rows = await db.LocationSettings.Where(s => words.Keys.Contains(s.Key)).ToListAsync(token);
        foreach (var (key, value) in words)
        {
            var row = rows.FirstOrDefault(r => r.Key == key);
            if (row is null) db.LocationSettings.Add(new LocationSetting { Key = key, Value = value, Description = "What this location calls this kind of charge." });
            else row.Value = value;
        }
        await uow.CommitChangesAsync("", token);
        return await GetTerminologyAsync(token);
    }

    public async Task<ChargePreview> PreviewAsync(ChargePreviewRequest request, CancellationToken token)
    {
        if (request.Consumption < 0) throw new RuleException("The consumption can't be negative.");
        var date = request.Date ?? LocalClock.Today(clock);
        var classification = await db.Classifications.AsNoTracking().FirstOrDefaultAsync(c => c.Id == request.ClassificationId, token)
            ?? throw new RuleException("Choose a classification to try the bill on.");

        var book = await RateBook.LoadAsync(db, date, token);
        // Price lists can be per meter size. Use the size asked for; otherwise a list for any size, otherwise the first size that has one.
        var sizes = (await db.RateTiers.AsNoTracking()
            .Where(t => t.ClassificationId == classification.Id && t.MeterSize != null && t.RateSet.IsActive && t.RateSet.EffectiveFrom <= date && (t.RateSet.EffectiveTo == null || t.RateSet.EffectiveTo >= date))
            .Select(t => t.MeterSize!).Distinct().ToListAsync(token)).OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToList();
        ResolvedRate? rate = null;
        string? size = null;
        foreach (var candidate in Text.Clean(request.MeterSize) is { } asked ? new string?[] { asked } : new string?[] { null }.Concat(sizes))
        {
            rate = book.TryResolve(new RatingKey(Guid.Empty, classification.Id, Guid.Empty, Guid.Empty, Guid.Empty, candidate));
            if (rate is not null) { size = candidate; break; }
        }
        if (rate is null)
            throw new RuleException($"No location-wide rate has a price list for {classification.Name}{(request.MeterSize is null ? "" : $" with a {request.MeterSize} meter")} on {date:yyyy-MM-dd}. Set the rates first.");

        // Surcharges: the saved active ones in force, minus the one being edited, plus the draft.
        var surcharges = (await db.Surcharges.AsNoTracking().Where(s => s.IsActive && s.Id != request.EditingId).OrderBy(s => s.SortOrder).ThenBy(s => s.Name).ToListAsync(token))
            .Where(s => (s.ClassificationId is null || s.ClassificationId == classification.Id) && InWindow(s.EffectiveFrom, s.EffectiveTo, date))
            .Select(s => new SurchargeInput(s.Name, s.Amount, s.Method, s.MinAmount, s.MaxAmount, s.Id, s.Base, IsVat: s.IsVat)).ToList();
        if (request.DraftSurcharge is { } ds)
        {
            if (ds.Method == SurchargeMethod.Percent ? ds.Amount is <= 0 or > 100 : ds.Amount <= 0) throw new RuleException("Give the surcharge an amount or percentage to try it.");
            if (InWindow(ds.EffectiveFrom, ds.EffectiveTo, date) && (ds.ClassificationId is null || ds.ClassificationId == classification.Id))
                surcharges.Add(new SurchargeInput(Text.Clean(ds.Name) ?? "New surcharge", ds.Amount, ds.Method, ds.MinAmount, ds.MaxAmount, request.EditingId ?? Guid.NewGuid(), ds.Base,
                    IsVat: request.EditingId is { } editing && await db.Surcharges.AnyAsync(s => s.Id == editing && s.IsVat, token)));
        }

        // Discounts: every active type in force, as if the consumer held them all, in the order billing takes them.
        var types = await db.DiscountTypes.AsNoTracking().Include(t => t.Waivers).Where(t => !request.WithoutDiscounts && t.IsActive && t.Id != request.EditingId).ToListAsync(token);
        var discounts = types.Where(t => InWindow(t.EffectiveFrom, t.EffectiveTo, date))
            .Select(t => (t.SortOrder, t.Name, Input: new DiscountInput(t.Name, t.Method, t.Value, t.MaxConsumption, null, t.Code, t.AppliesTo, t.CanStack, t.MaxAmountPerBill, t.LabelTemplate, t.ConsumptionRule, t.Waivers.Select(w => w.SurchargeId).ToList(), t.ExemptsVat))).ToList();
        if (request.DraftDiscount is { } dd && InWindow(dd.EffectiveFrom, dd.EffectiveTo, date))
        {
            if (dd.Value <= 0) throw new RuleException("Give the discount a value to try it.");
            var label = LabelTemplate.Clean(dd.LabelTemplate, LabelTemplate.DiscountTokens);
            var name = Text.Clean(dd.Name) ?? "New discount";
            discounts.Add((dd.SortOrder, name, new DiscountInput(name, dd.Method, dd.Value, dd.MaxConsumption, null, Text.Clean(dd.Code), dd.AppliesTo, dd.CanStack, dd.MaxAmountPerBill, label, dd.ConsumptionRule, dd.WaivedSurchargeIds, dd.ExemptsVat)));
        }

        // Penalties: each enabled type in force, priced on one overdue bill of the given unpaid amount.
        var penalties = new List<PenaltyInput>();
        if (request.OverdueAmount > 0)
        {
            var rules = (await db.PenaltyRules.AsNoTracking().Where(r => r.IsEnabled && r.Id != request.EditingId).OrderBy(r => r.SortOrder).ThenBy(r => r.Name).ToListAsync(token)).ToList();
            if (request.DraftPenalty is { } dp)
            {
                if (dp.Value <= 0) throw new RuleException("Give the penalty an amount or percentage to try it.");
                rules.Add(new PenaltyRule
                {
                    Id = Guid.NewGuid(), Name = Text.Clean(dp.Name) ?? "New penalty", Method = dp.Method, Value = dp.Value, GraceDays = dp.GraceDays, Recurrence = dp.Recurrence,
                    CapPercent = dp.CapPercent, MinAmount = dp.MinAmount, MaxAmount = dp.MaxAmount, ClassificationId = dp.ClassificationId, EffectiveFrom = dp.EffectiveFrom,
                    EffectiveTo = dp.EffectiveTo, LabelTemplate = LabelTemplate.Clean(dp.LabelTemplate, LabelTemplate.PenaltyTokens),
                });
            }
            foreach (var rule in rules.Where(r => InWindow(r.EffectiveFrom, r.EffectiveTo, date) && (r.ClassificationId is null || r.ClassificationId == classification.Id)))
                if (PenaltyBook.Price(rule, request.OverdueAmount, request.OverdueAmount, 0m, "B-00000001") is { } priced)
                    penalties.Add(new PenaltyInput(Guid.Empty, priced.Description, priced.Amount, rule.Id));
        }

        var computation = BillCalculator.Compute(new BillInput(request.Consumption, rate.Method, rate.Tiers, 0m,
            discounts.OrderBy(x => x.SortOrder).ThenBy(x => x.Name).Select(x => x.Input).ToList(), penalties, null, surcharges));
        return new(computation.Lines.Select(l => new PreviewLine(l.Kind.ToString(), l.Description, l.Amount)).ToList(), computation.CurrentCharges, rate.RateSetName, size, sizes);
    }

    private static bool InWindow(DateOnly? from, DateOnly? to, DateOnly date) => (from is null || from <= date) && (to is null || to >= date);
}
