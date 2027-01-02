using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Penalties;

public sealed record PenaltyDto(
    Guid Id, string Name, bool IsEnabled, PenaltyMethod Method, decimal Value, int GraceDays, PenaltyRecurrence Recurrence, decimal? CapPercent,
    decimal? MinAmount, decimal? MaxAmount, Guid? ClassificationId, string? ClassificationName, DateOnly? EffectiveFrom, DateOnly? EffectiveTo,
    string? LabelTemplate, int SortOrder);

public sealed record PenaltyRequest(
    string? Name, bool IsEnabled, PenaltyMethod Method, decimal Value, int GraceDays, PenaltyRecurrence Recurrence, decimal? CapPercent = null,
    decimal? MinAmount = null, decimal? MaxAmount = null, Guid? ClassificationId = null, DateOnly? EffectiveFrom = null, DateOnly? EffectiveTo = null,
    string? LabelTemplate = null, int SortOrder = 0);

public interface IPenaltyService
{
    Task<IReadOnlyList<PenaltyDto>> ListAsync(CancellationToken token);
    Task<PenaltyDto> SaveAsync(Guid? id, PenaltyRequest request, CancellationToken token);
    Task<PenaltyDto> CloneAsync(Guid id, CancellationToken token);
}

/// <summary>
/// The location's late-payment penalties: any number of named types, each with its own amount, grace days, repeat
/// rule, window and scope. A new location starts with one (see SeedDefaults).
/// </summary>
public sealed class PenaltyService(IUnitOfWorkService uow) : IPenaltyService
{
    private readonly WaterWorksContext db = uow.Context;

    public async Task<IReadOnlyList<PenaltyDto>> ListAsync(CancellationToken token) =>
        await db.PenaltyRules.AsNoTracking().OrderBy(r => r.SortOrder).ThenBy(r => r.Name)
            .Select(r => new PenaltyDto(r.Id, r.Name, r.IsEnabled, r.Method, r.Value, r.GraceDays, r.Recurrence, r.CapPercent, r.MinAmount, r.MaxAmount,
                r.ClassificationId, r.Classification == null ? null : r.Classification.Name, r.EffectiveFrom, r.EffectiveTo, r.LabelTemplate, r.SortOrder))
            .ToListAsync(token);

    /// <summary>The rules a penalty must meet whatever is stored around it. Presets are held to the same ones.</summary>
    public static (string Name, string? Label) Check(PenaltyRequest request)
    {
        var name = Text.Required(request.Name, "The name", 100);
        if (request.Method == PenaltyMethod.Percent && request.Value is <= 0 or > 100) throw new RuleException("A percentage must be more than 0 and at most 100.");
        if (request.Method == PenaltyMethod.Flat && request.Value <= 0) throw new RuleException("The amount must be more than 0.");
        if (decimal.Round(request.Value, 4) != request.Value) throw new RuleException("The value can have at most 4 decimals.");
        if (request.GraceDays is < 0 or > 365) throw new RuleException("The grace days must be between 0 and 365.");
        if (request.CapPercent is <= 0 or > 1000) throw new RuleException("The cap must be more than 0 and at most 1000 percent of the bill, or empty for no cap.");
        Limits.Check(request.MinAmount, request.MaxAmount, request.EffectiveFrom, request.EffectiveTo);
        return (name, LabelTemplate.Clean(request.LabelTemplate, LabelTemplate.PenaltyTokens));
    }

    /// <summary>Checks the request and writes it on the penalty. The import uses it too.</summary>
    public static void Apply(PenaltyRule rule, PenaltyRequest request)
    {
        var (name, label) = Check(request);
        rule.Name = name; rule.IsEnabled = request.IsEnabled; rule.Method = request.Method; rule.Value = request.Value;
        rule.GraceDays = request.GraceDays; rule.Recurrence = request.Recurrence; rule.CapPercent = request.CapPercent;
        rule.MinAmount = request.MinAmount; rule.MaxAmount = request.MaxAmount; rule.ClassificationId = request.ClassificationId;
        rule.EffectiveFrom = request.EffectiveFrom; rule.EffectiveTo = request.EffectiveTo; rule.LabelTemplate = label; rule.SortOrder = request.SortOrder;
    }

    public async Task<PenaltyDto> SaveAsync(Guid? id, PenaltyRequest request, CancellationToken token)
    {
        var name = Check(request).Name;
        if (request.ClassificationId is { } k && !await db.Classifications.AnyAsync(c => c.Id == k, token)) throw new RuleException("That classification doesn't exist.");

        PenaltyRule rule;
        if (id is null) { rule = new PenaltyRule { Id = Guid.CreateVersion7() }; db.PenaltyRules.Add(rule); }
        else rule = await db.PenaltyRules.FirstOrDefaultAsync(r => r.Id == id, token) ?? throw new NotFoundException("The penalty");
        if (await db.PenaltyRules.AnyAsync(r => r.Name == name && r.Id != rule.Id, token)) throw new RuleException($"There is already a penalty named {name}.");

        Apply(rule, request);
        await uow.CommitChangesAsync("", token);
        return (await ListAsync(token)).First(r => r.Id == rule.Id);
    }

    /// <summary>A copy, turned off, to change into a variation without starting from an empty form.</summary>
    public async Task<PenaltyDto> CloneAsync(Guid id, CancellationToken token)
    {
        var source = await db.PenaltyRules.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, token) ?? throw new NotFoundException("The penalty");
        var names = (await db.PenaltyRules.AsNoTracking().Select(r => r.Name).ToListAsync(token)).ToHashSet();
        var copy = new PenaltyRule
        {
            Id = Guid.CreateVersion7(), Name = Limits.CopyName(source.Name, names), IsEnabled = false, Method = source.Method, Value = source.Value,
            GraceDays = source.GraceDays, Recurrence = source.Recurrence, CapPercent = source.CapPercent, MinAmount = source.MinAmount, MaxAmount = source.MaxAmount,
            ClassificationId = source.ClassificationId, EffectiveFrom = source.EffectiveFrom, EffectiveTo = source.EffectiveTo, LabelTemplate = source.LabelTemplate, SortOrder = source.SortOrder,
        };
        db.PenaltyRules.Add(copy);
        await uow.CommitChangesAsync("", token);
        return (await ListAsync(token)).First(r => r.Id == copy.Id);
    }
}
