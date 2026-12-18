using WaterWorks.Core.Billing;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Rates;

public sealed record RateTierDto(Guid ClassificationId, string ClassificationName, string? MeterSize, decimal? UpTo, decimal Rate, decimal FixedAmount);
public sealed record RateTierRequest(Guid ClassificationId, string? MeterSize, decimal? UpTo, decimal Rate, decimal FixedAmount);

/// <summary><see cref="Status"/> is Current, Upcoming, Expired or Inactive, as of today.</summary>
public sealed record RateSetListItem(
    Guid Id, string Name, RateMethod Method, RateScope Scope, Guid? ScopeId, string ScopeName,
    DateOnly EffectiveFrom, DateOnly? EffectiveTo, bool IsActive, bool IsLocked, string Status, int TierCount);

public sealed record RateSetDetail(
    Guid Id, string Name, RateMethod Method, RateScope Scope, Guid? ScopeId, string ScopeName,
    DateOnly EffectiveFrom, DateOnly? EffectiveTo, bool IsActive, bool IsLocked, IReadOnlyList<RateTierDto> Tiers);

public sealed record RateSetRequest(
    string? Name, RateMethod Method, RateScope Scope, Guid? ScopeId,
    DateOnly EffectiveFrom, DateOnly? EffectiveTo, bool IsActive, IReadOnlyList<RateTierRequest> Tiers);

/// <summary>The rate that applies to a consumer on a date, and why (which set, at which scope).</summary>
public sealed record ResolvedRate(Guid RateSetId, string RateSetName, RateScope Scope, RateMethod Method, IReadOnlyList<TariffTier> Tiers);

public sealed record CalculationRequest(Guid ClassificationId, string? MeterSize, decimal Consumption);
