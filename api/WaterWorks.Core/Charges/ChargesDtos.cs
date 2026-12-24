using WaterWorks.Core.Discounts;
using WaterWorks.Core.Penalties;
using WaterWorks.Core.Surcharges;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Charges;

/// <summary>The words a location uses for its three kinds of charge, for example "Late fee" for penalty.</summary>
public sealed record Terminology(string Penalty, string Discount, string Surcharge)
{
    public static Terminology Default { get; } = new("Penalty", "Discount", "Surcharge");
}

/// <summary>A starting point the location keeps. Using one only fills the form: nothing is saved until the user saves.</summary>
public sealed record Preset<T>(Guid Id, string Title, string Description, T Values, int SortOrder);

public sealed record ChargePresets(
    IReadOnlyList<Preset<PenaltyRequest>> Penalties,
    IReadOnlyList<Preset<DiscountTypeRequest>> Discounts,
    IReadOnlyList<Preset<SurchargeRequest>> Surcharges);

/// <summary>Adds or changes a preset. Values is the kind's form as JSON: a penalty, a discount type or a surcharge.</summary>
public sealed record ChargePresetRequest(ChargeKind Kind, string? Title, string? Description, System.Text.Json.JsonElement Values, int SortOrder = 0);

/// <summary>
/// A try-out bill. It uses the saved, active charges plus the one being edited (a draft, which replaces its saved
/// self when EditingId is given). Discounts are tried as if the consumer held every active discount, so priority
/// and stacking can be seen. OverdueAmount is the unpaid part of one overdue bill, to see the penalties.
/// </summary>
public sealed record ChargePreviewRequest(
    Guid ClassificationId, decimal Consumption, DateOnly? Date, decimal OverdueAmount, Guid? EditingId,
    PenaltyRequest? DraftPenalty, DiscountTypeRequest? DraftDiscount, SurchargeRequest? DraftSurcharge, string? MeterSize = null,
    /// <summary>Try the bill of a consumer without any discount, instead of one holding them all.</summary>
    bool WithoutDiscounts = false);

public sealed record PreviewLine(string Kind, string Description, decimal Amount);
/// <summary>MeterSize is the size whose price list was used (null: a list for any size); Sizes are the sizes this classification has price lists for.</summary>
public sealed record ChargePreview(IReadOnlyList<PreviewLine> Lines, decimal CurrentCharges, string RateName, string? MeterSize = null, IReadOnlyList<string>? Sizes = null);
