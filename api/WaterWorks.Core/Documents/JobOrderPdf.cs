using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using WaterWorks.Core.Common;
using WaterWorks.Core.Maintenance;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Documents;

/// <summary>Wording and boxes the maintenance papers share.</summary>
internal static class MaintenancePaper
{
    public static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
    public static string When(DateTime? utc) => utc is { } at ? LocalClock.ToLocal(at).ToString("MMM d, yyyy h:mm tt", Culture) : "";
    public static string Day(DateOnly? day) => day?.ToString("MMM d, yyyy", Culture) ?? "";
    public static string Number(decimal value) => value.ToString("#,##0.###", Culture);
    public static string Money(decimal value) => value.ToString("N2", Culture);
    public static string Place(JobOrderDto j) => string.Join(" · ", new[] { j.ConsumerName is null ? null : $"{j.ConsumerName} ({j.AccountNo})", j.AssetName is null ? null : $"{j.AssetCode} {j.AssetName}", j.Address, j.ZoneName }.Where(x => !string.IsNullOrWhiteSpace(x)));

    public static IContainer Head(IContainer c) => c.Border(0.5f).BorderColor(Colors.Grey.Medium).Background(Colors.Grey.Lighten3).Padding(3);
    public static IContainer Cell(IContainer c) => c.ShowEntire().Border(0.5f).BorderColor(Colors.Grey.Medium).Padding(3);

    public static void Pages(PageDescriptor page) => page.Footer().AlignRight().Text(t => { t.Span("Page "); t.CurrentPageNumber(); t.Span(" of "); t.TotalPages(); });
}

/// <summary>
/// One job order. Before the work is done it is a form: what to do, what to bring, and room to write what happened. After, it is
/// the report of the work: what was found and done, what it took, and who checked it.
/// </summary>
public static class JobOrderPdf
{
    static JobOrderPdf() => QuestPDF.Settings.License = LicenseType.Community;

    public static byte[] Render(JobOrderDetail job, DateOnly today, BillDocumentOptions options) => Document.Create(d => d.Page(page => Compose(page, job, today, options))).GeneratePdf();

    private static void Compose(PageDescriptor page, JobOrderDetail d, DateOnly today, BillDocumentOptions options)
    {
        var j = d.Job;
        var done = j.DoneAt is not null;
        page.Size(PageSizes.A4);
        page.Margin(28);
        page.DefaultTextStyle(x => x.FontSize(9));
        page.Header().PaddingBottom(8).Row(row =>
        {
            row.RelativeItem().Column(c =>
            {
                c.Item().Text(done ? "Job completion report" : "Job order").FontSize(15).Bold();
                c.Item().Text($"{options.LocationName} · printed {MaintenancePaper.Day(today)}");
            });
            row.ConstantItem(170).AlignRight().Column(c =>
            {
                c.Item().AlignRight().Text(j.JobNumber).FontSize(14).Bold();
                c.Item().AlignRight().Text(j.Priority == MaintenancePriority.Emergency ? "EMERGENCY" : $"{j.Priority} priority").Bold();
            });
        });
        MaintenancePaper.Pages(page);
        page.Content().Column(column =>
        {
            column.Spacing(8);
            column.Item().Table(table =>
            {
                table.ColumnsDefinition(c => { c.ConstantColumn(82); c.RelativeColumn(); c.ConstantColumn(82); c.RelativeColumn(); });
                void Pair(string label, string? value)
                {
                    table.Cell().Element(MaintenancePaper.Head).Text(label).Bold().FontSize(8);
                    table.Cell().Element(MaintenancePaper.Cell).Text(value ?? "");
                }
                Pair("Problem", j.ProblemType); Pair("Reported", MaintenancePaper.When(j.ReportedAt));
                Pair("Place", MaintenancePaper.Place(j)); Pair("Finish by", MaintenancePaper.When(j.RepairDueAt));
                Pair("Contact", string.Join(" · ", new[] { j.ContactName, j.ContactNo }.Where(x => x is not null))); Pair("Meter", d.MeterNo);
                Pair("Given to", string.Join(", ", new[] { j.CrewName, j.TechnicianName }.Where(x => x is not null))); Pair("Scheduled", MaintenancePaper.Day(j.ScheduledOn));
                Pair("Started", MaintenancePaper.When(j.StartedAt)); Pair("Finished", MaintenancePaper.When(j.DoneAt));
            });
            column.Item().Text(t => { t.Span("What is wrong: ").Bold(); t.Span(j.Description); });
            if (d.Requests.Count > 0) column.Item().Text(t => { t.Span("Reported by: ").Bold(); t.Span(string.Join("; ", d.Requests.Select(r => $"{r.RequestNumber} {r.ReporterName}"))); });

            if (d.Tasks.Count > 0) column.Item().Column(c =>
            {
                c.Item().Text("Checklist").FontSize(10.5f).Bold();
                foreach (var t in d.Tasks) c.Item().Text($"[{(t.DoneAt is null ? "  " : "x")}] {t.Description}");
            });

            if (done) Used(column, d, options);
            else Blank(column, d);

            if (done)
            {
                column.Item().Column(c =>
                {
                    c.Spacing(3);
                    c.Item().Text("What was found and done").FontSize(10.5f).Bold();
                    if (d.Cause is not null) c.Item().Text(t => { t.Span("Cause: ").Bold(); t.Span(d.Cause); });
                    c.Item().Text(t => { t.Span("Done: ").Bold(); t.Span(d.ActionTaken ?? ""); });
                    if (d.NewMeterNo is not null) c.Item().Text(t => { t.Span("Meter: ").Bold(); t.Span($"{d.OldMeterNo ?? "none"}{(d.OldMeterReading is { } r ? $" at {MaintenancePaper.Number(r)}" : "")} replaced by {d.NewMeterNo}"); });
                    if (d.WaterLost is { } lost) c.Item().Text(t => { t.Span("Water lost, estimated: ").Bold(); t.Span($"{MaintenancePaper.Number(lost)} m³"); });
                    c.Item().Text(t => { t.Span("Hours of work: ").Bold(); t.Span($"{MaintenancePaper.Number(d.WorkHours ?? 0m)}{(j.HoldHours > 0 ? $", and {MaintenancePaper.Number(j.HoldHours)} on hold" : "")}"); });
                });
            }
            column.Item().ShowEntire().PaddingTop(26).Row(row =>
            {
                row.Spacing(18);
                void Sign(string name, string role) => row.RelativeItem().Column(c =>
                {
                    c.Item().AlignCenter().Text(name.Length == 0 ? " " : name);
                    c.Item().LineHorizontal(0.5f);
                    c.Item().AlignCenter().Text(role).FontSize(8);
                });
                Sign(done ? d.DoneBy ?? "" : "", "Work done by");
                Sign(d.VerifiedBy ?? "", "Checked by");
                Sign("", "Consumer or representative");
            });
        });
    }

