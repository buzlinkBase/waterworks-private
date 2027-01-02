using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Maintenance;

public sealed record AssetRequest(string? Code, string? Name, AssetKind Kind, AssetCondition Condition, Guid? ZoneId = null, string? Address = null, decimal? Latitude = null, decimal? Longitude = null,
    string? Specification = null, string? Manufacturer = null, string? SerialNo = null, DateOnly? InstalledOn = null, int? LifeYears = null, decimal? Cost = null, string? Notes = null, bool IsActive = true);

/// <param name="Jobs">All its jobs that were done, with what they cost in all.</param>
public sealed record AssetDto(Guid Id, string Code, string Name, AssetKind Kind, AssetCondition Condition, Guid? ZoneId, string? ZoneName, string? Address, decimal? Latitude, decimal? Longitude,
    string? Specification, string? Manufacturer, string? SerialNo, DateOnly? InstalledOn, int? LifeYears, decimal? Cost, string? Notes, bool IsActive,
    int OpenJobs, int Jobs, int Failures, decimal RepairCost, DateTime? LastJobAt, DateOnly? NextCareOn);

public sealed record AssetQuery(string? Search = null, AssetKind? Kind = null, AssetCondition? Condition = null, Guid? ZoneId = null, bool All = false);

public interface IAssetService
{
    Task<IReadOnlyList<AssetDto>> SearchAsync(AssetQuery query, CancellationToken token);
    Task<AssetDto> GetAsync(Guid id, CancellationToken token);
    Task<AssetDto> SaveAsync(Guid? id, AssetRequest request, CancellationToken token);
}

/// <summary>The pumps, tanks, valves and mains that are looked after, with how often each broke and what that cost.</summary>
public sealed class AssetService(IUnitOfWorkService uow) : IAssetService
{
    private readonly WaterWorksContext db = uow.Context;

    public async Task<IReadOnlyList<AssetDto>> SearchAsync(AssetQuery q, CancellationToken token)
    {
        var rows = db.Assets.AsNoTracking().Include(a => a.Zone).AsQueryable();
        if (!q.All) rows = rows.Where(a => a.IsActive);
        if (Text.Clean(q.Search) is { } s) rows = rows.Where(a => a.Code.Contains(s) || a.Name.Contains(s) || (a.Address != null && a.Address.Contains(s)) || (a.SerialNo != null && a.SerialNo.Contains(s)));
        if (q.Kind is { } kind) rows = rows.Where(a => a.Kind == kind);
        if (q.Condition is { } condition) rows = rows.Where(a => a.Condition == condition);
        if (q.ZoneId is { } zone) rows = rows.Where(a => a.ZoneId == zone);
        return await ToDtosAsync(await rows.OrderBy(a => a.Kind).ThenBy(a => a.Code).ToListAsync(token), token);
    }

    public async Task<AssetDto> GetAsync(Guid id, CancellationToken token) =>
        (await ToDtosAsync([await db.Assets.AsNoTracking().Include(a => a.Zone).FirstOrDefaultAsync(a => a.Id == id, token) ?? throw new NotFoundException("The asset")], token)).Single();

