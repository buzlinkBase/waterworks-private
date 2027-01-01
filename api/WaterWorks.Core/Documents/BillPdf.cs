using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using WaterWorks.Core.Billing;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Documents;

/// <summary>What a statement needs from the location that is not on the bill itself.</summary>
public sealed record BillDocumentOptions(string LocationName, string? Header, string? Footer, string Currency = "PHP", string? Notice = null);

/// <summary>
/// The printable Statement of Account, one A4 page each, in the order given (a run prints in route order, so the pile is
/// in delivery order): the consumer, the current bill with its add-ons, the previous unpaid amount, the total due and
/// the remarks. A draft carries a DRAFT mark so a proof copy is never mistaken for a statement.
/// </summary>
public static class BillPdf
{
    static BillPdf() => QuestPDF.Settings.License = LicenseType.Community;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly float[] DetailColumns = [1.25f, 1.25f, 1f, 1f, 0.9f, 0.9f, 1.1f, 1.5f];

    public static byte[] Render(IReadOnlyList<BillDetail> bills, BillDocumentOptions options) =>
        Document.Create(document =>
        {
            foreach (var bill in bills) document.Page(page => Compose(page, bill, options));
        }).GeneratePdf();

    private static string Day(DateOnly? value) => value?.ToString("dd-MMM-yy", Invariant) ?? string.Empty;
    private static string Amount(decimal value) => value.ToString("N2", Invariant);
    private static string Reading(decimal value) => value.ToString("0.###", Invariant);

