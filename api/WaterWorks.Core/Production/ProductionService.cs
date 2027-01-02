using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Readings;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Production;

public sealed record WaterSourceDto(Guid Id, string Name, WaterSourceKind Kind, Guid? ZoneId, string? ZoneName, string? BarangayName, string? Notes, bool IsActive);
public sealed record WaterSourceRequest(string? Name, WaterSourceKind Kind, Guid? ZoneId, string? Notes, bool IsActive = true);

/// <param name="SuggestedPrevious">The latest reading of an earlier month, to start from.</param>
public sealed record ProductionRow(Guid SourceId, string Name, WaterSourceKind Kind, string? ZoneName, decimal? SuggestedPrevious, decimal? PreviousReading, decimal? CurrentReading, decimal? Volume, DateOnly? ReadOn, string? Notes, string? RecordedBy);
public sealed record ProductionSheet(Guid PeriodId, string PeriodName, bool IsLocked, IReadOnlyList<ProductionRow> Rows);

/// <summary>Either the two readings, or the <paramref name="Volume"/> itself (a replaced meter, or an estimate); a volume given wins.</summary>
public sealed record ProductionRequest(decimal? PreviousReading, decimal? CurrentReading, decimal? Volume, DateOnly? ReadOn, string? Notes);

public interface IProductionService
{
    Task<IReadOnlyList<WaterSourceDto>> GetSourcesAsync(CancellationToken token);
    Task<WaterSourceDto> SaveSourceAsync(Guid? id, WaterSourceRequest request, CancellationToken token);
    Task<ProductionSheet> GetSheetAsync(Guid periodId, CancellationToken token);
    Task<ProductionSheet> RecordAsync(Guid periodId, Guid sourceId, ProductionRequest request, CancellationToken token);
    Task<ProductionSheet> ClearAsync(Guid periodId, Guid sourceId, CancellationToken token);
}

/// <summary>The water put into the network each billing month, by source and by zone meter: what the water balance compares the bills with.</summary>
public sealed class ProductionService(IUnitOfWorkService uow, ICurrentUser user, TimeProvider clock) : IProductionService
{
    private readonly WaterWorksContext db = uow.Context;
    private const decimal Most = 1_000_000_000m;

    public async Task<IReadOnlyList<WaterSourceDto>> GetSourcesAsync(CancellationToken token) =>
        await db.WaterSources.AsNoTracking().OrderBy(s => s.Kind).ThenBy(s => s.Name)
            .Select(s => new WaterSourceDto(s.Id, s.Name, s.Kind, s.ZoneId, s.Zone == null ? null : s.Zone.Name, s.Zone == null ? null : s.Zone.Barangay.Name, s.Notes, s.IsActive)).ToListAsync(token);

    public async Task<WaterSourceDto> SaveSourceAsync(Guid? id, WaterSourceRequest request, CancellationToken token)
    {
        var name = Text.Required(request.Name, "The name", 100);
        var notes = Text.Optional(request.Notes, "The note", 500);
        if (!Enum.IsDefined(request.Kind)) throw new RuleException("Choose whether it is a source or a zone meter.");
        if (request.Kind == WaterSourceKind.ZoneMeter && request.ZoneId is null) throw new RuleException("Choose the zone this meter measures.");
        if (request.ZoneId is { } zone && !await db.Zones.AnyAsync(z => z.Id == zone, token)) throw new RuleException("Choose a zone of this location.");

        var row = id is null ? new WaterSource { Id = Guid.CreateVersion7() } : await db.WaterSources.FirstOrDefaultAsync(s => s.Id == id, token) ?? throw new NotFoundException("The water source");
        if (await db.WaterSources.AnyAsync(s => s.Name == name && s.Id != row.Id, token)) throw new RuleException($"There is already a source or meter called {name}.");
        // Past months would be counted differently: what was a source would no longer add to the water produced.
        if (id is not null && (row.Kind != request.Kind || row.ZoneId != request.ZoneId) && await db.ProductionLogs.AnyAsync(l => l.WaterSourceId == row.Id, token))
            throw new RuleException("It already has recorded months, so its kind and zone can't change. Make it inactive and add a new one.");

        (row.Name, row.Kind, row.ZoneId, row.Notes, row.IsActive) = (name, request.Kind, request.ZoneId, notes, request.IsActive);
        if (id is null) db.WaterSources.Add(row);
        await uow.CommitChangesAsync("", token);
        return (await GetSourcesAsync(token)).Single(s => s.Id == row.Id);
    }

