using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Surcharges;

public sealed record SurchargeDto(
    Guid Id, string Name, SurchargeMethod Method, decimal Amount, decimal? MinAmount, decimal? MaxAmount, Guid? ClassificationId, string? ClassificationName,
    DateOnly? EffectiveFrom, DateOnly? EffectiveTo, int SortOrder, bool IsActive, ChargeBase Base = ChargeBase.Water, bool IsVat = false);

public sealed record SurchargeRequest(
    string? Name, decimal Amount, Guid? ClassificationId, bool IsActive, SurchargeMethod Method = SurchargeMethod.Fixed,
    decimal? MinAmount = null, decimal? MaxAmount = null, DateOnly? EffectiveFrom = null, DateOnly? EffectiveTo = null, int SortOrder = 0, ChargeBase Base = ChargeBase.Water);

public interface ISurchargeService
{
    Task<IReadOnlyList<SurchargeDto>> ListAsync(CancellationToken token);
    Task<SurchargeDto> SaveAsync(Guid? id, SurchargeRequest request, CancellationToken token);
    Task<SurchargeDto> CloneAsync(Guid id, CancellationToken token);
}

public sealed class SurchargeService(IUnitOfWorkService uow) : ISurchargeService
{
    private readonly WaterWorksContext db = uow.Context;

    public async Task<IReadOnlyList<SurchargeDto>> ListAsync(CancellationToken token) =>
        await db.Surcharges.AsNoTracking().OrderBy(s => s.SortOrder).ThenBy(s => s.Name)
            .Select(s => new SurchargeDto(s.Id, s.Name, s.Method, s.Amount, s.MinAmount, s.MaxAmount, s.ClassificationId, s.Classification == null ? null : s.Classification.Name,
                s.EffectiveFrom, s.EffectiveTo, s.SortOrder, s.IsActive, s.Base, s.IsVat)).ToListAsync(token);

    /// <summary>The rules a surcharge must meet whatever is stored around it. Presets are held to the same ones.</summary>
    public static (string Name, decimal? Min, decimal? Max) Check(SurchargeRequest request)
    {
        var name = Text.Required(request.Name, "The name", 100);
        if (request.Method == SurchargeMethod.Percent)
        {
            if (request.Amount is <= 0 or > 100 || decimal.Round(request.Amount, 4) != request.Amount) throw new RuleException("A percentage must be more than 0 and at most 100, with at most four decimals.");
        }
        else if (request.Method == SurchargeMethod.PerCubicMeter)
        {
            if (request.Amount <= 0 || decimal.Round(request.Amount, 4) != request.Amount) throw new RuleException("The amount for each cubic metre must be more than 0, with at most four decimals.");
        }
        else if (request.Amount <= 0 || decimal.Round(request.Amount, 2) != request.Amount) throw new RuleException("The amount must be more than 0, with at most two decimals.");
        var (min, max) = request.Method == SurchargeMethod.Percent ? (request.MinAmount, request.MaxAmount) : (null, null);
        Limits.Check(min, max, request.EffectiveFrom, request.EffectiveTo);
        return (name, min, max);
    }

    /// <summary>Checks the request and writes it on the surcharge. The import uses it too.</summary>
    public static void Apply(Surcharge s, SurchargeRequest request)
    {
        var (name, min, max) = Check(request);
        s.Name = name; s.Method = request.Method; s.Amount = request.Amount; s.MinAmount = min; s.MaxAmount = max;
        s.EffectiveFrom = request.EffectiveFrom; s.EffectiveTo = request.EffectiveTo; s.SortOrder = request.SortOrder;
        s.ClassificationId = request.ClassificationId; s.IsActive = request.IsActive;
        s.Base = request.Method == SurchargeMethod.Percent ? request.Base : ChargeBase.Water;
    }

    public async Task<SurchargeDto> SaveAsync(Guid? id, SurchargeRequest request, CancellationToken token)
    {
        var name = Check(request).Name;
        if (request.ClassificationId is { } k && !await db.Classifications.AnyAsync(c => c.Id == k, token)) throw new RuleException("That classification doesn't exist.");

        var isNew = id is null;
        var s = isNew ? new Surcharge { Id = Guid.CreateVersion7() }
            : await db.Surcharges.FirstOrDefaultAsync(x => x.Id == id, token) ?? throw new NotFoundException("The surcharge");
        if (await db.Surcharges.AnyAsync(x => x.Name == name && x.Id != s.Id, token)) throw new RuleException($"There is already a surcharge named {name}.");
        if (s.IsVat && request.ClassificationId is not null) throw new RuleException($"{s.Name} is for every consumer. To leave someone out, mark that consumer VAT exempt.");
        if (s.IsVat && request.Method != SurchargeMethod.Percent) throw new RuleException($"{s.Name} must be a percentage.");
        if (isNew) db.Surcharges.Add(s);
        Apply(s, request);
        await uow.CommitChangesAsync("", token);
        return (await ListAsync(token)).First(x => x.Id == s.Id);
    }

    /// <summary>A copy, turned off, to change into a variation without starting from an empty form.</summary>
    public async Task<SurchargeDto> CloneAsync(Guid id, CancellationToken token)
    {
        var source = await db.Surcharges.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, token) ?? throw new NotFoundException("The surcharge");
        var names = (await db.Surcharges.AsNoTracking().Select(x => x.Name).ToListAsync(token)).ToHashSet();
        var copy = Limits.CopyName(source.Name, names);
        var s = new Surcharge
        {
            Id = Guid.CreateVersion7(), Name = copy, Method = source.Method, Amount = source.Amount, MinAmount = source.MinAmount, MaxAmount = source.MaxAmount,
            EffectiveFrom = source.EffectiveFrom, EffectiveTo = source.EffectiveTo, ClassificationId = source.ClassificationId, SortOrder = source.SortOrder, IsActive = false, Base = source.Base,
        };
        db.Surcharges.Add(s);
        await uow.CommitChangesAsync("", token);
        return (await ListAsync(token)).First(x => x.Id == s.Id);
    }
}

/// <summary>The active surcharges, read once for a bill run.</summary>
public sealed class SurchargeBook(IReadOnlyList<Surcharge> all)
{
    public static async Task<SurchargeBook> LoadAsync(WaterWorksContext db, CancellationToken token) =>
        new(await db.Surcharges.AsNoTracking().Where(s => s.IsActive).OrderBy(s => s.SortOrder).ThenBy(s => s.Name).ToListAsync(token));

    /// <summary>VAT alone, for a charge for water outside the monthly bill.</summary>
    public SurchargeBook VatOnly() => new(all.Where(s => s.IsVat).ToList());

    /// <summary>The surcharges of this consumer's bill: VAT is a line of 0.00 when the consumer is exempt.</summary>
    public IReadOnlyList<SurchargeInput> For(Consumer consumer, DateOnly billDate) => For(consumer.ClassificationId, billDate, consumer.VatExempt);

    /// <summary>The surcharges for a consumer of this classification, on a bill with this bill date (null: any date).</summary>
    public IReadOnlyList<SurchargeInput> For(Guid classificationId, DateOnly? billDate = null, bool vatExempt = false) =>
        all.Where(s => s.ClassificationId is null || s.ClassificationId == classificationId)
            .Where(s => billDate is not { } d || ((s.EffectiveFrom is null || s.EffectiveFrom <= d) && (s.EffectiveTo is null || s.EffectiveTo >= d)))
            .Select(s => new SurchargeInput(s.Name, s.Amount, s.Method, s.MinAmount, s.MaxAmount, s.Id, s.Base, Exempt: s.IsVat && vatExempt, IsVat: s.IsVat)).ToList();
}