    private async Task<List<AssetDto>> ToDtosAsync(List<Asset> rows, CancellationToken token)
    {
        var ids = rows.Select(a => a.Id).ToList();
        var jobs = (await db.JobOrders.AsNoTracking().Where(j => j.AssetId != null && ids.Contains(j.AssetId!.Value)).Select(j => new { Asset = j.AssetId!.Value, j.JobState, j.Kind, j.ActualCost, j.DoneAt }).ToListAsync(token)).ToLookup(j => j.Asset);
        var care = (await db.MaintenancePlans.AsNoTracking().Where(p => p.IsActive && p.AssetId != null && ids.Contains(p.AssetId!.Value)).Select(p => new { Asset = p.AssetId!.Value, p.NextDueOn }).ToListAsync(token)).ToLookup(p => p.Asset);
        return rows.Select(a =>
        {
            var done = jobs[a.Id].Where(j => j.JobState is JobOrderStatus.Done or JobOrderStatus.Closed).ToList();
            return new AssetDto(a.Id, a.Code, a.Name, a.Kind, a.Condition, a.ZoneId, a.Zone?.Name, a.Address, a.Latitude, a.Longitude, a.Specification, a.Manufacturer, a.SerialNo, a.InstalledOn, a.LifeYears, a.Cost, a.Notes, a.IsActive,
                jobs[a.Id].Count(j => JobTargets.IsOpen(j.JobState)), done.Count, done.Count(j => j.Kind == JobOrderKind.Corrective), done.Sum(j => j.ActualCost), Times.Utc(done.Max(j => j.DoneAt)),
                care[a.Id].Any() ? care[a.Id].Min(p => p.NextDueOn) : null);
        }).ToList();
    }

    public async Task<AssetDto> SaveAsync(Guid? id, AssetRequest r, CancellationToken token)
    {
        var (code, name) = (Text.Code(r.Code, "Code", 30), Text.Required(r.Name, "Name", 200));
        if (!Enum.IsDefined(r.Kind)) throw new RuleException("Choose what kind of asset it is.");
        if (!Enum.IsDefined(r.Condition)) throw new RuleException("Choose its condition.");
        if (r.Cost is < 0 || (r.Cost is { } cost && decimal.Round(cost, 2) != cost)) throw new RuleException("The cost must be 0 or more, with at most two decimals.");
        if (r.LifeYears is < 1 or > 200) throw new RuleException("The expected life must be from 1 to 200 years.");
        if (r.Latitude is < -90 or > 90 || r.Longitude is < -180 or > 180 || r.Latitude is null != r.Longitude is null) throw new RuleException("The place on the map is not valid. Set it again, or clear it.");
        if (r.ZoneId is { } zone && !await db.Zones.AnyAsync(z => z.Id == zone, token)) throw new RuleException("Choose a zone of this location.");
        var (address, spec, maker, serial, notes) = (Text.Optional(r.Address, "The address", 300), Text.Optional(r.Specification, "The size and material", 200), Text.Optional(r.Manufacturer, "The maker", 100),
            Text.Optional(r.SerialNo, "The serial number", 100), Text.Optional(r.Notes, "The note", 1000));

        var row = id is null ? new Asset { Id = Guid.CreateVersion7() } : await db.Assets.FirstOrDefaultAsync(a => a.Id == id, token) ?? throw new NotFoundException("The asset");
        if (await db.Assets.AnyAsync(a => a.Code == code && a.Id != row.Id, token)) throw new RuleException($"An asset with code {code} already exists.");
        if (id is not null && row.IsActive && !r.IsActive)
        {
            if (await db.JobOrders.AnyAsync(j => j.AssetId == row.Id && JobTargets.Open.Contains(j.JobState), token)) throw new RuleException("This asset still has open jobs. Finish or cancel them first.");
            if (await db.MaintenancePlans.AnyAsync(p => p.AssetId == row.Id && p.IsActive, token)) throw new RuleException("This asset still has a maintenance schedule. Turn the schedule off first.");
        }
        (row.Code, row.Name, row.Kind, row.Condition, row.ZoneId, row.Address, row.Latitude, row.Longitude) = (code, name, r.Kind, r.Condition, r.ZoneId, address, r.Latitude, r.Longitude);
        (row.Specification, row.Manufacturer, row.SerialNo, row.InstalledOn, row.LifeYears, row.Cost, row.Notes, row.IsActive) = (spec, maker, serial, r.InstalledOn, r.LifeYears, r.Cost, notes, r.IsActive);
        if (id is null) db.Assets.Add(row);
        await uow.CommitChangesAsync("", token);
        return await GetAsync(row.Id, token);
    }
}