    private static void Used(ColumnDescriptor column, JobOrderDetail d, BillDocumentOptions options)
    {
        if (d.Lines.Count == 0) return;
        column.Item().Text("Cost").FontSize(10.5f).Bold();
        column.Item().Table(table =>
        {
            table.ColumnsDefinition(c => { c.ConstantColumn(52); c.RelativeColumn(); c.ConstantColumn(56); c.ConstantColumn(56); c.ConstantColumn(66); c.ConstantColumn(72); });
            table.Header(h => { foreach (var text in new[] { "Kind", "Item", "Planned", "Used", $"Each ({options.Currency})", $"Cost ({options.Currency})" }) h.Cell().Element(MaintenancePaper.Head).Text(text).Bold().FontSize(8); });
            foreach (var l in d.Lines)
            {
                table.Cell().Element(MaintenancePaper.Cell).Text(l.Kind.ToString());
                table.Cell().Element(MaintenancePaper.Cell).Text(l.Description);
                table.Cell().Element(MaintenancePaper.Cell).AlignRight().Text($"{MaintenancePaper.Number(l.Planned)} {l.Unit}");
                table.Cell().Element(MaintenancePaper.Cell).AlignRight().Text($"{MaintenancePaper.Number(l.Used)} {l.Unit}");
                table.Cell().Element(MaintenancePaper.Cell).AlignRight().Text(MaintenancePaper.Money(l.UnitCost));
                table.Cell().Element(MaintenancePaper.Cell).AlignRight().Text(MaintenancePaper.Money(l.UsedCost));
            }
        });
        column.Item().AlignRight().Text($"Estimate {MaintenancePaper.Money(d.Job.EstimatedCost)} · Actual {options.Currency} {MaintenancePaper.Money(d.Job.ActualCost)}").Bold();
    }

    private static void Blank(ColumnDescriptor column, JobOrderDetail d)
    {
        column.Item().Text("Materials and hours").FontSize(10.5f).Bold();
        column.Item().Table(table =>
        {
            table.ColumnsDefinition(c => { c.RelativeColumn(); c.ConstantColumn(80); c.ConstantColumn(90); });
            table.Header(h => { foreach (var text in new[] { "Item", "Planned", "Used" }) h.Cell().Element(MaintenancePaper.Head).Text(text).Bold().FontSize(8); });
            foreach (var l in d.Lines)
            {
                table.Cell().Element(MaintenancePaper.Cell).Text(l.Description);
                table.Cell().Element(MaintenancePaper.Cell).AlignRight().Text($"{MaintenancePaper.Number(l.Planned)} {l.Unit}");
                table.Cell().Element(MaintenancePaper.Cell).Text("");
            }
            for (var i = 0; i < 4; i++)
                for (var n = 0; n < 3; n++) table.Cell().Element(MaintenancePaper.Cell).MinHeight(14).Text("");
        });
        column.Item().ShowEntire().Column(c =>
        {
            c.Spacing(9);
            foreach (var label in new[] { "Started (date and time)", "Finished (date and time)", "On hold, and why", "Cause found", "What was done", "Old meter no. and reading", "New meter no. and reading", "Water lost, estimated (m³)" })
                c.Item().Row(row => { row.ConstantItem(150).Text(label); row.RelativeItem().AlignBottom().LineHorizontal(0.5f); });
        });
    }
}

