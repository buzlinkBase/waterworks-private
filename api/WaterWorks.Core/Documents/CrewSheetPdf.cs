using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using WaterWorks.Core.Disconnections;

namespace WaterWorks.Core.Documents;

/// <summary>The approved disconnection orders for the field crew, in walking order, with room to write what happened at each stop.</summary>
public static class CrewSheetPdf
{
    static CrewSheetPdf() => QuestPDF.Settings.License = LicenseType.Community;

    public static byte[] Render(IReadOnlyList<CrewStop> stops, DateOnly today, BillDocumentOptions options) =>
        Document.Create(document => document.Page(page => Compose(page, stops, today, options))).GeneratePdf();

    private static void Compose(PageDescriptor page, IReadOnlyList<CrewStop> stops, DateOnly today, BillDocumentOptions options)
    {
        page.Size(PageSizes.A4.Landscape());
        page.Margin(22);
        page.DefaultTextStyle(x => x.FontSize(8.5f));
        page.Header().PaddingBottom(8).Row(row =>
        {
            row.RelativeItem().Column(c =>
            {
                c.Item().Text("Disconnection work orders").FontSize(14).Bold();
                c.Item().Text($"{options.LocationName} · {stops.Count} order{(stops.Count == 1 ? "" : "s")} · printed {today.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture)}");
            });
            row.ConstantItem(260).AlignBottom().Text("Crew: ______________________________");
        });
        page.Footer().AlignRight().Text(t => { t.Span("Page "); t.CurrentPageNumber(); t.Span(" of "); t.TotalPages(); });
        page.Content().Column(column =>
        {
            foreach (var route in stops.GroupBy(s => (s.ZoneName, s.RouteName)))
            {
                column.Item().PaddingTop(6).PaddingBottom(3).Text($"{route.Key.ZoneName} · {route.Key.RouteName}").FontSize(10.5f).Bold();
                column.Item().Table(table =>
                {
                    table.ColumnsDefinition(c =>
                    {
                        c.ConstantColumn(62); c.RelativeColumn(3.2f); c.RelativeColumn(1.6f); c.RelativeColumn(2.1f);
                        c.ConstantColumn(66); c.ConstantColumn(58); c.ConstantColumn(118); c.ConstantColumn(104);
                    });
                    table.Header(h =>
                    {
                        foreach (var text in new[] { "Order", "Consumer", "Meter / last reading", "Reason", "Reading now", "Date", "Result", "Consumer's signature" })
                            h.Cell().Border(0.5f).BorderColor(Colors.Grey.Medium).Background(Colors.Grey.Lighten3).Padding(3).Text(text).Bold().FontSize(7.5f);
                    });
                    foreach (var s in route)
                    {
                        IContainer Cell() => table.Cell().ShowEntire().Border(0.5f).BorderColor(Colors.Grey.Medium).MinHeight(42).Padding(3);
                        Cell().Text(s.OrderNumber).Bold();
                        Cell().Column(c =>
                        {
                            c.Item().Text($"{s.Name} · {s.AccountNo}").Bold();
                            if (!string.IsNullOrWhiteSpace(s.Address)) c.Item().Text(s.Address);
                            if (!string.IsNullOrWhiteSpace(s.ContactNo)) c.Item().Text(s.ContactNo);
                        });
                        Cell().Column(c =>
                        {
                            c.Item().Text(s.MeterNo ?? "No meter");
                            if (s.LastReading is { } last) c.Item().Text($"Last: {last:0.###}");
                        });
                        Cell().Column(c =>
                        {
                            if (s.Paid) c.Item().Text("PAID. DO NOT CUT.").Bold();
                            else c.Item().Text(s.Overdue is { } due ? $"{s.Reason}: {options.Currency} {due:N2}" : s.Reason);
                            if (!string.IsNullOrWhiteSpace(s.Notes)) c.Item().Text(s.Notes).FontSize(7.5f).FontColor(Colors.Grey.Darken2);
                        });
                        Cell(); Cell();
                        Cell().Column(c =>
                        {
                            foreach (var line in new[] { "[  ] Cut      [  ] Nobody home", "[  ] No access  [  ] Paid", "[  ] Other: ____________" }) c.Item().Text(line).FontSize(7.5f);
                        });
                        Cell();
                    }
                });
            }
        });
    }
}
