namespace WaterWorks.Core.Import;

/// <summary>
/// One line of the consumers file, every cell as text exactly as the sheet has it (the service reads
/// numbers and dates itself, so a bad cell becomes a message on its row instead of a failed upload).
/// <see cref="Row"/> is the line number in the file, used in messages.
/// </summary>
public sealed record ConsumerImportRow(
    int Row,
    string? AccountNo, string? Name, string? Address, string? ContactNo, string? Email, string? CareOf,
    string? Classification, string? Barangay, string? Zone, string? Route, string? Sequence, string? State,
    string? Latitude, string? Longitude,
    string? MeterNo, string? MeterBrand, string? MeterSize, string? InitialReading, string? MeterInstalledDate,
    string? OpeningBalance, string? BalanceDate);

public sealed record ConsumerImportRequest(
    /// <summary>Makes the load idempotent: the same key sent again returns the first result and loads nothing.</summary>
    string? Key,
    string? FileName,
    /// <summary>Add barangays, zones, routes and meter brands the file names but the location does not have yet.</summary>
    bool CreateMissingStructure,
    /// <summary>Load the good rows and leave the problem rows out. Off: any problem row stops the load.</summary>
    bool SkipInvalid,
    /// <summary>The balance date for rows that have an opening balance but no date of their own (the cut-over).</summary>
    DateOnly? BalanceDate,
    IReadOnlyList<ConsumerImportRow> Rows);

public sealed record ImportRowProblem(int Row, string? Account, string? Name, IReadOnlyList<string> Errors, IReadOnlyList<string> Warnings);

public sealed record ImportPreview(
    int Total, int Valid, int Invalid,
    int NewBarangays, int NewZones, int NewRoutes, int NewMeterBrands,
    int Meters, int OpeningBalances, decimal OpeningBalanceTotal,
    bool ProblemsTruncated, IReadOnlyList<ImportRowProblem> Problems);

public sealed record ImportResult(
    Guid BatchId, bool Repeated, int Total, int Imported, int Skipped,
    int BarangaysCreated, int ZonesCreated, int RoutesCreated, int MeterBrandsCreated,
    int MetersCreated, int OpeningBalances, decimal OpeningBalanceTotal,
    bool ProblemsTruncated, IReadOnlyList<ImportRowProblem> Problems);