/// <summary>A day's jobs for the crew, the most urgent first, with room to write what happened.</summary>
public static class JobDaySheetPdf
{
    static JobDaySheetPdf() => QuestPDF.Settings.License = LicenseType.Community;

    public static byte[] Render(IReadOnlyList<JobOrderDto> jobs, DateOnly day, BillDocumentOptions options) => Document.Create(document => document.Page(page =>
    {
        page.Size(PageSizes.A4.Landscape());
        page.Margin(22);
        page.DefaultTextStyle(x => x.FontSize(8.5f));
        page.Header().PaddingBottom(8).Column(c =>
        {
            c.Item().Text("Jobs of the day").FontSize(14).Bold();
            c.Item().Text($"{options.LocationName} · {day.ToString("dddd, MMMM d, yyyy", MaintenancePaper.Culture)} · {jobs.Count} job{(jobs.Count == 1 ? "" : "s")}");
        });
        MaintenancePaper.Pages(page);
        page.Content().Column(column =>
        {
            foreach (var crew in jobs.GroupBy(j => j.CrewName ?? j.TechnicianName ?? "Not given to anyone").OrderBy(g => g.Key))
            {
                column.Item().PaddingTop(6).PaddingBottom(3).Text(crew.Key).FontSize(10.5f).Bold();
                column.Item().Table(table =>
                {
                    table.ColumnsDefinition(c => { c.ConstantColumn(66); c.RelativeColumn(2.4f); c.RelativeColumn(2.6f); c.ConstantColumn(86); c.ConstantColumn(56); c.ConstantColumn(56); c.RelativeColumn(2f); });
                    table.Header(h => { foreach (var text in new[] { "Job", "Place", "Work", "Finish by", "Started", "Finished", "What was done" }) h.Cell().Element(MaintenancePaper.Head).Text(text).Bold().FontSize(7.5f); });
                    foreach (var j in crew)
                    {
                        IContainer Cell() => table.Cell().Element(MaintenancePaper.Cell).MinHeight(40);
                        Cell().Column(c => { c.Item().Text(j.JobNumber).Bold(); c.Item().Text(j.Priority == MaintenancePriority.Emergency ? "EMERGENCY" : j.Priority.ToString()).FontSize(7.5f); });
                        Cell().Column(c => { c.Item().Text(MaintenancePaper.Place(j)); if (j.ContactNo is not null) c.Item().Text($"{j.ContactName} {j.ContactNo}"); });
                        Cell().Column(c => { c.Item().Text(j.ProblemType).Bold(); c.Item().Text(j.Description.Length > 220 ? j.Description[..220] + "…" : j.Description); });
                        Cell().Text(MaintenancePaper.When(j.RepairDueAt));
                        Cell(); Cell(); Cell();
                    }
                });
            }
        });
    })).GeneratePdf();
}

/// <summary>A water interruption notice to post and hand out.</summary>
public static class InterruptionPdf
{
    static InterruptionPdf() => QuestPDF.Settings.License = LicenseType.Community;

    public static byte[] Render(InterruptionDto i, DateOnly today, BillDocumentOptions options) => Document.Create(document => document.Page(page =>
    {
        page.Size(PageSizes.A4);
        page.Margin(48);
        page.DefaultTextStyle(x => x.FontSize(13));
        page.Header().Column(c =>
        {
            c.Item().AlignCenter().Text(options.LocationName).FontSize(16).Bold();
            if (!string.IsNullOrWhiteSpace(options.Header)) c.Item().AlignCenter().Text(options.Header).FontSize(10);
        });
        page.Content().PaddingTop(26).Column(c =>
        {
            c.Spacing(13);
            c.Item().AlignCenter().Text(i.Status == InterruptionStatus.Cancelled ? "WATER INTERRUPTION CANCELLED" : i.Kind == InterruptionKind.Emergency ? "EMERGENCY WATER INTERRUPTION" : "WATER INTERRUPTION NOTICE").FontSize(20).Bold();
            void Row(string label, string value) => c.Item().Row(row => { row.ConstantItem(130).Text(label).Bold(); row.RelativeItem().Text(value); });
            Row("From", MaintenancePaper.When(i.StartsAt));
            Row(i.RestoredAt is null ? "Expected back" : "Water back", MaintenancePaper.When(i.RestoredAt ?? i.ExpectedEndAt));
            Row("Zones", string.Join(", ", i.Zones.Select(z => $"{z.Name} ({z.Barangay})")));
            if (i.Areas is not null) Row("Areas", i.Areas);
            Row("Reason", i.Reason);
            c.Item().PaddingTop(8).Text(i.Advice ?? "Please store enough water before the interruption. Let the tap run for a while when the water is back, until it is clear.");
            c.Item().Text("We are sorry for the inconvenience. Thank you for your patience.");
            c.Item().PaddingTop(30).Text("Authorized by: ______________________________");
        });
        page.Footer().Row(row => { row.RelativeItem().Text(i.InterruptionNumber).FontSize(9); row.RelativeItem().AlignRight().Text($"Printed {MaintenancePaper.Day(today)}").FontSize(9); });
    })).GeneratePdf();
}
