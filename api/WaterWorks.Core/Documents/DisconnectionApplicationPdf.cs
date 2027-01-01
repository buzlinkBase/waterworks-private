using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using WaterWorks.Core.Disconnections;

namespace WaterWorks.Core.Documents;

/// <summary>The application a consumer signs to have their own service disconnected: filled in from an order, or blank to complete by hand. One page.</summary>
public static class DisconnectionApplicationPdf
{
    /// <summary>The choices on the blank form, the same as on the screen.</summary>
    private static readonly string[] Reasons = ["Moving out", "The property will be empty", "Repairs or renovation", "Property sold or transferred"];

    static DisconnectionApplicationPdf() => QuestPDF.Settings.License = LicenseType.Community;

    /// <param name="form">What was applied for. Null: a blank form.</param>
    public static byte[] Render(ApplicationForm? form, decimal reconnectionFee, DateOnly today, BillDocumentOptions options) =>
        Document.Create(document => document.Page(page => Compose(page, form, reconnectionFee, today, options))).GeneratePdf();

    private static string Day(DateOnly d) => d.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture);

    private static void Compose(PageDescriptor page, ApplicationForm? form, decimal reconnectionFee, DateOnly today, BillDocumentOptions options)
    {
        string Money(decimal value) => $"{options.Currency} {value.ToString("N2", CultureInfo.InvariantCulture)}";

        page.Size(PageSizes.A4);
        page.Margin(38);
        page.DefaultTextStyle(x => x.FontSize(10));
        page.Content().Column(column =>
        {
            column.Spacing(9);
            column.Item().Column(c =>
            {
                c.Item().Text(options.LocationName).FontSize(16).Bold();
                if (!string.IsNullOrWhiteSpace(options.Header)) c.Item().Text(options.Header).FontSize(9).FontColor(Colors.Grey.Darken2);
            });
            column.Item().LineHorizontal(0.75f);
            column.Item().Text("APPLICATION FOR DISCONNECTION").FontSize(14).Bold();
            column.Item().Row(row =>
            {
                row.Spacing(18);
                Field(row.RelativeItem(), "Application no.", form?.OrderNumber);
                Field(row.RelativeItem(), "Date", form is null ? null : Day(form.AppliedOn));
            });

            Section(column, "Consumer");
            column.Item().Row(row =>
            {
                row.Spacing(18);
                Field(row.RelativeItem(2), "Name on the account", form?.Name);
                Field(row.RelativeItem(), "Account no.", form?.AccountNo);
            });
            Field(column.Item(), "Service address", form?.Address);
            column.Item().Row(row =>
            {
                row.Spacing(18);
                Field(row.RelativeItem(), "Contact no.", form?.ContactNo);
                Field(row.RelativeItem(), "Meter no.", form?.MeterNo);
            });

            Section(column, "Request");
            if (form is null) BlankReasons(column);
            else Field(column.Item(), "Reason", form.Reason);
            Field(column.Item(), "Disconnect on or after", form is null ? null : form.WantedOn is { } day ? Day(day) : "As soon as approved");
            if (form is null) Field(column.Item(), "Notes", null);

            column.Item().Background(Colors.Grey.Lighten4).Padding(10).Column(c =>
            {
                c.Spacing(4);
                c.Item().Text("I ask that the water service of this account be disconnected. I understand that:");
                var terms = new List<string>
                {
                    form is { Balance: > 0 }
                        ? $"Anything owed stays payable. The account owes {Money(form.Balance)} as of {Day(today)}."
                        : "Anything owed on the account stays payable.",
                    "Water used up to the disconnection will be charged to the account.",
                    reconnectionFee > 0
                        ? $"To have the service restored, everything owed and the reconnection fee, now {Money(reconnectionFee)}, must be paid first."
                        : "To have the service restored, everything owed must be paid first.",
                };
                foreach (var term in terms)
                    c.Item().Row(r => { r.ConstantItem(12).Text("•"); r.RelativeItem().Text(term); });
            });

            column.Item().PaddingTop(20).Row(row =>
            {
                row.Spacing(18);
                Signature(row.RelativeItem(2), "Applicant (printed name and signature)", form?.AppliedBy);
                Signature(row.RelativeItem(), "Date signed", null);
            });
            Field(column.Item(), "If not the account holder: relationship and ID shown", null);

            Section(column, "For office use");
            column.Item().PaddingTop(14).Row(row =>
            {
                row.Spacing(18);
                Signature(row.RelativeItem(), "Received by", form?.ReceivedBy);
                Signature(row.RelativeItem(), "Approved by", form?.ApprovedBy);
            });
            if (!string.IsNullOrWhiteSpace(options.Footer)) column.Item().Text(options.Footer).FontSize(8.5f).FontColor(Colors.Grey.Darken2);
        });
    }

    private static void Section(ColumnDescriptor column, string title) =>
        column.Item().Background(Colors.Grey.Lighten3).PaddingVertical(3).PaddingHorizontal(6).Text(title).Bold();

    /// <summary>A label over its value, on a line to write on when there is none.</summary>
    private static void Field(IContainer container, string label, string? value) => container.Column(c =>
    {
        c.Item().Text(label).FontSize(8).FontColor(Colors.Grey.Darken2);
        c.Item().MinHeight(17).BorderBottom(0.5f).BorderColor(Colors.Grey.Medium).PaddingBottom(2).Text(value ?? "");
    });

    private static void Signature(IContainer container, string label, string? name) => container.Column(c =>
    {
        c.Item().MinHeight(16).AlignBottom().Text(name ?? "");
        c.Item().LineHorizontal(0.5f);
        c.Item().Text(label).FontSize(8).FontColor(Colors.Grey.Darken2);
    });

    private static void BlankReasons(ColumnDescriptor column) => column.Item().Column(c =>
    {
        c.Spacing(6);
        c.Item().Text("Reason").FontSize(8).FontColor(Colors.Grey.Darken2);
        foreach (var pair in Reasons.Chunk(2))
            c.Item().Row(row => { foreach (var reason in pair) Choice(row.RelativeItem(), reason); });
        c.Item().Row(row =>
        {
            Choice(row.ConstantItem(56), "Other:");
            row.RelativeItem().AlignBottom().LineHorizontal(0.5f).LineColor(Colors.Grey.Medium);
        });
    });

    private static void Choice(IContainer container, string text) => container.Row(row =>
    {
        row.ConstantItem(17).PaddingTop(1.5f).Width(10).Height(10).Border(0.75f);
        row.RelativeItem().Text(text);
    });
}
