using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

public enum ChargeKind
{
    Penalty = 0,
    Discount = 1,
    Surcharge = 2,
}

/// <summary>
/// A starting point a location keeps for adding charges: a title, a line about it, and the values that fill the
/// form (a penalty, discount type or surcharge as the setup form takes it). New locations start with the
/// release's examples; after that the list is the location's own to add to, change and remove. Using a preset
/// only fills the form: nothing is billed until a charge is saved.
/// </summary>
[Audited]
public class ChargePreset : BaseEntity
{
    public ChargeKind Kind { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }

    /// <summary>The form values as JSON, in the shape of the kind's request.</summary>
    public string Values { get; set; } = "{}";

    public int SortOrder { get; set; }
}
