namespace WaterWorks.Core.Import;

/// <summary>A line of a master file: its cells as text, by column name (see <see cref="MasterImportService"/>).</summary>
public sealed record MasterImportRow(int Row, IReadOnlyDictionary<string, string?> Cells);

/// <param name="Key">Makes the load idempotent: the same key sent again returns the first result and loads nothing.</param>
/// <param name="SkipInvalid">Load the good rows and leave the problem rows out.</param>
public sealed record MasterImportRequest(string? Key, string? FileName, bool SkipInvalid, IReadOnlyList<MasterImportRow> Rows);

/// <param name="Unchanged">Rows that are already in the location and stay as they are.</param>
public sealed record MasterImportPreview(int Total, int Valid, int Invalid, int Unchanged, IReadOnlyList<ImportRowProblem> Problems);

public sealed record MasterImportResult(Guid BatchId, bool Repeated, int Total, int Imported, int Skipped, int Unchanged, IReadOnlyList<ImportRowProblem> Problems);
