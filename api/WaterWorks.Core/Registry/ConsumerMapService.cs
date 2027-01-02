using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Registry;

/// <summary>A route with the zone and barangay it belongs to.</summary>
public sealed record MapRoute(Guid Id, string Name, Guid ZoneId, string ZoneName, Guid BarangayId, string BarangayName);

public sealed record MapClassification(Guid Id, string Name);

/// <summary>A consumer on the map. Both coordinates are null when its place is not recorded.</summary>
public sealed record MapConsumer(Guid Id, string AccountNo, string Name, string? Address, string State, Guid ClassificationId, Guid RouteId, int Sequence, decimal? Latitude, decimal? Longitude);

/// <param name="Routes">Every route that has consumers, in the order of the structure.</param>
/// <param name="Classifications">Every classification, used or not, in the order of the setup, so each keeps its color on the map.</param>
/// <param name="Consumers">Everyone who isn't closed, in walking order within their route.</param>
public sealed record ConsumerMap(IReadOnlyList<MapRoute> Routes, IReadOnlyList<MapClassification> Classifications, IReadOnlyList<MapConsumer> Consumers);

public sealed record PlaceConsumerRequest(decimal? Latitude, decimal? Longitude);

public interface IConsumerMapService
{
    Task<ConsumerMap> GetAsync(CancellationToken token);

    /// <summary>Puts one consumer on the map, or moves it, and changes nothing else about it.</summary>
    Task PlaceAsync(Guid consumerId, PlaceConsumerRequest request, CancellationToken token);
}

/// <summary>Where the consumers are. Barangays, zones and routes have no coordinates of their own: the map draws them from their consumers.</summary>
public sealed class ConsumerMapService(IUnitOfWorkService uow) : IConsumerMapService
{
    private readonly WaterWorksContext db = uow.Context;

    public async Task<ConsumerMap> GetAsync(CancellationToken token)
    {
        var consumers = await db.Consumers.AsNoTracking().Where(c => c.ConsumerState != ConsumerStatus.Closed)
            .OrderBy(c => c.Sequence).ThenBy(c => c.AccountNo)
            .Select(c => new { c.Id, c.AccountNo, c.Name, c.Address, c.ConsumerState, c.ClassificationId, c.RouteId, c.Sequence, c.Latitude, c.Longitude }).ToListAsync(token);
        var used = consumers.Select(c => c.RouteId).ToHashSet();
        var routes = await db.Routes.AsNoTracking()
            .OrderBy(r => r.Zone.Barangay.Name).ThenBy(r => r.Zone.SortOrder).ThenBy(r => r.Zone.Name).ThenBy(r => r.SortOrder).ThenBy(r => r.Name)
            .Select(r => new MapRoute(r.Id, r.Name, r.ZoneId, r.Zone.Name, r.Zone.BarangayId, r.Zone.Barangay.Name)).ToListAsync(token);

        var classifications = await db.Classifications.AsNoTracking().OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
            .Select(c => new MapClassification(c.Id, c.Name)).ToListAsync(token);

        return new ConsumerMap(routes.Where(r => used.Contains(r.Id)).ToList(), classifications, consumers.Select(c =>
        {
            var (latitude, longitude) = PlaceOf(c.Latitude, c.Longitude);
            return new MapConsumer(c.Id, c.AccountNo, c.Name, c.Address, c.ConsumerState.ToString(), c.ClassificationId, c.RouteId, c.Sequence, latitude, longitude);
        }).ToList());
    }

    /// <summary>Half a place is no place, and 0, 0 (in the sea off Africa) is what an empty place looks like in some old lists.</summary>
    internal static (decimal? Latitude, decimal? Longitude) PlaceOf(decimal? latitude, decimal? longitude) =>
        latitude is null || longitude is null || (latitude == 0 && longitude == 0) ? (null, null) : (latitude, longitude);

    public async Task PlaceAsync(Guid consumerId, PlaceConsumerRequest request, CancellationToken token)
    {
        if (request.Latitude is not { } latitude || request.Longitude is not { } longitude) throw new RuleException("Enter both the latitude and the longitude.");
        if (latitude is < -90 or > 90) throw new RuleException("Latitude must be between -90 and 90.");
        if (longitude is < -180 or > 180) throw new RuleException("Longitude must be between -180 and 180.");
        var consumer = await db.Consumers.FirstOrDefaultAsync(c => c.Id == consumerId, token) ?? throw new NotFoundException("The consumer");
        consumer.Latitude = decimal.Round(latitude, 6);
        consumer.Longitude = decimal.Round(longitude, 6);
        await uow.CommitChangesAsync("", token);
    }
}
