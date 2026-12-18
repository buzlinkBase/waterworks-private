using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using WaterWorks.Core.Billing;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Documents;

/// <summary>What a bill needs from the location that is not on the bill itself.</summary>
public sealed record BillDocumentOptions(string LocationName, string? Header, string? Footer, string Currency = "PHP");

/// <summary>
/// The printable bill, one page each, in the order given (a run prints in route order, so the pile is in
/// delivery order). A draft carries a DRAFT mark so a proof copy is never mistaken for a bill.
/// </summary>
public static class BillPdf
{
    static BillPdf() => QuestPDF.Settings.License = LicenseType.Community;

    public static byte[] Render(IReadOnlyList<BillDetail> bills, BillDocumentOptions options) =>
        Document.Create(document =>
        {
            foreach (var bill in bills) document.Page(page => Compose(page, bill, options));
        }).GeneratePdf();

    private static void Compose(PageDescriptor page, BillDetail bill, BillDocumentOptions options)
    {
        string Money(decimal value) => $"{options.Currency} {value:N2}";
        string Day(DateOnly? value) => value?.ToString("MMM d, yyyy", System.Globalization.CultureInfo.InvariantCulture) ?? "—";

        page.Size(PageSizes.A5);
        page.Margin(24);
        page.DefaultTextStyle(x => x.FontSize(9));

        if (bill.State == nameof(BillStatus.Draft))
            page.Background().AlignMiddle().AlignCenter().Rotate(-35).Text("DRAFT").FontSize(90).Bold().FontColor(Colors.Grey.Lighten3);

        page.Content().Column(column =>
        {
            column.Spacing(8);

            column.Item().Row(row =>
            {
                row.RelativeItem().Column(c =>
                {
                    c.Item().Text(options.LocationName).FontSize(14).Bold();
                    if (!string.IsNullOrWhiteSpace(options.Header)) c.Item().Text(options.Header).FontSize(8).FontColor(Colors.Grey.Darken2);
                });
                row.ConstantItem(130).AlignRight().Column(c =>
                {
                    c.Item().AlignRight().Text("WATER BILL").FontSize(12).Bold();
                    c.Item().AlignRight().Text(bill.BillNumber is { } number ? $"Bill no. {number}" : "Not yet numbered").FontSize(8);
                    c.Item().AlignRight().Text(bill.PeriodName).FontSize(8);
                });
            });

            column.Item().LineHorizontal(0.75f);

            column.Item().Row(row =>
            {
                row.RelativeItem().Column(c =>
                {
                    c.Item().Text(bill.ConsumerName).FontSize(11).Bold();
                    c.Item().Text($"Account no. {bill.AccountNo}");
                    if (!string.IsNullOrWhiteSpace(bill.Address)) c.Item().Text(bill.Address);
                    c.Item().Text($"{bill.Classification} · {bill.BarangayName}, {bill.ZoneName}, {bill.RouteName}").FontColor(Colors.Grey.Darken2);
                });
                row.ConstantItem(130).Column(c =>
                {
                    c.Item().Text($"Meter no. {bill.MeterNo ?? "—"}");
                    c.Item().Text($"Read on {Day(bill.ReadOn)}");
                    c.Item().Text($"Bill date {Day(bill.BillDate)}");
                });
            });

            column.Item().Table(table =>
            {
                table.ColumnsDefinition(c => { c.RelativeColumn(); c.RelativeColumn(); c.RelativeColumn(); });
                table.Header(header =>
                {
                    foreach (var title in new[] { "Previous reading", "Present reading", "Consumption (m³)" })
                        header.Cell().Background(Colors.Grey.Lighten3).Padding(4).AlignCenter().Text(title).Bold().FontSize(8);
                });
                table.Cell().Padding(4).AlignCenter().Text($"{bill.PreviousReading:0.###}");
                table.Cell().Padding(4).AlignCenter().Text($"{bill.CurrentReading:0.###}");
                table.Cell().Padding(4).AlignCenter().Text($"{bill.Consumption:0.###}").Bold();
            });

            column.Item().Table(table =>
            {
                table.ColumnsDefinition(c => { c.RelativeColumn(4); c.RelativeColumn(1.4f); });
                table.Header(header =>
                {
                    header.Cell().Background(Colors.Grey.Lighten3).Padding(4).Text("Charges").Bold().FontSize(8);
                    header.Cell().Background(Colors.Grey.Lighten3).Padding(4).AlignRight().Text("Amount").Bold().FontSize(8);
                });
                foreach (var line in bill.Lines)
                {
                    table.Cell().BorderBottom(0.25f).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(line.Description);
                    table.Cell().BorderBottom(0.25f).BorderColor(Colors.Grey.Lighten2).Padding(4).AlignRight().Text(Money(line.Amount));
                }
                table.Cell().Padding(4).Text("TOTAL AMOUNT DUE").Bold().FontSize(11);
                table.Cell().Padding(4).AlignRight().Text(Money(bill.TotalDue)).Bold().FontSize(11);
            });

            column.Item().Background(Colors.Grey.Lighten4).Padding(6).Column(c =>
            {
                c.Item().Text($"Please pay on or before {Day(bill.DueDate)}.").Bold();
                c.Item().Text($"A penalty is charged on what is unpaid after {Day(bill.PenaltyDate)}, and service may be disconnected on {Day(bill.DisconnectionDate)}.").FontSize(8);
            });

            if (!string.IsNullOrWhiteSpace(options.Footer))
                column.Item().Text(options.Footer).FontSize(8).FontColor(Colors.Grey.Darken2);
        });
    }
}
