using WaterWorks.Core.Common;
using WaterWorks.Core.Documents;
using WaterWorks.Core.Setup;
using WaterWorks.Domain.Entities;
using WaterWorks.Core.Exports;

namespace WaterWorks.Core.Reports;

public sealed record ReportFile(string FileName, string ContentType, byte[] Content, ReportResult Report);

public interface IReportFiles
{
    Task<ReportFile> CreateAsync(string key, ReportFormat format, ReportQuery query, string? locationName, CancellationToken token);
}

/// <summary>A report as a file to take away or to email: the same rows whichever the format.</summary>
public sealed class ReportFiles(IReportService reports, IBillSettingsService settings, TimeProvider clock) : IReportFiles
{
    public async Task<ReportFile> CreateAsync(string key, ReportFormat format, ReportQuery query, string? locationName, CancellationToken token)
    {
        var report = await reports.RunAsync(key, query, token);
        var today = LocalClock.Today(clock);
        var name = $"{key}-{today:yyyyMMdd}";
        IReadOnlyList<IReadOnlyList<object?>> rows = report.Totals is null ? report.Rows : [.. report.Rows, report.Totals];
        switch (format)
        {
            case ReportFormat.Excel:
                return new ReportFile($"{name}.xlsx", ExportFile.ContentType, ListWorkbook.Create(report.Title, $"{report.Title} · {report.Subtitle}", report.Columns, rows), report);
            case ReportFormat.Csv:
                return new ReportFile($"{name}.csv", "text/csv", ListCsv.Create(report.Columns, rows), report);
            default:
                var text = await settings.GetAsync(token);
                var options = new BillDocumentOptions(string.IsNullOrWhiteSpace(locationName) ? "Water Works" : locationName, text.Header, text.Footer);
                return new ReportFile($"{name}.pdf", "application/pdf", ReportPdf.Render(report, today, options), report);
        }
    }
}
