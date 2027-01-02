using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.EarlyPayments;

public sealed record EarlyPaymentDto(Guid Id, string Name, bool IsEnabled, EarlyPaymentTiming Timing, int Lead, EarlyPaymentMethod Method, decimal Value,
    decimal? MaxAmount, Guid? ClassificationId, string? ClassificationName, DateOnly EffectiveFrom, DateOnly? EffectiveTo);

public sealed record EarlyPaymentRequest(string? Name, bool IsEnabled, EarlyPaymentTiming Timing, int Lead, EarlyPaymentMethod Method, decimal Value,
    decimal? MaxAmount, Guid? ClassificationId, DateOnly? EffectiveFrom, DateOnly? EffectiveTo);

public interface IEarlyPaymentService
{
    Task<IReadOnlyList<EarlyPaymentDto>> ListAsync(CancellationToken token);
    Task<EarlyPaymentDto> SaveAsync(Guid? id, EarlyPaymentRequest request, CancellationToken token);
}

/// <summary>The location's early payment incentives. A new location starts with one (see SeedDefaults).</summary>
public sealed class EarlyPaymentService(IUnitOfWorkService uow) : IEarlyPaymentService
{
    private const int MaxDays = 60;
    private const int MaxMonths = 24;
    private readonly WaterWorksContext db = uow.Context;

    public async Task<IReadOnlyList<EarlyPaymentDto>> ListAsync(CancellationToken token) =>
        await db.EarlyPaymentRules.AsNoTracking().OrderBy(r => r.Name)
            .Select(r => new EarlyPaymentDto(r.Id, r.Name, r.IsEnabled, r.Timing, r.Lead, r.Method, r.Value, r.MaxAmount,
                r.ClassificationId, r.Classification == null ? null : r.Classification.Name, r.EffectiveFrom, r.EffectiveTo))
            .ToListAsync(token);

    public async Task<EarlyPaymentDto> SaveAsync(Guid? id, EarlyPaymentRequest request, CancellationToken token)
    {
        var name = Text.Required(request.Name, "The name", 100);
        if (!Enum.IsDefined(request.Timing) || !Enum.IsDefined(request.Method)) throw new RuleException("Choose what is rewarded and how.");
        if (request.Timing == EarlyPaymentTiming.BeforeDueDate && request.Lead is < 0 or > MaxDays) throw new RuleException($"The days before the due date must be between 0 and {MaxDays}.");
        if (request.Timing == EarlyPaymentTiming.MonthsAhead && request.Lead is < 1 or > MaxMonths) throw new RuleException($"The months ahead must be between 1 and {MaxMonths}.");
        if (request.Value <= 0) throw new RuleException("The incentive must be more than 0.");
        if (request.Method == EarlyPaymentMethod.Percent && request.Value > 100) throw new RuleException("A percentage can be at most 100.");
        if (decimal.Round(request.Value, 2) != request.Value) throw new RuleException("The value can have at most 2 decimals.");
        if (request.EffectiveFrom is not { } from) throw new RuleException("Choose the first bill date it is for.");
        Limits.Check(null, request.MaxAmount, from, request.EffectiveTo);
        if (request.ClassificationId is { } k && !await db.Classifications.AnyAsync(c => c.Id == k, token)) throw new RuleException("That classification doesn't exist.");

        var rule = id is null ? new EarlyPaymentRule { Id = Guid.CreateVersion7() }
            : await db.EarlyPaymentRules.FirstOrDefaultAsync(r => r.Id == id, token) ?? throw new NotFoundException("The incentive");
        if (await db.EarlyPaymentRules.AnyAsync(r => r.Name == name && r.Id != rule.Id, token)) throw new RuleException($"There is already an incentive named {name}.");
        if (id is null) db.EarlyPaymentRules.Add(rule);

        rule.Name = name; rule.IsEnabled = request.IsEnabled; rule.Timing = request.Timing; rule.Lead = request.Lead;
        rule.Method = request.Method; rule.Value = request.Value; rule.MaxAmount = request.MaxAmount;
        rule.ClassificationId = request.ClassificationId; rule.EffectiveFrom = from; rule.EffectiveTo = request.EffectiveTo;
        await uow.CommitChangesAsync("", token);
        return (await ListAsync(token)).First(r => r.Id == rule.Id);
    }
}
