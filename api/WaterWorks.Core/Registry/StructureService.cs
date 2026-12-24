using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Registry;

public interface IStructureService
{
    Task<IReadOnlyList<BarangayDto>> GetBarangaysAsync(CancellationToken token);
    Task<BarangayDto> SaveBarangayAsync(Guid? id, BarangayRequest request, CancellationToken token);
    Task<IReadOnlyList<ZoneDto>> GetZonesAsync(Guid? barangayId, CancellationToken token);
    Task<ZoneDto> SaveZoneAsync(Guid? id, ZoneRequest request, CancellationToken token);
    Task<IReadOnlyList<RouteDto>> GetRoutesAsync(Guid? zoneId, CancellationToken token);
    Task<RouteDto> SaveRouteAsync(Guid? id, RouteRequest request, CancellationToken token);
}

/// <summary>
/// Barangay &gt; Zone &gt; Route. Nothing here is deleted: a place that is no longer used is made inactive,
/// so consumers and past bills keep pointing at it. A place with active children or consumers cannot be
/// made inactive, and nothing new can be added under an inactive place.
/// </summary>
public sealed class StructureService(IUnitOfWorkService uow) : IStructureService
{
    private readonly WaterWorksContext db = uow.Context;

    public async Task<IReadOnlyList<BarangayDto>> GetBarangaysAsync(CancellationToken token)
    {
        var zoneCounts = await db.Zones.GroupBy(z => z.BarangayId).Select(g => new { Id = g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Id, x => x.N, token);
        var rows = await db.Barangays.AsNoTracking().OrderBy(x => x.Name).ToListAsync(token);
        return rows.Select(x => new BarangayDto(x.Id, x.Code, x.Name, x.IsActive, zoneCounts.GetValueOrDefault(x.Id))).ToList();
    }

    public async Task<BarangayDto> SaveBarangayAsync(Guid? id, BarangayRequest request, CancellationToken token)
    {
        var code = Text.Code(request.Code, "Code");
        var name = Text.Required(request.Name, "Name", 100);
        var row = id is null ? new Barangay() : await db.Barangays.FirstOrDefaultAsync(x => x.Id == id, token) ?? throw new NotFoundException("The barangay");
        if (await db.Barangays.AnyAsync(x => x.Code == code && x.Id != row.Id, token)) throw new RuleException($"A barangay with code {code} already exists.");

        if (id is not null && row.IsActive && !request.IsActive
            && await db.Zones.AnyAsync(z => z.BarangayId == row.Id && z.IsActive, token))
            throw new RuleException("This barangay still has active zones. Make them inactive first.");

        row.Code = code; row.Name = name; row.IsActive = request.IsActive;
        if (id is null) db.Barangays.Add(row);
        await uow.CommitChangesAsync("", token);
        return new BarangayDto(row.Id, row.Code, row.Name, row.IsActive, await db.Zones.CountAsync(z => z.BarangayId == row.Id, token));
    }

    public async Task<IReadOnlyList<ZoneDto>> GetZonesAsync(Guid? barangayId, CancellationToken token)
    {
        var routeCounts = await db.Routes.GroupBy(r => r.ZoneId).Select(g => new { Id = g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Id, x => x.N, token);
        var query = db.Zones.AsNoTracking().Include(z => z.Barangay).AsQueryable();
        if (barangayId is not null) query = query.Where(z => z.BarangayId == barangayId);
        var rows = await query.OrderBy(z => z.Barangay.Name).ThenBy(z => z.Name).ToListAsync(token);
        return rows.Select(z => new ZoneDto(z.Id, z.BarangayId, z.Barangay.Name, z.Code, z.Name, z.IsActive, routeCounts.GetValueOrDefault(z.Id))).ToList();
    }

    public async Task<ZoneDto> SaveZoneAsync(Guid? id, ZoneRequest request, CancellationToken token)
    {
        var code = Text.Code(request.Code, "Code");
        var name = Text.Required(request.Name, "Name", 100);
        var barangay = await db.Barangays.FirstOrDefaultAsync(x => x.Id == request.BarangayId, token) ?? throw new RuleException("Choose the barangay of this zone.");
        var row = id is null ? new Zone() : await db.Zones.FirstOrDefaultAsync(x => x.Id == id, token) ?? throw new NotFoundException("The zone");
        if (await db.Zones.AnyAsync(x => x.BarangayId == barangay.Id && x.Code == code && x.Id != row.Id, token))
            throw new RuleException($"Barangay {barangay.Name} already has a zone with code {code}.");
        if ((id is null || row.BarangayId != barangay.Id) && !barangay.IsActive)
            throw new RuleException("This barangay is inactive. Make it active before adding or moving a zone into it.");

        if (id is not null && row.BarangayId != barangay.Id && await db.Consumers.AnyAsync(c => c.ZoneId == row.Id, token))
            throw new RuleException("A zone with consumers cannot be moved to another barangay.");
        if (id is not null && row.IsActive && !request.IsActive && await db.Routes.AnyAsync(r => r.ZoneId == row.Id && r.IsActive, token))
            throw new RuleException("This zone still has active routes. Make them inactive first.");

        row.BarangayId = barangay.Id; row.Code = code; row.Name = name; row.IsActive = request.IsActive;
        if (id is null) db.Zones.Add(row);
        await uow.CommitChangesAsync("", token);
        return new ZoneDto(row.Id, barangay.Id, barangay.Name, row.Code, row.Name, row.IsActive, await db.Routes.CountAsync(r => r.ZoneId == row.Id, token));
    }

    public async Task<IReadOnlyList<RouteDto>> GetRoutesAsync(Guid? zoneId, CancellationToken token)
    {
        var consumerCounts = await db.Consumers.GroupBy(c => c.RouteId).Select(g => new { Id = g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Id, x => x.N, token);
        var query = db.Routes.AsNoTracking().Include(r => r.Zone).ThenInclude(z => z.Barangay).AsQueryable();
        if (zoneId is not null) query = query.Where(r => r.ZoneId == zoneId);
        var rows = await query.OrderBy(r => r.Zone.Barangay.Name).ThenBy(r => r.Zone.Name).ThenBy(r => r.Name).ToListAsync(token);
        return rows.Select(r => new RouteDto(r.Id, r.ZoneId, r.Zone.Name, r.Zone.BarangayId, r.Zone.Barangay.Name, r.Code, r.Name, r.IsActive, consumerCounts.GetValueOrDefault(r.Id))).ToList();
    }

    public async Task<RouteDto> SaveRouteAsync(Guid? id, RouteRequest request, CancellationToken token)
    {
        var code = Text.Code(request.Code, "Code");
        var name = Text.Required(request.Name, "Name", 100);
        var zone = await db.Zones.Include(z => z.Barangay).FirstOrDefaultAsync(x => x.Id == request.ZoneId, token) ?? throw new RuleException("Choose the zone of this route.");
        var row = id is null ? new Route() : await db.Routes.FirstOrDefaultAsync(x => x.Id == id, token) ?? throw new NotFoundException("The route");
        if (await db.Routes.AnyAsync(x => x.ZoneId == zone.Id && x.Code == code && x.Id != row.Id, token))
            throw new RuleException($"Zone {zone.Name} already has a route with code {code}.");
        if ((id is null || row.ZoneId != zone.Id) && !zone.IsActive)
            throw new RuleException("This zone is inactive. Make it active before adding or moving a route into it.");

        if (id is not null && row.ZoneId != zone.Id && await db.Consumers.AnyAsync(c => c.RouteId == row.Id, token))
            throw new RuleException("A route with consumers cannot be moved to another zone.");
        if (id is not null && row.IsActive && !request.IsActive && await db.Consumers.AnyAsync(c => c.RouteId == row.Id && c.ConsumerState != ConsumerStatus.Closed, token))
            throw new RuleException("This route still has consumers. Move them to another route first.");

        row.ZoneId = zone.Id; row.Code = code; row.Name = name; row.IsActive = request.IsActive;
        if (id is null) db.Routes.Add(row);
        await uow.CommitChangesAsync("", token);
        return new RouteDto(row.Id, zone.Id, zone.Name, zone.BarangayId, zone.Barangay.Name, row.Code, row.Name, row.IsActive, await db.Consumers.CountAsync(c => c.RouteId == row.Id, token));
    }
}
