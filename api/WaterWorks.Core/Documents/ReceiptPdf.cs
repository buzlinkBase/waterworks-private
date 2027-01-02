using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using WaterWorks.Core.Cashiering;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Documents;

/// <summary>
/// The official receipt. A reversed payment prints with a CANCELLED mark and its reason, so a receipt that was
/// taken back can't pass for a valid one.
/// </summary>
public static class ReceiptPdf
{
    static ReceiptPdf() => QuestPDF.Settings.License = LicenseType.Community;

    public static byte[] Render(PaymentDto payment, BillDocumentOptions options) =>
        Document.Create(document => document.Page(page => Compose(page, payment, options))).GeneratePdf();

    private static void Compose(PageDescriptor page, PaymentDto payment, BillDocumentOptions options)
    {
        string Money(decimal value) => $"{options.Currency} {value:N2}";

        page.Size(PageSizes.A5);
        page.Margin(24);
        page.DefaultTextStyle(x => x.FontSize(9));

        if (payment.Status == nameof(PaymentStatus.Reversed))
            page.Background().AlignMiddle().AlignCenter().Rotate(-35).Text("CANCELLED").FontSize(70).Bold().FontColor(Colors.Red.Lighten4);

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
                row.ConstantItem(140).AlignRight().Column(c =>
                {
                    c.Item().AlignRight().Text(payment.IsBiller ? "PAYMENT RECEIPT" : "OFFICIAL RECEIPT").FontSize(12).Bold();
                    c.Item().AlignRight().Text($"No. {payment.ReceiptNumber}").FontSize(11).Bold();
                    c.Item().AlignRight().Text(payment.TransactionDate.ToString("MMM d, yyyy", System.Globalization.CultureInfo.InvariantCulture)).FontSize(8);
                });
            });

            column.Item().LineHorizontal(0.75f);

            column.Item().Column(c =>
            {
                c.Item().Text(text => { text.Span("Received from  ").FontColor(Colors.Grey.Darken2); text.Span(payment.PayorName ?? payment.ConsumerName).Bold(); });
                c.Item().Text($"Account no. {payment.AccountNo} · {payment.ConsumerName}");
            });

            column.Item().Background(Colors.Grey.Lighten4).Padding(8).Column(c =>
            {
                c.Item().Text("The sum of").FontSize(8).FontColor(Colors.Grey.Darken2);
                c.Item().Text(AmountInWords.Pesos(payment.Amount)).FontSize(10).Bold();
                c.Item().AlignRight().Text(Money(payment.Amount)).FontSize(14).Bold();
            });

            column.Item().Text(text =>
            {
                text.Span("Paid by  ").FontColor(Colors.Grey.Darken2);
                text.Span(payment.ChannelName).Bold();
                if (!string.IsNullOrWhiteSpace(payment.Reference)) text.Span($" · {payment.Reference}");
            });

            if (payment.Allocations.Count > 0 || payment.AdvanceAmount > 0)
            {
                column.Item().Table(table =>
                {
                    table.ColumnsDefinition(c => { c.RelativeColumn(4); c.RelativeColumn(1.4f); });
                    table.Header(header =>
                    {
                        header.Cell().Background(Colors.Grey.Lighten3).Padding(4).Text("In payment of").Bold().FontSize(8);
                        header.Cell().Background(Colors.Grey.Lighten3).Padding(4).AlignRight().Text("Amount").Bold().FontSize(8);
                    });
                    foreach (var a in payment.Allocations)
                    {
                        table.Cell().BorderBottom(0.25f).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(a.Description);
                        table.Cell().BorderBottom(0.25f).BorderColor(Colors.Grey.Lighten2).Padding(4).AlignRight().Text(Money(a.Amount));
                    }
                    if (payment.AdvanceAmount > 0)
                    {
                        table.Cell().Padding(4).Text("Advance payment (credit for the next bills)");
                        table.Cell().Padding(4).AlignRight().Text(Money(payment.AdvanceAmount));
                    }
                });
            }

            if (payment.EarlyPaymentCredit > 0)
                column.Item().Text($"Early payment discount of {Money(payment.EarlyPaymentCredit)} credited to your next bill.").Bold();

            if (payment.Status == nameof(PaymentStatus.Reversed))
                column.Item().Text($"Cancelled: {payment.ReversalReason}").FontColor(Colors.Red.Darken2).Bold();

            column.Item().PaddingTop(10).Row(row =>
            {
                row.RelativeItem().Text($"{(payment.IsBiller ? "Posted" : "Received")} by {payment.ReceivedBy}").FontSize(8).FontColor(Colors.Grey.Darken2);
                row.RelativeItem().AlignRight().Text("Authorized signature: ____________________").FontSize(8);
            });

            if (!string.IsNullOrWhiteSpace(options.Footer))
                column.Item().Text(options.Footer).FontSize(8).FontColor(Colors.Grey.Darken2);
        });
    }
}
