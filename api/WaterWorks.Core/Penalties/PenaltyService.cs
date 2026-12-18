using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Penalties;

public sealed record PenaltyRuleDto(bool IsEnabled, PenaltyMethod Method, decimal Value, int GraceDays, PenaltyRecurrence Recurrence, decimal? CapPercent);

public interface IPenaltyService
{
    Task<PenaltyRuleDto> GetAsync(CancellationToken token);
    Task<PenaltyRuleDto> SaveAsync(PenaltyRuleDto request, CancellationToken token);
}

/// <summary>The location's late-payment rule. One per location; off until the location sets and enables it.</summary>
public sealed class PenaltyService(WaterWorksContext db) : IPenaltyService
{
    private static readonly PenaltyRuleDto Off = new(false, PenaltyMethod.Percent, 0m, 0, PenaltyRecurrence.Once, null);

    public async Task<PenaltyRuleDto> GetAsync(CancellationToken token) =>
        await db.PenaltyRules.AsNoTracking().Select(r => new PenaltyRuleDto(r.IsEnabled, r.Method, r.Value, r.GraceDays, r.Recurrence, r.CapPercent)).FirstOrDefaultAsync(token) ?? Off;

    public async Task<PenaltyRuleDto> SaveAsync(PenaltyRuleDto request, CancellationToken token)
    {
        if (request.IsEnabled || request.Value != 0)
        {
            if (request.Method == PenaltyMethod.Percent && request.Value is <= 0 or > 100) throw new RuleException("A percentage must be more than 0 and at most 100.");
            if (request.Method == PenaltyMethod.Flat && request.Value <= 0) throw new RuleException("The amount must be more than 0.");
            if (decimal.Round(request.Value, 4) != request.Value) throw new RuleException("The value can have at most 4 decimals.");
        }
        if (request.GraceDays is < 0 or > 365) throw new RuleException("The grace days must be between 0 and 365.");
        if (request.CapPercent is <= 0 or > 1000) throw new RuleException("The cap must be more than 0 and at most 1000 percent of the bill, or empty for no cap.");

        var rule = await db.PenaltyRules.FirstOrDefaultAsync(token);
        if (rule is null) { rule = new PenaltyRule(); db.PenaltyRules.Add(rule); }
        rule.IsEnabled = request.IsEnabled; rule.Method = request.Method; rule.Value = request.Value;
        rule.GraceDays = request.GraceDays; rule.Recurrence = request.Recurrence; rule.CapPercent = request.CapPercent;
        await db.SaveChangesAsync(token);
        return await GetAsync(token);
    }
}
