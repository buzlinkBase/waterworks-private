using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Core.Documents;
using WaterWorks.Core.Exports;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Reports;

public sealed record ReportQuery(Guid? PeriodId = null, DateOnly? From = null, DateOnly? To = null, Guid? ConsumerId = null);

/// <summary>A report as a plain table, so one screen and one Excel export serve every report.</summary>
public sealed record ReportResult(string Key, string Title, string Subtitle, IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<object?>> Rows, IReadOnlyList<object?>? Totals);

public sealed record ReportInfo(string Key, string Title, string Description, bool NeedsPeriod, bool NeedsDates, bool NeedsConsumer = false);

public interface IReportService
{
    IReadOnlyList<ReportInfo> Catalog { get; }
    Task<ReportResult> RunAsync(string key, ReportQuery query, CancellationToken token);
    Task<ExportFile> ExportAsync(string key, ReportQuery query, CancellationToken token);
}

/// <summary>The day-to-day operational reports. Each answers one question a manager asks during the month.</summary>
public sealed class ReportService(IUnitOfWorkService uow, TimeProvider clock) : IReportService
{
    private readonly WaterWorksContext db = uow.Context;

    public IReadOnlyList<ReportInfo> Catalog { get; } =
    [
        new("reading-progress", "Reading progress", "How far each zone is in reading its meters this month.", true, false),
        new("unread-meters", "Unread meters", "Meters with no approved reading this month, and why.", true, false),
        new("bill-summary", "Bill summary", "Bills, consumption and amounts by zone for a month.", true, false),
        new("collections", "Collections", "Payments received by day and channel.", false, true),
        new("adjustments", "Credit and debit memos", "Memos requested in the dates, by type and status.", false, true),
        new("early-payments", "Early payment incentives", "What was taken off posted bills for earlier bills paid early, by bill date.", false, true),
        new("disconnected", "Disconnected consumers", "Who is cut off now, since when, and what they owe.", false, false),
        new("consumer-ledger", "Consumer ledger", "One consumer's bills month by month, with what was paid on each and what is left.", false, true, true),
        new("ledger", "Ledger", "Every line in one consumer's ledger (bills, payments, penalties, memos, reversals) with the running balance.", false, true, true),
        new("payments", "Payment register", "Every payment received in the dates, with receipt number, consumer, channel and status.", false, true),
        new("revenue-by-class", "Revenue by classification", "Bills, water used and each kind of charge by consumer classification for a month.", true, false),
        new("top-consumption", "Highest water use", "The 50 consumers who used the most water in a month.", true, false),
        new("zero-consumption", "Zero consumption", "Bills for a month where no water was recorded: a stopped meter, an empty house or a wrong reading.", true, false),
    ];

