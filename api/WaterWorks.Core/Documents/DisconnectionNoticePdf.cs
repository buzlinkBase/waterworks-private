using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using WaterWorks.Core.Disconnections;

namespace WaterWorks.Core.Documents;

/// <summary>The notice handed to a consumer before service is cut: what is unpaid, until when to pay, and a slip to sign. One page each.</summary>
public static class DisconnectionNoticePdf
{
    static DisconnectionNoticePdf() => QuestPDF.Settings.License = LicenseType.Community;

    public static byte[] Render(IReadOnlyList<NoticeDto> notices, decimal reconnectionFee, DateOnly today, BillDocumentOptions options) =>
        Document.Create(document => { foreach (var n in notices) document.Page(page => Compose(page, n, reconnectionFee, today, options)); }).GeneratePdf();

    private static string Day(DateOnly d) => d.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture);

    private static void Compose(PageDescriptor page, NoticeDto n, decimal reconnectionFee, DateOnly today, BillDocumentOptions options)
    {
        string Money(decimal value) => $"{options.Currency} {value:N2}";

        page.Size(PageSizes.A5);
        page.Margin(26);
        page.DefaultTextStyle(x => x.FontSize(9.5f));
        page.Content().Column(column =>
        {
            column.Spacing(9);
            column.Item().Column(c =>
            {
                c.Item().Text(options.LocationName).FontSize(14).Bold();
                if (!string.IsNullOrWhiteSpace(options.Header)) c.Item().Text(options.Header).FontSize(8).FontColor(Colors.Grey.Darken2);
            });
            column.Item().LineHorizontal(0.75f);
            column.Item().Row(row =>
            {
                row.RelativeItem().Text("NOTICE OF DISCONNECTION").FontSize(13).Bold();
                row.ConstantItem(110).AlignRight().Text(Day(today));
            });
            column.Item().Column(c =>
            {
                c.Item().Text(n.Name).Bold();
                c.Item().Text($"Account no. {n.AccountNo}");
                if (!string.IsNullOrWhiteSpace(n.Address)) c.Item().Text(n.Address);
            });
            column.Item().Text("Our records show that these water bills are past due:");
            column.Item().Table(table =>
            {
                table.ColumnsDefinition(c => { c.RelativeColumn(2); c.RelativeColumn(2); c.RelativeColumn(2.2f); c.RelativeColumn(2); });
                table.Header(h =>
                {
                    foreach (var (text, right) in new[] { ("Bill no.", false), ("Month", false), ("Due date", false), ("Unpaid", true) })
                    {
                        var cell = h.Cell().Background(Colors.Grey.Lighten3).Padding(4);
                        (right ? cell.AlignRight() : cell).Text(text).Bold().FontSize(8);
                    }
                });
                foreach (var b in n.Bills)
                {
                    IContainer Cell() => table.Cell().BorderBottom(0.25f).BorderColor(Colors.Grey.Lighten2).Padding(4);
                    Cell().Text(b.BillNumber); Cell().Text(b.Period); Cell().Text(Day(b.DueDate)); Cell().AlignRight().Text(Money(b.Open));
                }
                table.Cell().ColumnSpan(3).Padding(4).Text("Total past due").Bold();
                table.Cell().Padding(4).AlignRight().Text(Money(n.AmountDue)).Bold();
            });
            column.Item().Background(Colors.Grey.Lighten4).Padding(8).Text(text =>
            {
                if (n.CutFrom > today)
                {
                    text.Span("Please pay before ");
                    text.Span(Day(n.CutFrom)).Bold();
                    text.Span(". If this remains unpaid, your water service may be disconnected from that date.");
                }
                else text.Span("Please pay at once. Your water service may be disconnected without further notice.").Bold();
            });
            column.Item().Text(reconnectionFee > 0
                ? $"Once disconnected, service is restored after everything owed and a reconnection fee of {Money(reconnectionFee)} are paid."
                : "Once disconnected, service is restored after everything owed is paid.");
            column.Item().Text("If you have already paid, please disregard this notice and show us your receipt.").FontSize(8.5f).FontColor(Colors.Grey.Darken2);
            if (!string.IsNullOrWhiteSpace(options.Footer)) column.Item().Text(options.Footer).FontSize(8).FontColor(Colors.Grey.Darken2);
            column.Item().PaddingTop(16).Row(row =>
            {
                row.Spacing(12);
                foreach (var label in new[] { "Received by (name and signature)", "Date received", "Delivered by" })
                    row.RelativeItem(label.StartsWith("Received by") ? 2 : 1).Column(c => { c.Item().LineHorizontal(0.5f); c.Item().Text(label).FontSize(7.5f).FontColor(Colors.Grey.Darken2); });
            });
        });
    }
}
