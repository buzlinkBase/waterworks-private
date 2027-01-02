using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using WaterWorks.Core.Billing;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Documents;

/// <summary>What a statement needs from the location that is not on the bill itself.</summary>
public sealed record BillDocumentOptions(string LocationName, string? Header, string? Footer, string Currency = "PHP", string? Notice = null)
{
    /// <summary>For the settings preview: the location's own lines are marked, and a line left empty shows where it would print.</summary>
    public bool Guide { get; init; }
}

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

    /// <summary>A sample statement as a picture, drawn by the same code as the printed one, with the location's own lines marked.</summary>
    public static byte[] RenderPreview(BillDocumentOptions options, DateOnly today) =>
        Document.Create(document => document.Page(page =>
            {
                page.PageColor(Colors.White); // a picture is see-through where nothing is printed
                Compose(page, Sample(today), options with { Guide = true });
            }))
            .GenerateImages(new ImageGenerationSettings { ImageFormat = ImageFormat.Png, RasterDpi = 144 }).First();

    /// <summary>A made-up consumer billed this month, still owing last month's bill.</summary>
    private static BillDetail Sample(DateOnly today)
    {
        var month = new DateOnly(today.Year, today.Month, 1);
        var before = month.AddMonths(-1);
        return new BillDetail(Guid.Empty, "SAMPLE", nameof(BillStatus.Posted), month.ToString("MMMM yyyy", Invariant), Guid.Empty, "000123", "Juan Dela Cruz", "Purok 1, Poblacion",
            "Residential", "Poblacion", "Zone 1", "Route A", "M-0001", 110m, 131m, 21m, month.AddDays(4), "Sample", month.AddDays(7), month.AddDays(19), month.AddDays(24), month.AddDays(27),
            423.36m, 180m, 603.36m, [],
            [new BillLineDto(BillLineKind.Water, "Water", 21m, 18m, 378m), new BillLineDto(BillLineKind.Surcharge, "E-VAT (12%)", 1m, 12m, 45.36m)], month, month.AddMonths(1).AddDays(-1),
            new PreviousBillInfo(before.AddDays(7), before.AddDays(19), before, month.AddDays(-1), 100m, 110m, 10m),
            Remarks: new BillRemarks(21.17m, month.AddDays(24), 0m, null), CareOf: "Maria Dela Cruz");
    }

    /// <summary>Where the location's own lines print. Nothing when they are empty, except on the preview, which names the place.</summary>
    private static void OwnLines(ColumnDescriptor column, string? text, string place, BillDocumentOptions options, Action<IContainer, string> print)
    {
        var empty = string.IsNullOrWhiteSpace(text);
        if (!options.Guide) { if (!empty) print(column.Item(), text!); return; }
        var marked = column.Item().Background(Colors.Yellow.Lighten3).Padding(2);
        if (empty) marked.Text($"{place}: nothing yet. What you type prints here.").FontSize(8).Italic().FontColor(Colors.Grey.Darken2);
        else print(marked, text!);
    }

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

        if (options.Guide)
            page.Background().AlignMiddle().AlignCenter().Rotate(-35).Text("SAMPLE").FontSize(100).Bold().FontColor(Colors.Grey.Lighten3);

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
                    OwnLines(c, options.Header, "Under the name", options, (at, text) => at.Text(text).FontSize(8));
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
                    if (!string.IsNullOrWhiteSpace(bill.CareOf)) c.Item().Text(text => { text.Span("CARE OF:  ").FontSize(8); text.Span(bill.CareOf); });
                    c.Item().Text(text => { text.Span("CLASS:  ").FontSize(8); text.Span($"{bill.Classification} · {bill.RouteName}"); });
                });
            });
            OwnLines(column, options.Notice, "Under the customer's details", options, (at, text) => at.Text(text).FontSize(8));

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
                table.Cell().Text("NOTE:").Bold();
                table.Cell().Border(0.5f).PaddingHorizontal(3).Text("TOTAL UNPAID AMOUNT").Bold();
                table.Cell().Border(0.5f).PaddingHorizontal(3).AlignRight().Text(Amount(bill.UnpaidBefore)).Bold();
            });
            if (bill.AdvanceBefore > 0) column.Item().Element(e => AdvanceTable(e, bill));
            var remarks = bill.Remarks ?? BillRemarks.None;
            column.Item().Row(row =>
            {
                row.RelativeItem(5.4f).PaddingRight(12).Column(c =>
                {
                    c.Spacing(2);
                    // A date is never split over two lines at its hyphens.
                    static string Whole(DateOnly value) => Day(value).Replace('-', '\u2011');
                    void Note(string text) => c.Item().Row(note =>
                    {
                        note.ConstantItem(9).Text("*").FontSize(8);
                        note.RelativeItem().Text(text).FontSize(8);
                    });
                    if (remarks.EarlyCredited > 0)
                        Note($"Thank you for paying early. Your early payment discount of {Money(remarks.EarlyCredited)} was credited to your account and is already counted in this bill.");
                    if (bill.AmountToPay == 0)
                    {
                        Note(bill.AdvanceBefore > 0 ? "Your advance payment or credit covers this bill. There is nothing to pay." : "There is nothing to pay on this bill.");
                        return;
                    }
                    Note($"To avoid inconvenience of water service disconnection, please settle your account on or before {Whole(bill.DueDate)}. Service may be disconnected on {Whole(bill.DisconnectionDate)}.");
                    Note("If payment has been made after the due date, please disregard the unpaid amount indicated.");
                    if (remarks.EarlyUntil is { } until)
                        Note($"Early payment discount: pay the total amount due on or before {Whole(until)} and {Money(remarks.EarlyDiscount)} will be applied to your next billing.");
                    if (remarks.LateAfter is { } after)
                        Note($"Charge for late payment: {Money(remarks.LateCharge)} will be added to your next billing if this bill is unpaid after {Whole(after)}.");
                });
                row.RelativeItem(5f).Column(c =>
                {
                    c.Spacing(6);
                    if (bill.AmountToPay > 0) c.Item().AlignRight().Text("FOR DISCONNECTION. DISREGARD IF PAID").FontSize(8);
                    c.Item().Row(total =>
                    {
                        total.RelativeItem().PaddingLeft(3).Text("TOTAL AMOUNT DUE").Bold().FontSize(11);
                        total.AutoItem().Text(Money(bill.AmountToPay)).Bold().FontSize(12).Underline();
                    });
                });
            });

            // What paying late or early does to the next bill, and the senior citizen discount this bill was given.
            column.Item().Column(c =>
            {
                c.Item().Text("REMARKS:").Bold();
                c.Item().Table(table =>
                {
                    table.ColumnsDefinition(w => { for (var i = 0; i < 3; i++) { w.RelativeColumn(1.5f); w.RelativeColumn(); } });
                    void Remark(string label, decimal value)
                    {
                        table.Cell().Border(0.5f).PaddingHorizontal(3).PaddingVertical(2).Text(label).FontSize(8);
                        table.Cell().Border(0.5f).PaddingHorizontal(3).PaddingVertical(2).AlignRight().Text(Money(value)).FontSize(8).Bold();
                    }
                    Remark("Charge for Late Payment", remarks.LateCharge);
                    Remark("Early Payment Discount", remarks.EarlyDiscount);
                    Remark("Senior Citizen Discount", -bill.Lines.Where(l => l.Kind == BillLineKind.Discount && l.Description.Contains("senior", StringComparison.OrdinalIgnoreCase)).Sum(l => l.Amount));
                });
                OwnLines(c, options.Footer, "At the foot of the statement", options, (at, footer) => at.Border(0.5f).Padding(3).AlignCenter().Text(text => { text.AlignCenter(); text.Span(footer).Bold(); }));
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
                void Line(string label, decimal value, bool bold = true)
                {
                    table.Cell().Text(string.Empty);
                    var l = table.Cell().Border(0.5f).PaddingHorizontal(3).PaddingVertical(1).Text(label);
                    var v = table.Cell().Border(0.5f).PaddingHorizontal(3).PaddingVertical(1).AlignRight().Text(Amount(value));
                    if (bold) { l.Bold(); v.Bold(); }
                }
                Line("ADVANCE BEFORE THIS BILL", bill.AdvanceBefore);
                // Part of the line above, not added to it. When an old balance used some of it up, only the note tells of it.
                if (bill.Remarks is { EarlyCredited: > 0 } early && early.EarlyCredited <= bill.AdvanceBefore)
                    Line($"INCLUDES EARLY PAYMENT DISCOUNT{(early.EarlyCreditedFor is { } months ? $" ({months.ToUpperInvariant()})" : "")}", early.EarlyCredited, bold: false);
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
