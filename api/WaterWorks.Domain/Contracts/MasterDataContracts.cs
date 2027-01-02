namespace Onepunch.MasterData.Contracts;

// The setup records every One Punch product shares: clients, suppliers, water consumers, units, item categories, items and
// assets.
// Tenant Service keeps the list (edited in the Admin app); each product keeps its own record with the same Id and its own
// further fields. This file is copied as it is into every product that takes part: change all copies together.
// MassTransit routes by the full type name, so nothing here may be renamed or moved to another namespace.

public enum MasterRecordKind
{
    Client = 1,
    Supplier = 2,
    /// <summary>A Water Works account holder. A kind of its own, so other products never receive households as clients.</summary>
    Consumer = 3,
    Unit = 4,
    ItemCategory = 5,
    Item = 6,
    /// <summary>A pump, tank or main Water Works looks after. Accounting may link a fixed asset to it; its cost is never sent.</summary>
    Asset = 7,
}

/// <summary>The basic fields of a shared record. What a kind doesn't have stays null.</summary>
public record MasterRecordData
{
    public Guid Id { get; set; }
    public MasterRecordKind Kind { get; set; }
    public string? Code { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? ContactPerson { get; set; }
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string? Tin { get; set; }
    public string? Description { get; set; }
    /// <summary>The category an item or a category sits under.</summary>
    public Guid? ParentId { get; set; }
    /// <summary>The unit an item is counted in.</summary>
    public Guid? UnitId { get; set; }
    public string? Barcode { get; set; }
    public string? Brand { get; set; }
    public string? Model { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>Who made a change, so no one applies its own message.</summary>
public static class MasterRecordSources
{
    public const string Admin = "admin";
    public const string Hris = "hris";
    public const string Procurement = "procurement";
    public const string Accounting = "accounting";
    public const string WaterWorks = "waterworks";
}

/// <summary>
/// Published by whoever added, changed or deleted a shared record, to everyone else. Receivers add what they lack, write only
/// the fields in <see cref="Changed"/> to what they hold, skip a message older than their own last change, and never
/// republish what they received. Sent with the X-Tenant-ID header.
/// </summary>
public record MasterRecordChanged
{
    public Guid TenantId { get; set; }
    public MasterRecordData Record { get; set; } = new();
    /// <summary>
    /// The names of the fields that changed. Null means all of them (a new record). Products keep some fields for their own
    /// purpose (Accounting a billing address, HRIS an office address), so a field nobody touched must not be written over.
    /// </summary>
    public List<string>? Changed { get; set; }
    /// <summary>The record as it was before the change. Null for a new one.</summary>
    public MasterRecordData? Before { get; set; }
    public bool Deleted { get; set; }
    /// <summary>Sent again on request (<see cref="MasterRecordsRequested"/>): only for whoever lacks the record.</summary>
    public bool Replay { get; set; }
    public string Source { get; set; } = string.Empty;
    public DateTime OccurredAtUtc { get; set; }

    public bool Touches(string field) => Changed is null || Changed.Contains(field);

    private static readonly string[] ContactFields =
        [nameof(MasterRecordData.ContactPerson), nameof(MasterRecordData.Email), nameof(MasterRecordData.Phone), nameof(MasterRecordData.Address)];

    /// <summary>
    /// Whether a field is written over what the receiver holds. Accounting bills a client at an address and contact of its own
    /// when it has them, so between Accounting and the others a client's contact fields follow a change only where they were
    /// the same before it.
    /// </summary>
    /// <param name="billing">The receiver is Accounting.</param>
    public bool Writes(string field, string? held, bool billing = false)
    {
        if (!Touches(field)) return false;
        var separate = Record.Kind == MasterRecordKind.Client && (billing || Source == MasterRecordSources.Accounting) && ContactFields.Contains(field);
        if (!separate || Changed is null || Before is null || string.IsNullOrWhiteSpace(held)) return true;
        var was = typeof(MasterRecordData).GetProperty(field)!.GetValue(Before) as string;
        return string.Equals(held.Trim(), was?.Trim(), StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>A product that was just set up for a company asks Tenant Service for the records it missed.</summary>
public record MasterRecordsRequested
{
    public Guid TenantId { get; set; }
    public List<MasterRecordKind> Kinds { get; set; } = [];
    public string Source { get; set; } = string.Empty;
}

/// <summary>
/// One company's records as HRIS holds them, for Tenant Service's one-time import. <see cref="Provisioned"/> is false while
/// HRIS hasn't set the company up.
/// </summary>
public record TenantMasterRecords
{
    public Guid TenantId { get; set; }
    public bool Provisioned { get; set; }
    public List<MasterRecordData> Records { get; set; } = [];
}
