using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

/// <summary>
/// One run of the import. The caller's <see cref="Key"/> makes it idempotent: sending the same file
/// again (a retry, a second click) returns the earlier result and loads nothing twice.
/// </summary>
[Audited]
public class ImportBatch : BaseEntity
{
    public string Key { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public string? FileName { get; set; }
    public int RowsTotal { get; set; }
    public int RowsImported { get; set; }
    public int RowsSkipped { get; set; }

    /// <summary>The result the caller was given, as JSON, so a repeat answers the same.</summary>
    public string? ResultJson { get; set; }
}

public static class ImportKinds
{
    public const string Consumers = "consumers";
}
