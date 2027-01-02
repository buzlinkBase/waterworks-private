using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using WaterWorks.Core.Reports;

namespace WaterWorks.Core.Documents;

/// <summary>
/// Any report as a printable A4 list, the same rows and totals as its spreadsheet. A narrow report prints upright, a wide one sideways
/// in smaller type. A number or a date is never split over two lines: the type shrinks until each fits its column.
/// </summary>
public static class ReportPdf
{
    /// <summary>More columns than this print sideways.</summary>
    private const int UprightColumns = 7;

    /// <summary>A longer text wraps instead of widening its column further.</summary>
    private const int WidestText = 26;

    /// <summary>A single word longer than this may be split.</summary>
    private const int LongestWord = 16;

    private const float Margin = 22, CellPadding = 2.5f, SmallestType = 4.5f;

    /// <summary>The room one character takes, as a part of the type size. A little generous, so bold totals fit too.</summary>
    private const float CharacterWidth = 0.6f;

    static ReportPdf() => QuestPDF.Settings.License = LicenseType.Community;

    public static byte[] Render(ReportResult report, DateOnly today, BillDocumentOptions options) =>
        Document.Create(document => document.Page(page => Compose(page, report, today, options))).GeneratePdf();

    private static void Compose(PageDescriptor page, ReportResult report, DateOnly today, BillDocumentOptions options)
    {
        var columns = Enumerable.Range(0, report.Columns.Count).Select(i => Column.Of(report, i)).ToList();
        var size = columns.Count switch { <= UprightColumns => 8.5f, <= 11 => 8f, <= 15 => 7f, _ => 6f };

        var paper = columns.Count <= UprightColumns ? PageSizes.A4 : PageSizes.A4.Landscape();
        var room = paper.Width - 2 * Margin;
        while (size > SmallestType && columns.Sum(c => Points(c.Least, size)) > room) size -= 0.25f;
        // Every column gets what it can't do without; what is left goes to those whose text would otherwise wrap.
        var least = columns.Sum(c => Points(c.Least, size));
        var wanted = columns.Sum(c => Points(c.Wanted, size));
        var share = wanted > least ? Math.Clamp((room - least) / (wanted - least), 0f, 1f) : 0f;
        var widths = columns.Select(c => Points(c.Least, size) + share * (Points(c.Wanted, size) - Points(c.Least, size))).ToList();

        page.Size(paper);
        page.Margin(Margin);
        page.DefaultTextStyle(x => x.FontSize(size));

        page.Header().PaddingBottom(8).Column(c =>
        {
            c.Item().Text(options.LocationName).FontSize(10).Bold();
            if (!string.IsNullOrWhiteSpace(options.Header)) c.Item().Text(options.Header).FontSize(8).FontColor(Colors.Grey.Darken2);
            c.Item().PaddingTop(4).Text(report.Title).FontSize(14).Bold();
            c.Item().Text(report.Subtitle).FontSize(9);
        });
        page.Footer().PaddingTop(6).DefaultTextStyle(x => x.FontSize(7.5f).FontColor(Colors.Grey.Darken2)).Row(row =>
        {
            row.RelativeItem().Text($"Amounts in {options.Currency} · printed {Date(today)}");
            row.RelativeItem().AlignRight().Text(t => { t.Span("Page "); t.CurrentPageNumber(); t.Span(" of "); t.TotalPages(); });
        });

        if (report.Rows.Count == 0)
        {
            page.Content().PaddingTop(10).Text("Nothing to show.").FontSize(9);
            return;
        }

        page.Content().Table(table =>
        {
            table.ColumnsDefinition(c => { foreach (var width in widths) c.RelativeColumn(width); });
            table.Header(h =>
            {
                foreach (var column in columns)
                    Align(h.Cell().Border(0.5f).BorderColor(Colors.Grey.Medium).Background(Colors.Grey.Lighten3).Padding(CellPadding), column).Text(column.Heading).Bold();
            });
            foreach (var row in report.Rows)
                for (var i = 0; i < columns.Count; i++)
                    Align(table.Cell().ShowEntire().BorderBottom(0.25f).BorderColor(Colors.Grey.Lighten1).Padding(CellPadding), columns[i]).Text(columns[i].Format(row[i]));
            if (report.Totals is { } totals)
                for (var i = 0; i < columns.Count; i++)
                    Align(table.Cell().ShowEntire().BorderTop(0.75f).BorderBottom(0.75f).Background(Colors.Grey.Lighten4).Padding(CellPadding), columns[i]).Text(columns[i].Format(totals[i])).Bold();
        });
    }

    private static float Points(int characters, float size) => characters * CharacterWidth * size + 2 * CellPadding;

    private static IContainer Align(IContainer cell, Column column) => column.IsNumber ? cell.AlignRight() : cell;

    private static string Date(DateOnly date) => date.ToString("MMM d, yyyy", CultureInfo.InvariantCulture);

    private sealed record Column(string Heading, bool IsNumber, string NumberFormat, int Least, int Wanted)
    {
        public static Column Of(ReportResult report, int index)
        {
            var heading = report.Columns[index];
            var values = report.Rows.Select(r => r[index]).ToList();
            var isNumber = values.Any(v => v is int or long or decimal);
            // A count stays whole even where its total was added up as a decimal; water, readings and percentages show only the decimals they have.
            var plain = !values.Any(v => v is decimal) || heading.Contains("m³") || heading.Contains('%') || heading.EndsWith("reading", StringComparison.OrdinalIgnoreCase);
            var column = new Column(heading, isNumber, plain ? "#,##0.###" : "#,##0.00", 0, 0);
            static int Word(string text) => Math.Min(text.Split(' ').Max(w => w.Length), LongestWord);
            int least = Word(heading), wanted = least;
            foreach (var value in values.Append(report.Totals?[index]))
            {
                var text = column.Format(value);
                least = Math.Max(least, value is string ? Word(text) : text.Length);
                wanted = Math.Max(wanted, Math.Min(text.Length, WidestText));
            }
            return column with { Least = least, Wanted = Math.Max(least, wanted) };
        }

        public string Format(object? value) => value switch
        {
            null => "",
            decimal d => d.ToString(NumberFormat, CultureInfo.InvariantCulture),
            int n => n.ToString("#,##0", CultureInfo.InvariantCulture),
            long n => n.ToString("#,##0", CultureInfo.InvariantCulture),
            DateOnly date => Date(date),
            DateTime time => time.ToString("MMM d, yyyy h:mm tt", CultureInfo.InvariantCulture),
            _ => value.ToString() ?? "",
        };
    }
}
