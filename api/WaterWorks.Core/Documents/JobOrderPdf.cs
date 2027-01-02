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

            if (!done) Blank(column, d);
            else
            {
                column.Item().Column(c =>
                {
                    c.Spacing(3);
                    c.Item().Text("What was found and done").FontSize(10.5f).Bold();
                    if (d.Cause is not null) c.Item().Text(t => { t.Span("Cause: ").Bold(); t.Span(d.Cause); });
                    c.Item().Text(t => { t.Span("Done: ").Bold(); t.Span(d.ActionTaken ?? ""); });
                    if (d.NewMeterNo is not null) c.Item().Text(t => { t.Span("Meter: ").Bold(); t.Span($"{d.OldMeterNo ?? "none"}{(d.OldMeterReading is { } r ? $" at {MaintenancePaper.Number(r)}" : "")} replaced by {d.NewMeterNo}"); });
                    if (d.WaterLost is { } lost) c.Item().Text(t => { t.Span("Water lost, estimated: ").Bold(); t.Span($"{MaintenancePaper.Number(lost)} m³"); });
                    if (d.DoneBy is not null) c.Item().Text(t => { t.Span("Recorded by: ").Bold(); t.Span(d.DoneBy); });
                    c.Item().Text(t => { t.Span("Hours of work: ").Bold(); t.Span($"{MaintenancePaper.Number(d.WorkHours ?? 0m)}{(j.HoldHours > 0 ? $", and {MaintenancePaper.Number(j.HoldHours)} on hold" : "")}"); });
                });
                Took(column, d, options);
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
                // Whoever led the work signs for it. The office may only have typed it in.
                Sign(!done ? "" : j.TechnicianName ?? d.People.FirstOrDefault(p => p.Role == "Crew leader")?.Name ?? d.DoneBy ?? "", "Work done by");
                Sign(d.VerifiedBy ?? "", "Checked by");
                Sign("", "Consumer or representative");
            });
        });
    }

    /// <summary>Who worked, what was used and what it all cost, with the water that was lost. A part with nothing recorded says so.</summary>
    private static void Took(ColumnDescriptor column, JobOrderDetail d, BillDocumentOptions options)
    {
        string Each(string what) => $"{what} ({options.Currency})";
        static string Or(decimal? value, Func<decimal, string> text) => value is { } v ? text(v) : "—";
        void Part(string title, string none, IReadOnlyList<(string Head, float Width)> columns, int words, IReadOnlyList<string[]> rows) => column.Item().Column(part =>
        {
            part.Item().EnsureSpace(50).PaddingBottom(3).Text(title).FontSize(10.5f).Bold();
            if (rows.Count == 0) { part.Item().Text(none).Italic(); return; }
            part.Item().Table(table =>
            {
                table.ColumnsDefinition(c => { foreach (var (_, width) in columns) { if (width == 0) c.RelativeColumn(); else c.ConstantColumn(width); } });
                table.Header(h => { foreach (var (head, _) in columns) h.Cell().Element(MaintenancePaper.Head).Text(head).Bold().FontSize(8); });
                foreach (var row in rows)
                    for (var i = 0; i < row.Length; i++)
                    {
                        var cell = table.Cell().Element(MaintenancePaper.Cell);
                        (i < words ? cell : cell.AlignRight()).Text(row[i]);
                    }
            });
        });
        IReadOnlyList<string[]> Items(JobLineKind kind) => d.Lines.Where(l => l.Kind == kind).Select(l => new[]
        {
            l.Description, l.Planned > 0 ? $"{MaintenancePaper.Number(l.Planned)} {l.Unit}" : "—", $"{MaintenancePaper.Number(l.Used)} {l.Unit}", MaintenancePaper.Money(l.UnitCost), MaintenancePaper.Money(l.UsedCost),
        }).ToList();
        (string, float)[] goods = [("Item", 0), ("Planned", 70), ("Used", 70), (Each("Each"), 75), (Each("Cost"), 80)];

        Part("Personnel and labor", "Nobody is recorded.", [("Name", 0), ("Role", 90), ("Hours", 60), (Each("Rate"), 75), (Each("Cost"), 80)], 2,
            d.People.Select(p => new[] { p.Name, p.Role, Or(p.Hours, MaintenancePaper.Number), Or(p.Rate, MaintenancePaper.Money), Or(p.Cost, MaintenancePaper.Money) }).ToList());
        if (d.People.Count > 0 && d.People.All(p => p.Hours is null)) column.Item().Text("No hours are recorded.").Italic();
        Part("Materials", "No materials are recorded.", goods, 1, Items(JobLineKind.Material));
        if (d.Lines.Any(l => l.Kind == JobLineKind.Other)) Part("Other costs", "", goods, 1, Items(JobLineKind.Other));

        column.Item().ShowEntire().Column(part =>
        {
            part.Item().PaddingBottom(3).Text("Cost summary").FontSize(10.5f).Bold();
            part.Item().Table(table =>
            {
                table.ColumnsDefinition(c => { c.RelativeColumn(); c.ConstantColumn(110); });
                void Line(string what, string amount, bool total = false)
                {
                    var (left, right) = (table.Cell().Element(total ? MaintenancePaper.Head : MaintenancePaper.Cell).Text(what), table.Cell().Element(total ? MaintenancePaper.Head : MaintenancePaper.Cell).AlignRight().Text(amount));
                    if (total) { left.Bold(); right.Bold(); }
                }
                decimal Of(JobLineKind kind) => d.Lines.Where(l => l.Kind == kind).Sum(l => l.UsedCost);
                var (estimate, actual) = (d.Job.EstimatedCost, d.Job.ActualCost);
                Line("Labor", MaintenancePaper.Money(Of(JobLineKind.Labor)));
                Line("Materials", MaintenancePaper.Money(Of(JobLineKind.Material)));
                Line("Other costs", MaintenancePaper.Money(Of(JobLineKind.Other)));
                Line($"Cost of the work{(estimate == 0 ? "" : actual == estimate ? ", as estimated" : $", {MaintenancePaper.Money(Math.Abs(actual - estimate))} {(actual > estimate ? "over" : "under")} the estimate of {MaintenancePaper.Money(estimate)}")}", $"{options.Currency} {MaintenancePaper.Money(actual)}", true);
                if (d.WaterLost is { } lost)
                {
                    Line(d.WaterUnitCost is { } each ? $"Water lost: {MaintenancePaper.Number(lost)} m³ at {MaintenancePaper.Money(each)} to produce" : $"Water lost: {MaintenancePaper.Number(lost)} m³ (no cost per m³ is set)", Or(d.WaterCost, MaintenancePaper.Money));
                    if (d.WaterCost is { } water) Line("Total loss, work and water", $"{options.Currency} {MaintenancePaper.Money(actual + water)}", true);
                }
                else if (d.Job.IsLeak) Line("Water lost: no estimate was given", "—");
                if (d.Charges.Where(c => c.CancelledAt is null).Sum(c => c.Amount) is > 0 and var charged) Line("Charged to the consumer", MaintenancePaper.Money(charged));
            });
        });
    }

    private static void Blank(ColumnDescriptor column, JobOrderDetail d)
    {
        if (d.People.Count > 0) column.Item().Text(t => { t.Span("People: ").Bold(); t.Span(string.Join(", ", d.People.Select(p => p.Role == "Crew" ? p.Name : $"{p.Name} ({p.Role.ToLowerInvariant()})"))); });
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