    private static void Compose(PageDescriptor page, BillDetail bill, BillDocumentOptions options)
    {
        string Money(decimal value) => $"{options.Currency} {Amount(value)}";

        page.Size(PageSizes.A4);
        page.Margin(30);
        page.DefaultTextStyle(x => x.FontSize(9));

        if (bill.State == nameof(BillStatus.Draft))
            page.Background().AlignMiddle().AlignCenter().Rotate(-35).Text("DRAFT").FontSize(110).Bold().FontColor(Colors.Grey.Lighten3);

        var water = bill.Lines.Where(l => l.Kind == BillLineKind.Water).Sum(l => l.Amount);
        var surcharges = bill.Lines.Where(l => l.Kind == BillLineKind.Surcharge).ToList();
        var consumerCharges = bill.Lines.Where(l => l.Kind == BillLineKind.ConsumerCharge).ToList();
        var penalties = bill.Lines.Where(l => l.Kind == BillLineKind.Penalty).ToList();
        var discounts = bill.Lines.Where(l => l.Kind is BillLineKind.Discount or BillLineKind.EarlyPayment).ToList();

        page.Content().Column(column =>
        {
            column.Spacing(6);

            // Who is billing, and what this is.
            column.Item().Row(row =>
            {
                row.RelativeItem().Column(c =>
                {
                    c.Item().Text(options.LocationName).FontSize(15).Bold();
                    if (!string.IsNullOrWhiteSpace(options.Header)) c.Item().Text(options.Header).FontSize(8);
                });
                row.ConstantItem(150).AlignRight().Column(c =>
                {
                    c.Item().AlignRight().Text(bill.BillNumber is { } number ? $"Bill no. {number}" : "Not yet numbered").FontSize(8);
                    c.Item().AlignRight().Text(bill.PeriodName).FontSize(8);
                });
            });
            column.Item().AlignCenter().Text("STATEMENT OF ACCOUNT").FontSize(15).Bold();

            // Who is billed.
            column.Item().Row(row =>
            {
                row.RelativeItem().Table(table =>
                {
                    table.ColumnsDefinition(c => { c.ConstantColumn(95); c.RelativeColumn(); });
                    void Pair(string label, string? value, bool strong)
                    {
                        table.Cell().Text(label).FontSize(8);
                        var text = table.Cell().Text(value ?? "—");
                        if (strong) text.Bold().FontSize(11);
                    }
                    Pair("CUSTOMER CODE", bill.AccountNo, true);
                    Pair("CUSTOMER NAME", bill.ConsumerName, true);
                    Pair("METER NUMBER", bill.MeterNo, true);
                    Pair("AREA:", $"{bill.BarangayName}, {bill.ZoneName}", false);
                });
                row.RelativeItem().PaddingLeft(10).Column(c =>
                {
                    c.Item().Text(text => { text.Span("ADDRESS:  ").FontSize(8); text.Span(bill.Address ?? "—"); });
                    c.Item().Text(text => { text.Span("CLASS:  ").FontSize(8); text.Span($"{bill.Classification} · {bill.RouteName}"); });
                });
            });
            if (!string.IsNullOrWhiteSpace(options.Notice))
                column.Item().Text(options.Notice).FontSize(8);

            // The bill of this period.
            column.Item().Element(e => Band(e, $"CURRENT BILL DETAILS: {bill.PeriodName.ToUpperInvariant()}"));
            column.Item().Element(e => DetailTable(e, "BILL AMOUNT", bill.BillDate, bill.DueDate, bill.PeriodFrom, bill.PeriodTo,
                Reading(bill.PreviousReading), Reading(bill.CurrentReading), Reading(bill.Consumption), Amount(water)));
            // Months that were never billed before are named, with their water, so the consumer sees why this bill is larger.
            if (bill.CoveredMonths is { Count: > 0 } earlier)
                column.Item().Text($"* Includes earlier months that were not billed: {string.Join(", ", earlier.Select(m => m.Usage > 0 ? $"{m.Name} ({Reading(m.Usage)} m³)" : m.Name))}.").FontSize(8);
            column.Item().Table(table =>
            {
                table.ColumnsDefinition(c => { c.RelativeColumn(5.4f); c.RelativeColumn(3.5f); c.RelativeColumn(1.5f); });
                void Line(string label, string value, bool bold = false)
                {
                    table.Cell().Text(string.Empty);
                    var l = table.Cell().Border(0.5f).PaddingHorizontal(3).PaddingVertical(1).Text(label);
                    var v = table.Cell().Border(0.5f).PaddingHorizontal(3).PaddingVertical(1).AlignRight().Text(value);
                    if (bold) { l.Bold(); v.Bold(); }
                }
                foreach (var s in surcharges) Line($"ADD: {s.Description.ToUpperInvariant()}", Amount(s.Amount));
                foreach (var k in consumerCharges) Line($"ADD: {k.Description.ToUpperInvariant()}", Amount(k.Amount));
                foreach (var p in penalties) Line($"ADD: {p.Description.ToUpperInvariant()}", Amount(p.Amount));
                foreach (var d in discounts) Line($"LESS: {d.Description.ToUpperInvariant()}", Amount(-d.Amount));
                Line("TOTAL CURRENT DUE :", Amount(bill.CurrentCharges), bold: true);
            });

            // What was owed before, and the total.
            column.Item().Element(e => Band(e, "PREVIOUS BILL DETAILS"));
            var previous = bill.Previous;
            column.Item().Element(e => DetailTable(e, "UNPAID BILL AMOUNT", previous?.BillDate, previous?.DueDate, previous?.PeriodFrom, previous?.PeriodTo,
                previous is null ? string.Empty : Reading(previous.PreviousReading), previous is null ? string.Empty : Reading(previous.CurrentReading),
                previous is null ? string.Empty : Reading(previous.Consumption), Amount(bill.UnpaidBefore)));
            column.Item().Table(table =>
            {
                table.ColumnsDefinition(c => { c.RelativeColumn(5.4f); c.RelativeColumn(3.5f); c.RelativeColumn(1.5f); });
                table.Cell().Border(0.5f).PaddingLeft(3).Text("NOTE:").Bold();
                table.Cell().Border(0.5f).PaddingHorizontal(3).Text("TOTAL UNPAID AMOUNT").Bold();
                table.Cell().Border(0.5f).PaddingHorizontal(3).AlignRight().Text(Amount(bill.UnpaidBefore)).Bold();
            });
            if (bill.AdvanceBefore > 0) column.Item().Element(e => AdvanceTable(e, bill));
            column.Item().Row(row =>
            {
                row.RelativeItem(5.4f).Column(c =>
                {
                    if (bill.AmountToPay == 0)
                    {
                        c.Item().Text(bill.AdvanceBefore > 0 ? "* Your advance payment or credit covers this bill. There is nothing to pay." : "* There is nothing to pay on this bill.").FontSize(8);
                        return;
                    }
                    c.Item().Text($"* To avoid disconnection of your water service, please settle your account on or before {Day(bill.DueDate)}.").FontSize(8);
                    c.Item().Text("* If payment has been made after the due date, please disregard the unpaid amount indicated.").FontSize(8);
                });
                row.RelativeItem(5f).Column(c =>
                {
                    if (bill.PreviousBalance > 0)
                        c.Item().AlignRight().Text($"FOR DISCONNECTION ({Day(bill.DisconnectionDate)}). DISREGARD IF PAID").FontSize(7);
                    c.Item().Row(total =>
                    {
                        total.RelativeItem().Text("TOTAL AMOUNT DUE").Bold().FontSize(11);
                        total.AutoItem().Text(Money(bill.AmountToPay)).Bold().FontSize(12).Underline();
                    });
                });
            });

            // What the penalty and the discounts came to.
            if (penalties.Count > 0 || discounts.Count > 0)
            {
                column.Item().Border(0.5f).Column(c =>
                {
                    c.Item().Background(Colors.Grey.Lighten3).PaddingHorizontal(3).Text("REMARKS:").Bold();
                    c.Item().Row(row =>
                    {
                        if (penalties.Count > 0)
                            row.RelativeItem().BorderRight(0.5f).Padding(3).Row(cell =>
                            {
                                cell.RelativeItem().Text("Charge for Late Payment");
                                cell.AutoItem().Text(Money(penalties.Sum(p => p.Amount))).Bold();
                            });
                        foreach (var d in discounts)
                            row.RelativeItem().BorderRight(0.5f).Padding(3).Row(cell =>
                            {
                                cell.RelativeItem().Text(d.Description);
                                cell.AutoItem().Text(Money(-d.Amount)).Bold();
                            });
                    });
                });
            }

            if (bill.AmountToPay == 0 && string.IsNullOrWhiteSpace(options.Footer)) return;
            column.Item().Border(0.5f).Padding(3).Column(c =>
            {
                if (bill.AmountToPay > 0) c.Item().Text($"A penalty is charged on what is unpaid after {Day(bill.PenaltyDate)}, and service may be disconnected on {Day(bill.DisconnectionDate)}.").FontSize(8);
                if (!string.IsNullOrWhiteSpace(options.Footer)) c.Item().AlignCenter().Text(options.Footer).Bold();
            });
        });
    }