    public async Task<ReportResult> RunAsync(string key, ReportQuery q, CancellationToken token) => key switch
    {
        "reading-progress" => await ReadingProgressAsync(q, token),
        "unread-meters" => await UnreadMetersAsync(q, token),
        "bill-summary" => await BillSummaryAsync(q, token),
        "collections" => await CollectionsAsync(q, token),
        "adjustments" => await AdjustmentsAsync(q, token),
        "early-payments" => await EarlyPaymentsAsync(q, token),
        "disconnected" => await DisconnectedAsync(token),
        "consumer-ledger" => await ConsumerLedgerAsync(q, token),
        "ledger" => await LedgerAsync(q, token),
        "payments" => await PaymentRegisterAsync(q, token),
        "revenue-by-class" => await RevenueByClassAsync(q, token),
        "top-consumption" => await TopConsumptionAsync(q, token),
        "zero-consumption" => await ZeroConsumptionAsync(q, token),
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
                g.Sum(b => b.Consumption), g.Sum(b => b.CurrentCharges), g.Sum(b => BillTotal.ToPay(b.TotalDue)), g.Sum(b => BillTotal.AdvanceLeft(b.TotalDue))]).ToList();
        IReadOnlyList<object?> totals = ["", "Total", Sum(rows, 2), Sum(rows, 3), Sum(rows, 4), Sum(rows, 5), Sum(rows, 6), Sum(rows, 7), Sum(rows, 8)];
        return new ReportResult("bill-summary", "Bill summary", period.Name,
            ["Barangay", "Zone", "Bills", "Drafts", "Posted", "Consumption (m³)", "Charges", "Total due", "Advance left"], rows, totals);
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

    // ── Consumer ledger ────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// The billing sheet of one consumer: a row for each posted bill with what it charged, what was paid on it (date, amount, receipt
    /// numbers) and what is left of it. What is left is read with the same oldest-first rule as the cashier, so it agrees with the counter.
    /// </summary>
    private async Task<ReportResult> ConsumerLedgerAsync(ReportQuery q, CancellationToken token)
    {
        var id = q.ConsumerId ?? throw new RuleException("Choose the consumer.");
        var consumer = await db.Consumers.AsNoTracking().Where(c => c.Id == id).Select(c => new { c.AccountNo, c.Name }).FirstOrDefaultAsync(token) ?? throw new NotFoundException("The consumer");
        var today = LocalClock.Today(clock);
        var to = q.To ?? today;
        var from = q.From ?? new DateOnly(to.Year, to.Month, 1).AddMonths(-11);
        if (to < from) throw new RuleException("The end date can't be before the start date.");
        if (to.DayNumber - from.DayNumber > 1100) throw new RuleException("Choose at most three years.");

        var bills = await db.Bills.AsNoTracking().Include(b => b.Lines).Include(b => b.BillingPeriod)
            .Where(b => b.ConsumerId == id && b.BillState != BillStatus.Draft && b.BillDate >= from && b.BillDate <= to).OrderBy(b => b.BillDate).ToListAsync(token);
        var ledger = await db.LedgerEntries.AsNoTracking().Where(l => l.ConsumerId == id)
            .Select(l => new LedgerRow(l.Id, l.EntryDate, l.CreatedAt, l.Kind, l.Description, l.Reference, l.Debit, l.Credit, l.ReversesEntryId)).ToListAsync(token);
        var due = Receivables.Compute(id, ledger);
        var open = due.OpenItems.ToDictionary(i => i.LedgerEntryId, i => i.Open);

        var numbers = bills.Select(b => b.BillNumber).Where(n => n != null).ToHashSet();
        var entriesOf = ledger.Where(l => l.Reference != null && numbers.Contains(l.Reference) && l.Kind is LedgerEntryKind.Bill or LedgerEntryKind.Penalty)
            .GroupBy(l => l.Reference!).ToDictionary(g => g.Key, g => g.Select(l => l.Id).ToList());
        var entryIds = entriesOf.Values.SelectMany(v => v).ToList();
        var paid = (await db.PaymentAllocations.AsNoTracking().Where(a => entryIds.Contains(a.LedgerEntryId) && a.Payment.PaymentState == PaymentStatus.Posted)
            .Select(a => new { a.LedgerEntryId, a.Amount, a.Payment.TransactionDate, a.Payment.ReceiptNumber }).ToListAsync(token));

        var rows = bills.Select(b =>
        {
            var ids = b.BillNumber is { } n && entriesOf.TryGetValue(n, out var list) ? list : [];
            var payments = paid.Where(p => ids.Contains(p.LedgerEntryId)).ToList();
            decimal Of(BillLineKind kind) => b.Lines.Where(l => l.Kind == kind).Sum(l => l.Amount);
            return (IReadOnlyList<object?>)[b.BillingPeriod.Name, b.BillNumber ?? "", b.MeterNo ?? "", b.CurrentReading, b.Consumption, Of(BillLineKind.Water), Of(BillLineKind.Surcharge),
                -Of(BillLineKind.Discount) - Of(BillLineKind.EarlyPayment), Of(BillLineKind.Penalty), b.CurrentCharges, b.PreviousBalance, BillTotal.ToPay(b.TotalDue), BillTotal.AdvanceLeft(b.TotalDue), b.DueDate,
                payments.Count == 0 ? null : payments.Max(p => p.TransactionDate), payments.Sum(p => p.Amount),
                string.Join(", ", payments.Select(p => p.ReceiptNumber).Distinct()), ids.Sum(x => open.GetValueOrDefault(x))];
        }).ToList();
        IReadOnlyList<object?> totals = ["Total", "", "", null, Sum(rows, 4), Sum(rows, 5), Sum(rows, 6), Sum(rows, 7), Sum(rows, 8), Sum(rows, 9), null, null, null, null, null, Sum(rows, 15), "", Sum(rows, 17)];
        return new ReportResult("consumer-ledger", "Consumer ledger", $"{consumer.AccountNo} · {consumer.Name} · {from:yyyy-MM-dd} to {to:yyyy-MM-dd} · owes {due.Balance:N2} in all",
            ["Period", "Bill no.", "Meter no.", "Present reading", "Consumption (m³)", "Water charge", "Surcharges", "Discounts and incentives", "Penalty", "Current charges", "Previous balance", "Total due", "Advance left", "Due date", "Date paid", "Amount paid", "OR no.", "Balance left"],
            rows, totals);
    }

    // ── Ledger ─────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// The raw ledger of one consumer, line by line, with the balance after each line. What came before the first date shows as one
    /// "Balance brought forward" line, so the running balance always ends at what the consumer owes on the last date.
    /// </summary>
    private async Task<ReportResult> LedgerAsync(ReportQuery q, CancellationToken token)
    {
        var id = q.ConsumerId ?? throw new RuleException("Choose the consumer.");
        var consumer = await db.Consumers.AsNoTracking().Where(c => c.Id == id).Select(c => new { c.AccountNo, c.Name }).FirstOrDefaultAsync(token) ?? throw new NotFoundException("The consumer");
        var to = q.To ?? LocalClock.Today(clock);
        var from = q.From ?? new DateOnly(to.Year, to.Month, 1).AddMonths(-11);
        if (to < from) throw new RuleException("The end date can't be before the start date.");
        if (to.DayNumber - from.DayNumber > 1100) throw new RuleException("Choose at most three years.");

        var entries = await db.LedgerEntries.AsNoTracking().Where(l => l.ConsumerId == id && l.EntryDate <= to)
            .OrderBy(l => l.EntryDate).ThenBy(l => l.CreatedAt)
            .Select(l => new { l.EntryDate, l.Kind, l.Description, l.Reference, l.Debit, l.Credit }).ToListAsync(token);

        var rows = new List<IReadOnlyList<object?>>();
        var before = entries.Where(e => e.EntryDate < from).ToList();
        var balance = before.Sum(e => e.Debit) - before.Sum(e => e.Credit);
        if (before.Count > 0) rows.Add([from, "", "Balance brought forward", "", null, null, balance]);
        foreach (var e in entries.Where(e => e.EntryDate >= from))
        {
            balance += e.Debit - e.Credit;
            rows.Add([e.EntryDate, e.Kind.ToString(), e.Description, e.Reference ?? "", e.Debit, e.Credit, balance]);
        }
        var shown = entries.Where(e => e.EntryDate >= from).ToList();
        IReadOnlyList<object?> totals = ["Total", "", "", "", shown.Sum(e => e.Debit), shown.Sum(e => e.Credit), balance];
        return new ReportResult("ledger", "Ledger", $"{consumer.AccountNo} · {consumer.Name} · {from:yyyy-MM-dd} to {to:yyyy-MM-dd} · owes {balance:N2}",
            ["Date", "Type", "Description", "Reference", "Debit", "Credit", "Balance"], rows, totals);
    }

    // ── Payment register ───────────────────────────────────────────────────────────────────────────

    private async Task<ReportResult> PaymentRegisterAsync(ReportQuery q, CancellationToken token)
    {
        var (from, to) = Dates(q);
        var payments = await db.Payments.AsNoTracking().Where(p => p.TransactionDate >= from && p.TransactionDate <= to)
            .OrderBy(p => p.TransactionDate).ThenBy(p => p.CreatedAt)
            .Select(p => new { p.TransactionDate, p.ReceiptNumber, p.Consumer.AccountNo, Consumer = p.Consumer.Name, Channel = p.Channel.Name, p.Reference, p.Amount, p.AdvanceAmount, p.PaymentState })
            .ToListAsync(token);
        var rows = payments.Select(p => (IReadOnlyList<object?>)[p.TransactionDate, p.ReceiptNumber, p.AccountNo, p.Consumer, p.Channel, p.Reference ?? "", p.Amount, p.AdvanceAmount, p.PaymentState.ToString()]).ToList();
        var posted = payments.Where(p => p.PaymentState == PaymentStatus.Posted).ToList();
        IReadOnlyList<object?> totals = ["Posted total", "", "", "", "", "", posted.Sum(p => p.Amount), posted.Sum(p => p.AdvanceAmount), ""];
        return new ReportResult("payments", "Payment register", $"{from:yyyy-MM-dd} to {to:yyyy-MM-dd} · {rows.Count} payment{(rows.Count == 1 ? "" : "s")}",
            ["Date", "Receipt no.", "Account no.", "Consumer", "Channel", "Reference", "Amount", "Advance", "Status"], rows, totals);
    }

    // ── Early payment incentives ───────────────────────────────────────────────────────────────────

    private async Task<ReportResult> EarlyPaymentsAsync(ReportQuery q, CancellationToken token)
    {
        var (from, to) = Dates(q);
        var lines = await db.BillLines.AsNoTracking()
            .Where(l => l.Kind == BillLineKind.EarlyPayment && l.Bill.BillState != BillStatus.Draft && l.Bill.BillDate >= from && l.Bill.BillDate <= to)
            .OrderBy(l => l.Bill.BillDate).ThenBy(l => l.Bill.BillNumber).ThenBy(l => l.SortOrder)
            .Select(l => new { l.Bill.BillDate, l.Bill.BillNumber, l.Bill.AccountNo, l.Bill.ConsumerName, l.Bill.Classification, l.Description, l.Amount }).ToListAsync(token);
        var rows = lines.Select(l => (IReadOnlyList<object?>)[l.BillDate, l.BillNumber ?? "", l.AccountNo, l.ConsumerName, l.Classification, l.Description, -l.Amount]).ToList();
        return new ReportResult("early-payments", "Early payment incentives", $"{from:yyyy-MM-dd} to {to:yyyy-MM-dd} · posted and released bills",
            ["Bill date", "Taken off bill", "Account no.", "Consumer", "Classification", "Incentive", "Amount"], rows, ["Total", "", "", "", "", "", -lines.Sum(l => l.Amount)]);
    }

    // ── Revenue by classification ──────────────────────────────────────────────────────────────────

    private async Task<ReportResult> RevenueByClassAsync(ReportQuery q, CancellationToken token)
    {
        var period = await PeriodAsync(q, token);
        var bills = await db.Bills.AsNoTracking().Where(b => b.BillingPeriodId == period.Id && b.BillState != BillStatus.Draft)
            .Select(b => new { b.Classification, b.Consumption, b.CurrentCharges, b.TotalDue, Lines = b.Lines.Select(l => new { l.Kind, l.Amount }).ToList() }).ToListAsync(token);
        var rows = bills.GroupBy(b => b.Classification).OrderBy(g => g.Key).Select(g =>
        {
            decimal Of(BillLineKind k) => g.Sum(b => b.Lines.Where(l => l.Kind == k).Sum(l => l.Amount));
            return (IReadOnlyList<object?>)[g.Key, g.Count(), g.Sum(b => b.Consumption), Of(BillLineKind.Water), Of(BillLineKind.Surcharge), -Of(BillLineKind.Discount) - Of(BillLineKind.EarlyPayment), Of(BillLineKind.Penalty),
                g.Sum(b => b.CurrentCharges), g.Sum(b => BillTotal.ToPay(b.TotalDue)), g.Sum(b => BillTotal.AdvanceLeft(b.TotalDue))];
        }).ToList();
        IReadOnlyList<object?> totals = ["Total", Sum(rows, 1), Sum(rows, 2), Sum(rows, 3), Sum(rows, 4), Sum(rows, 5), Sum(rows, 6), Sum(rows, 7), Sum(rows, 8), Sum(rows, 9)];
        return new ReportResult("revenue-by-class", "Revenue by classification", $"{period.Name} · posted and released bills",
            ["Classification", "Bills", "Consumption (m³)", "Water charge", "Surcharges", "Discounts and incentives", "Penalty", "Current charges", "Total due", "Advance left"], rows, totals);
    }

    // ── Highest water use / zero consumption ───────────────────────────────────────────────────────

    private async Task<ReportResult> TopConsumptionAsync(ReportQuery q, CancellationToken token)
    {
        var period = await PeriodAsync(q, token);
        var rows = (await db.Bills.AsNoTracking().Where(b => b.BillingPeriodId == period.Id && b.BillState != BillStatus.Draft)
            .OrderByDescending(b => b.Consumption).Take(50)
            .Select(b => new { b.AccountNo, b.ConsumerName, b.Classification, b.ZoneName, b.MeterNo, b.Consumption, b.CurrentCharges }).ToListAsync(token))
            .Select((b, i) => (IReadOnlyList<object?>)[i + 1, b.AccountNo, b.ConsumerName, b.Classification, b.ZoneName, b.MeterNo ?? "", b.Consumption, b.CurrentCharges]).ToList();
        return new ReportResult("top-consumption", "Highest water use", $"{period.Name} · top {rows.Count}",
            ["Rank", "Account no.", "Consumer", "Classification", "Zone", "Meter no.", "Consumption (m³)", "Current charges"], rows, null);
    }

    private async Task<ReportResult> ZeroConsumptionAsync(ReportQuery q, CancellationToken token)
    {
        var period = await PeriodAsync(q, token);
        var rows = (await db.Bills.AsNoTracking().Where(b => b.BillingPeriodId == period.Id && b.BillState != BillStatus.Draft && b.Consumption == 0 && b.MeterNo != null)
            .OrderBy(b => b.ZoneName).ThenBy(b => b.RouteName).ThenBy(b => b.AccountNo)
            .Select(b => new { b.AccountNo, b.ConsumerName, b.ZoneName, b.RouteName, b.MeterNo, b.PreviousReading, b.CurrentReading, b.CurrentCharges }).ToListAsync(token))
            .Select(b => (IReadOnlyList<object?>)[b.AccountNo, b.ConsumerName, b.ZoneName, b.RouteName, b.MeterNo, b.PreviousReading, b.CurrentReading, b.CurrentCharges]).ToList();
        return new ReportResult("zero-consumption", "Zero consumption", $"{period.Name} · {rows.Count} bill{(rows.Count == 1 ? "" : "s")}",
            ["Account no.", "Consumer", "Zone", "Route", "Meter no.", "Previous reading", "Present reading", "Current charges"], rows, null);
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
