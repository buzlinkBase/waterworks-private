using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Documents;
using WaterWorks.Core.Exports;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Reports;

public sealed record ReportQuery(Guid? PeriodId = null, DateOnly? From = null, DateOnly? To = null);

/// <summary>A report as a plain table, so one screen and one Excel export serve every report.</summary>
public sealed record ReportResult(string Key, string Title, string Subtitle, IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<object?>> Rows, IReadOnlyList<object?>? Totals);

public sealed record ReportInfo(string Key, string Title, string Description, bool NeedsPeriod, bool NeedsDates);

public interface IReportService
{
    IReadOnlyList<ReportInfo> Catalog { get; }
    Task<ReportResult> RunAsync(string key, ReportQuery query, CancellationToken token);
    Task<ExportFile> ExportAsync(string key, ReportQuery query, CancellationToken token);
}

/// <summary>The day-to-day operational reports. Each answers one question a manager asks during the month.</summary>
public sealed class ReportService(WaterWorksContext db, TimeProvider clock) : IReportService
{
    public IReadOnlyList<ReportInfo> Catalog { get; } =
    [
        new("reading-progress", "Reading progress", "How far each zone is in reading its meters this month.", true, false),
        new("unread-meters", "Unread meters", "Meters with no approved reading this month, and why.", true, false),
        new("bill-summary", "Bill summary", "Bills, consumption and amounts by zone for a month.", true, false),
        new("collections", "Collections", "Payments received by day and channel.", false, true),
        new("adjustments", "Credit and debit memos", "Memos requested in the dates, by type and status.", false, true),
        new("disconnected", "Disconnected consumers", "Who is cut off now, since when, and what they owe.", false, false),
    ];

    public async Task<ReportResult> RunAsync(string key, ReportQuery q, CancellationToken token) => key switch
    {
        "reading-progress" => await ReadingProgressAsync(q, token),
        "unread-meters" => await UnreadMetersAsync(q, token),
        "bill-summary" => await BillSummaryAsync(q, token),
        "collections" => await CollectionsAsync(q, token),
        "adjustments" => await AdjustmentsAsync(q, token),
        "disconnected" => await DisconnectedAsync(token),
        _ => throw new NotFoundException("The report"),
    };

    public async Task<ExportFile> ExportAsync(string key, ReportQuery q, CancellationToken token)
    {
        var r = await RunAsync(key, q, token);
        var rows = r.Totals is null ? r.Rows : [.. r.Rows, r.Totals];
        return new ExportFile($"{key}-{LocalClock.Today(clock):yyyyMMdd}.xlsx", ListWorkbook.Create(r.Title, $"{r.Title} · {r.Subtitle}", r.Columns, rows));
    }