    /// <summary>The money held in advance: how much there was, how much this bill used, and what is left for the next ones.</summary>
    private static void AdvanceTable(IContainer container, BillDetail bill) =>
        container.Column(column =>
        {
            column.Spacing(6);
            column.Item().Element(e => Band(e, "ADVANCE PAYMENT / CREDIT"));
            column.Item().Table(table =>
            {
                table.ColumnsDefinition(c => { c.RelativeColumn(5.4f); c.RelativeColumn(3.5f); c.RelativeColumn(1.5f); });
                void Line(string label, decimal value)
                {
                    table.Cell().Text(string.Empty);
                    table.Cell().Border(0.5f).PaddingHorizontal(3).PaddingVertical(1).Text(label).Bold();
                    table.Cell().Border(0.5f).PaddingHorizontal(3).PaddingVertical(1).AlignRight().Text(Amount(value)).Bold();
                }
                Line("ADVANCE BEFORE THIS BILL", bill.AdvanceBefore);
                Line("LESS: APPLIED TO THIS BILL", bill.AdvanceApplied);
                Line("ADVANCE LEFT FOR NEXT BILLS", bill.AdvanceLeft);
            });
        });

    private static void Band(IContainer container, string title) =>
        container.Background(Colors.Black).AlignCenter().PaddingVertical(1).Text(title).FontColor(Colors.White).Bold().FontSize(9);

    /// <summary>The table both halves of the statement use: dates, the period covered, the readings, the use and an amount.</summary>
    private static void DetailTable(IContainer container, string amountTitle, DateOnly? printed, DateOnly? due, DateOnly? from, DateOnly? to,
        string previousReading, string presentReading, string consumption, string amount) =>
        container.Table(table =>
        {
            table.ColumnsDefinition(c => { foreach (var width in DetailColumns) c.RelativeColumn(width); });
            IContainer Head(IContainer x) => x.Border(0.5f).PaddingVertical(1).AlignCenter().AlignMiddle();
            IContainer Body(IContainer x) => x.Border(0.5f).PaddingVertical(2).AlignCenter();

            table.Header(header =>
            {
                header.Cell().RowSpan(2).Element(Head).Text("DATE PRINTED").FontSize(8);
                header.Cell().RowSpan(2).Element(Head).Text("DATE DUE").FontSize(8);
                header.Cell().ColumnSpan(2).Element(Head).Text("PERIOD COVERED").FontSize(8);
                header.Cell().ColumnSpan(2).Element(Head).Text("READINGS").FontSize(8);
                header.Cell().RowSpan(2).Element(Head).Text("CONSUMPTION").FontSize(8);
                header.Cell().RowSpan(2).Element(Head).Text(amountTitle).FontSize(8);
                foreach (var title in new[] { "FROM", "TO", "PREVIOUS", "PRESENT" }) header.Cell().Element(Head).Text(title).FontSize(8);
            });
            table.Cell().Element(Body).Text(Day(printed));
            table.Cell().Element(Body).Text(Day(due));
            table.Cell().Element(Body).Text(Day(from));
            table.Cell().Element(Body).Text(Day(to));
            table.Cell().Element(Body).Text(previousReading);
            table.Cell().Element(Body).Text(presentReading);
            table.Cell().Element(Body).Text(consumption);
            table.Cell().Element(Body).AlignRight().PaddingRight(3).Text(amount);
        });
}
