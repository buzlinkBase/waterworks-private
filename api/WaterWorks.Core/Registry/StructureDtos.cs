namespace WaterWorks.Core.Registry;

public sealed record BarangayDto(Guid Id, string Code, string Name, bool IsActive, int ZoneCount);
public sealed record ZoneDto(Guid Id, Guid BarangayId, string BarangayName, string Code, string Name, bool IsActive, int RouteCount);
public sealed record RouteDto(Guid Id, Guid ZoneId, string ZoneName, Guid BarangayId, string BarangayName, string Code, string Name, bool IsActive, int ConsumerCount);

public sealed record BarangayRequest(string? Code, string? Name, bool IsActive = true);
public sealed record ZoneRequest(Guid BarangayId, string? Code, string? Name, bool IsActive = true);
public sealed record RouteRequest(Guid ZoneId, string? Code, string? Name, bool IsActive = true);

public sealed record ClassificationDto(Guid Id, string Code, string Name, int SortOrder, bool IsActive);
public sealed record ClassificationRequest(string? Code, string? Name, int SortOrder = 0, bool IsActive = true);
public sealed record MeterBrandDto(Guid Id, string Code, string Name, bool IsActive);
public sealed record MeterBrandRequest(string? Code, string? Name, bool IsActive = true);

/// <summary>A payment app or center where the location is a biller, such as GCash.</summary>
public sealed record FeeTypeDto(Guid Id, string Code, string Name, bool IsDeposit, int SortOrder, bool IsActive);
public sealed record FeeTypeRequest(string? Code, string? Name, bool IsDeposit = false, int SortOrder = 0, bool IsActive = true);
public sealed record PaymentAppDto(Guid Id, string Code, string Name, int SortOrder, bool IsActive);
public sealed record PaymentAppRequest(string? Code, string? Name, int SortOrder = 0, bool IsActive = true);