    public async Task<ProductionSheet> GetSheetAsync(Guid periodId, CancellationToken token)
    {
        var period = await PeriodAsync(periodId, token);
        var logs = await db.ProductionLogs.AsNoTracking().Where(l => l.BillingPeriodId == periodId).ToDictionaryAsync(l => l.WaterSourceId, token);
        var before = (await db.ProductionLogs.AsNoTracking().Where(l => l.CurrentReading != null && (l.BillingPeriod.Year < period.Year || (l.BillingPeriod.Year == period.Year && l.BillingPeriod.Month < period.Month)))
            .Select(l => new { l.WaterSourceId, l.BillingPeriod.Year, l.BillingPeriod.Month, l.CurrentReading }).ToListAsync(token))
            .GroupBy(l => l.WaterSourceId).ToDictionary(g => g.Key, g => g.OrderByDescending(l => (l.Year, l.Month)).First().CurrentReading);
        var rows = (await GetSourcesAsync(token)).Where(s => s.IsActive || logs.ContainsKey(s.Id)).Select(s =>
        {
            logs.TryGetValue(s.Id, out var log);
            return new ProductionRow(s.Id, s.Name, s.Kind, s.ZoneName, before.GetValueOrDefault(s.Id), log?.PreviousReading, log?.CurrentReading, log?.Volume, log?.ReadOn, log?.Notes, log?.RecordedBy);
        }).ToList();
        return new ProductionSheet(period.Id, period.Name, period.IsLocked, rows);
    }

    public async Task<ProductionSheet> RecordAsync(Guid periodId, Guid sourceId, ProductionRequest request, CancellationToken token)
    {
        await OpenPeriodAsync(periodId, token);
        if (!await db.WaterSources.AnyAsync(s => s.Id == sourceId, token)) throw new NotFoundException("The water source");
        foreach (var n in new[] { request.PreviousReading, request.CurrentReading, request.Volume })
            if (n is < 0 or > Most || (n is { } v && decimal.Round(v, 3) != v)) throw new RuleException("Readings and volumes must be 0 or more, with at most three decimals.");
        if (request.Volume is null && (request.PreviousReading is null || request.CurrentReading is null)) throw new RuleException("Enter both readings, or the volume.");
        if (request.Volume is null && request.CurrentReading < request.PreviousReading)
            throw new RuleException("The present reading is below the previous one. If the meter was replaced, enter the volume instead.");
        if (request.ReadOn > LocalClock.Today(clock)) throw new RuleException("The reading date can't be in the future.");

        var log = await db.ProductionLogs.FirstOrDefaultAsync(l => l.BillingPeriodId == periodId && l.WaterSourceId == sourceId, token);
        if (log is null) db.ProductionLogs.Add(log = new ProductionLog { Id = Guid.CreateVersion7(), BillingPeriodId = periodId, WaterSourceId = sourceId });
        log.PreviousReading = request.Volume is null ? request.PreviousReading : null;
        log.CurrentReading = request.CurrentReading;
        log.Volume = request.Volume ?? request.CurrentReading!.Value - request.PreviousReading!.Value;
        log.ReadOn = request.ReadOn;
        log.Notes = Text.Optional(request.Notes, "The note", 500);
        log.RecordedBy = user.Name ?? "Unknown";
        await uow.CommitChangesAsync("", token);
        return await GetSheetAsync(periodId, token);
    }

    public async Task<ProductionSheet> ClearAsync(Guid periodId, Guid sourceId, CancellationToken token)
    {
        await OpenPeriodAsync(periodId, token);
        var log = await db.ProductionLogs.FirstOrDefaultAsync(l => l.BillingPeriodId == periodId && l.WaterSourceId == sourceId, token) ?? throw new NotFoundException("The record");
        db.ProductionLogs.Remove(log);
        await uow.CommitChangesAsync("", token);
        return await GetSheetAsync(periodId, token);
    }

    private async Task<BillingPeriod> PeriodAsync(Guid id, CancellationToken token) =>
        await db.BillingPeriods.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, token) ?? throw new NotFoundException("The billing period");

    private async Task OpenPeriodAsync(Guid id, CancellationToken token)
    {
        var period = await PeriodAsync(id, token);
        if (period.IsLocked) throw new RuleException($"{period.Name} is locked. Unlock it to change the water produced.");
    }
}