    private async Task<BillingPeriod> PeriodAsync(ReportQuery q, CancellationToken token)
    {
        var id = q.PeriodId ?? throw new RuleException("Choose the billing period.");
        return await db.BillingPeriods.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, token) ?? throw new NotFoundException("The billing period");
    }

    private (DateOnly From, DateOnly To) Dates(ReportQuery q)
    {
        var today = LocalClock.Today(clock);
        var from = q.From ?? new DateOnly(today.Year, today.Month, 1);
        var to = q.To ?? today;
        if (to < from) throw new RuleException("The end date can't be before the start date.");
        if (to.DayNumber - from.DayNumber > 366) throw new RuleException("Choose at most one year.");
        return (from, to);
    }

    // ── Reading progress ───────────────────────────────────────────────────────────────────────────

    private async Task<ReportResult> ReadingProgressAsync(ReportQuery q, CancellationToken token)
    {
        var period = await PeriodAsync(q, token);
        var consumers = await db.Consumers.AsNoTracking().Where(c => c.ConsumerState == ConsumerStatus.Active && c.FlatRateAmount == null
            && db.MeterAssignments.Any(a => a.ConsumerId == c.Id && a.ToDate == null))
            .Select(c => new { c.Id, Zone = c.Route.Zone.Name, Barangay = c.Route.Zone.Barangay.Name }).ToListAsync(token);
        var readings = await db.Readings.AsNoTracking().Where(r => r.BillingPeriodId == period.Id).Select(r => new { r.ConsumerId, r.ReadingState }).ToListAsync(token);
        var state = readings.ToDictionary(r => r.ConsumerId, r => r.ReadingState);

        var rows = consumers.GroupBy(c => (c.Barangay, c.Zone)).OrderBy(g => g.Key.Barangay).ThenBy(g => g.Key.Zone).Select(g =>
        {
            int Count(Func<ReadingStatus?, bool> f) => g.Count(c => f(state.TryGetValue(c.Id, out var s) ? s : null));
            var total = g.Count();
            var notRead = Count(s => s is null);
            var done = total - notRead;
            return (IReadOnlyList<object?>)[g.Key.Barangay, g.Key.Zone, total, Count(s => s == ReadingStatus.Entered), Count(s => s == ReadingStatus.Approved), Count(s => s == ReadingStatus.Rejected),
                Count(s => s == ReadingStatus.Unread), notRead, total == 0 ? 0m : Math.Round(100m * done / total, 1)];
        }).ToList();
        IReadOnlyList<object?> totals = ["", "Total", Sum(rows, 2), Sum(rows, 3), Sum(rows, 4), Sum(rows, 5), Sum(rows, 6), Sum(rows, 7), null];
        return new ReportResult("reading-progress", "Reading progress", period.Name,
            ["Barangay", "Zone", "Metered consumers", "Entered", "Approved", "Rejected", "Could not read", "Not read yet", "% done"], rows, totals);
    }

    // ── Unread meters ──────────────────────────────────────────────────────────────────────────────

    private async Task<ReportResult> UnreadMetersAsync(ReportQuery q, CancellationToken token)
    {
        var period = await PeriodAsync(q, token);
        var rows = await db.Consumers.AsNoTracking().Where(c => c.ConsumerState == ConsumerStatus.Active && c.FlatRateAmount == null
                && db.MeterAssignments.Any(a => a.ConsumerId == c.Id && a.ToDate == null)
                && !db.Readings.Any(r => r.ConsumerId == c.Id && r.BillingPeriodId == period.Id && r.ReadingState == ReadingStatus.Approved))
            .OrderBy(c => c.Route.Zone.Barangay.Name).ThenBy(c => c.Route.Zone.Name).ThenBy(c => c.Route.Name).ThenBy(c => c.Sequence)
            .Select(c => new
            {
                c.AccountNo, c.Name, Zone = c.Route.Zone.Name, Route = c.Route.Name,
                MeterNo = db.MeterAssignments.Where(a => a.ConsumerId == c.Id && a.ToDate == null).Select(a => a.Meter.MeterNo).FirstOrDefault(),
                Reading = db.Readings.Where(r => r.ConsumerId == c.Id && r.BillingPeriodId == period.Id).Select(r => new { r.ReadingState, r.UnreadReason, r.RejectionReason }).FirstOrDefault(),
            }).ToListAsync(token);
        var table = rows.Select(r => (IReadOnlyList<object?>)[r.AccountNo, r.Name, r.Zone, r.Route, r.MeterNo,
            r.Reading is null ? "Not read yet" : r.Reading.ReadingState switch
            {
                ReadingStatus.Entered => "Entered, waiting for review",
                ReadingStatus.Rejected => $"Rejected{(r.Reading.RejectionReason is { } why ? $": {why}" : "")}",
                ReadingStatus.Unread => $"Could not read{(r.Reading.UnreadReason is { } u ? $": {u}" : "")}",
                _ => "",
            }]).ToList();
        return new ReportResult("unread-meters", "Unread meters", $"{period.Name} · {table.Count} meter{(table.Count == 1 ? "" : "s")}",
            ["Account no.", "Consumer", "Zone", "Route", "Meter no.", "Status"], table, null);
    }

    // ── Bill summary ───────────────────────────────────────────────────────────────────────────────

    private async Task<ReportResult> BillSummaryAsync(ReportQuery q, CancellationToken token)
    {
        var period = await PeriodAsync(q, token);
        var bills = await db.Bills.AsNoTracking().Where(b => b.BillingPeriodId == period.Id)
            .Select(b => new { b.BarangayName, b.ZoneName, b.BillState, b.Consumption, b.CurrentCharges, b.TotalDue }).ToListAsync(token);
        var rows = bills.GroupBy(b => (b.BarangayName, b.ZoneName)).OrderBy(g => g.Key.BarangayName).ThenBy(g => g.Key.ZoneName).Select(g =>
            (IReadOnlyList<object?>)[g.Key.BarangayName, g.Key.ZoneName, g.Count(), g.Count(b => b.BillState == BillStatus.Draft), g.Count(b => b.BillState != BillStatus.Draft),
                g.Sum(b => b.Consumption), g.Sum(b => b.CurrentCharges), g.Sum(b => b.TotalDue)]).ToList();
        IReadOnlyList<object?> totals = ["", "Total", Sum(rows, 2), Sum(rows, 3), Sum(rows, 4), Sum(rows, 5), Sum(rows, 6), Sum(rows, 7)];
        return new ReportResult("bill-summary", "Bill summary", period.Name,
            ["Barangay", "Zone", "Bills", "Drafts", "Posted", "Consumption (m³)", "Charges", "Total due"], rows, totals);
    }

    // ── Collections ────────────────────────────────────────────────────────────────────────────────

    private async Task<ReportResult> CollectionsAsync(ReportQuery q, CancellationToken token)
    {
        var (from, to) = Dates(q);
        var payments = await db.Payments.AsNoTracking().Where(p => p.TransactionDate >= from && p.TransactionDate <= to)
            .Select(p => new { p.TransactionDate, Channel = p.Channel.Name, p.Amount, p.PaymentState }).ToListAsync(token);
        var rows = payments.GroupBy(p => (p.TransactionDate, p.Channel)).OrderBy(g => g.Key.TransactionDate).ThenBy(g => g.Key.Channel).Select(g =>
            (IReadOnlyList<object?>)[g.Key.TransactionDate, g.Key.Channel, g.Count(p => p.PaymentState == PaymentStatus.Posted), g.Where(p => p.PaymentState == PaymentStatus.Posted).Sum(p => p.Amount),
                g.Count(p => p.PaymentState == PaymentStatus.Reversed), g.Where(p => p.PaymentState == PaymentStatus.Reversed).Sum(p => p.Amount)]).ToList();
        IReadOnlyList<object?> totals = ["", "Total", Sum(rows, 2), Sum(rows, 3), Sum(rows, 4), Sum(rows, 5)];
        return new ReportResult("collections", "Collections", $"{from:yyyy-MM-dd} to {to:yyyy-MM-dd}",
            ["Date", "Channel", "Payments", "Collected", "Reversed", "Reversed amount"], rows, totals);
    }

    // ── Adjustments ────────────────────────────────────────────────────────────────────────────────

    private async Task<ReportResult> AdjustmentsAsync(ReportQuery q, CancellationToken token)
    {
        var (from, to) = Dates(q);
        var start = from.ToDateTime(TimeOnly.MinValue); var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var memos = await db.Adjustments.AsNoTracking().Where(a => a.CreatedAt >= start && a.CreatedAt < end)
            .Select(a => new { a.Kind, a.AdjustmentState, a.Amount }).ToListAsync(token);
        var rows = memos.GroupBy(a => (a.Kind, a.AdjustmentState)).OrderBy(g => g.Key.Kind).ThenBy(g => g.Key.AdjustmentState)
            .Select(g => (IReadOnlyList<object?>)[g.Key.Kind.ToString(), g.Key.AdjustmentState.ToString(), g.Count(), g.Sum(a => a.Amount)]).ToList();
        IReadOnlyList<object?> totals = ["", "Total", Sum(rows, 2), Sum(rows, 3)];
        return new ReportResult("adjustments", "Credit and debit memos", $"{from:yyyy-MM-dd} to {to:yyyy-MM-dd}", ["Type", "Status", "Memos", "Amount"], rows, totals);
    }

    // ── Disconnected ───────────────────────────────────────────────────────────────────────────────

    private async Task<ReportResult> DisconnectedAsync(CancellationToken token)
    {
        var today = LocalClock.Today(clock);
        var people = await db.Consumers.AsNoTracking().Where(c => c.ConsumerState == ConsumerStatus.Disconnected)
            .OrderBy(c => c.Route.Zone.Name).ThenBy(c => c.AccountNo)
            .Select(c => new { c.Id, c.AccountNo, c.Name, c.Address, Zone = c.Route.Zone.Name, Route = c.Route.Name }).ToListAsync(token);
        var ids = people.Select(p => p.Id).ToList();
        var orders = (await db.DisconnectionOrders.AsNoTracking().Where(o => ids.Contains(o.ConsumerId) && o.DisconnectedOn != null)
            .Select(o => new { o.ConsumerId, o.OrderNumber, o.DisconnectedOn, o.OrderState, o.CreatedAt }).ToListAsync(token))
            .GroupBy(o => o.ConsumerId).ToDictionary(g => g.Key, g => g.OrderByDescending(o => o.CreatedAt).First());
        var balances = await db.LedgerEntries.AsNoTracking().Where(l => ids.Contains(l.ConsumerId)).GroupBy(l => l.ConsumerId)
            .Select(g => new { g.Key, B = g.Sum(l => l.Debit) - g.Sum(l => l.Credit) }).ToDictionaryAsync(x => x.Key, x => x.B, token);
        var rows = people.Select(p =>
        {
            orders.TryGetValue(p.Id, out var o);
            return (IReadOnlyList<object?>)[p.AccountNo, p.Name, p.Address, p.Zone, p.Route, o?.OrderNumber, o?.DisconnectedOn, o?.DisconnectedOn is { } d ? today.DayNumber - d.DayNumber : null,
                o?.OrderState == DisconnectionStatus.Reconnecting ? "Asked to reconnect" : "Disconnected", balances.GetValueOrDefault(p.Id)];
        }).ToList();
        return new ReportResult("disconnected", "Disconnected consumers", $"As of {today:yyyy-MM-dd} · {rows.Count}",
            ["Account no.", "Consumer", "Address", "Zone", "Route", "Order", "Disconnected on", "Days off", "Status", "Balance"], rows, null);
    }

    /// <summary>Adds a numeric column; ints stay ints so the sheet shows counts without decimals.</summary>
    private static object Sum(IReadOnlyList<IReadOnlyList<object?>> rows, int column)
    {
        if (rows.Count > 0 && rows[0][column] is int) return rows.Sum(r => (int)r[column]!);
        return rows.Sum(r => r[column] is decimal d ? d : 0m);
    }
}
