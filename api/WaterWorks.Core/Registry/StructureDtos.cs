namespace WaterWorks.Core.Registry;

public sealed record BarangayDto(Guid Id, string Code, string Name, bool IsActive, int ZoneCount);
public sealed record ZoneDto(Guid Id, Guid BarangayId, string BarangayName, string Code, string Name, bool IsActive, int RouteCount, int SortOrder);
public sealed record RouteDto(Guid Id, Guid ZoneId, string ZoneName, Guid BarangayId, string BarangayName, string Code, string Name, bool IsActive, int ConsumerCount, int SortOrder);

public sealed record BarangayRequest(string? Code, string? Name, bool IsActive = true);
/// <param name="SortOrder">Empty: a new zone goes last, and a saved one keeps its place.</param>
public sealed record ZoneRequest(Guid BarangayId, string? Code, string? Name, bool IsActive = true, int? SortOrder = null);
/// <param name="SortOrder">Empty: a new route goes last, and a saved one keeps its place.</param>
public sealed record RouteRequest(Guid ZoneId, string? Code, string? Name, bool IsActive = true, int? SortOrder = null);

/// <summary>One consumer along a route, in walking order. Both coordinates are null when its place is not recorded.</summary>
public sealed record RouteStop(Guid Id, string AccountNo, string Name, string? Address, string? MeterNo, string State, int Sequence, decimal? Latitude = null, decimal? Longitude = null);
/// <summary>A route with everyone on it who isn't closed, in walking order.</summary>
public sealed record RouteWalk(Guid Id, string Name, string ZoneName, string BarangayName, IReadOnlyList<RouteStop> Stops);
/// <param name="ConsumerIds">Every consumer of the route, in the order they are walked.</param>
public sealed record ArrangeRouteRequest(IReadOnlyList<Guid>? ConsumerIds);

public sealed record ClassificationDto(Guid Id, string Code, string Name, int SortOrder, bool IsActive);
public sealed record ClassificationRequest(string? Code, string? Name, int SortOrder = 0, bool IsActive = true);
public sealed record MeterBrandDto(Guid Id, string Code, string Name, bool IsActive);
public sealed record MeterBrandRequest(string? Code, string? Name, bool IsActive = true);

/// <summary>A payment app or center where the location is a biller, such as GCash.</summary>
public sealed record FeeTypeDto(Guid Id, string Code, string Name, bool IsDeposit, int SortOrder, bool IsActive);
public sealed record FeeTypeRequest(string? Code, string? Name, bool IsDeposit = false, int SortOrder = 0, bool IsActive = true);
public sealed record PaymentAppDto(Guid Id, string Code, string Name, int SortOrder, bool IsActive);
public sealed record PaymentAppRequest(string? Code, string? Name, int SortOrder = 0, bool IsActive = true);
