using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Core.Documents;
using WaterWorks.Core.Exports;
using WaterWorks.Domain.Entities;
using WaterWorks.Domain.Setup;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Reports;

/// <summary>
/// What a report is about. The rest narrows a detailed report to what one figure of a summary counts: names and words as that summary
/// shows them. A report that can't be narrowed by one leaves it out.
/// </summary>
public sealed record ReportQuery(Guid? PeriodId = null, DateOnly? From = null, DateOnly? To = null, Guid? ConsumerId = null,
    string? Barangay = null, string? Zone = null, string? Classification = null, string? Channel = null, string? Cashier = null, Guid? SessionId = null,
    string? Type = null, string? Status = null, string? Charge = null,
    string? ProblemType = null, string? Priority = null, string? Crew = null, string? Technician = null, string? Asset = null, string? Cause = null, string? Material = null, string? Timing = null, string? Age = null,
    Guid? ZoneId = null, Guid? RouteId = null);

/// <summary>A report as a plain table, so one screen and one Excel export serve every report.</summary>
public sealed record ReportResult(string Key, string Title, string Subtitle, IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<object?>> Rows, IReadOnlyList<object?>? Totals)
{
    /// <summary>For each row, what its cells open, by the position of the column. Null: nothing in the report opens anything.</summary>
    public IReadOnlyList<IReadOnlyDictionary<int, ReportLink>>? Links { get; init; }
}

/// <param name="Group">The heading the report is listed under.</param>
/// <param name="HasPlaces">It can be narrowed to a zone or a route.</param>
public sealed record ReportInfo(string Key, string Group, string Title, string Description, bool NeedsPeriod, bool NeedsDates, bool NeedsConsumer = false, bool HasPlaces = false);

public interface IReportService
{
    IReadOnlyList<ReportInfo> Catalog { get; }
    Task<ReportResult> RunAsync(string key, ReportQuery query, CancellationToken token);
    Task<ExportFile> ExportAsync(string key, ReportQuery query, CancellationToken token);
}

/// <summary>The day-to-day operational reports. Each answers one question a manager asks during the month.</summary>
public sealed partial class ReportService(IUnitOfWorkService uow, TimeProvider clock) : IReportService
{
    private readonly WaterWorksContext db = uow.Context;

    public IReadOnlyList<ReportInfo> Catalog { get; } =
    [
        new("reading-progress", "Readings", "Reading progress", "How far each zone is in reading its meters this month.", true, false),
        new("unread-meters", "Readings", "Unread meters", "Meters with no approved reading this month, and why.", true, false),
        new("top-consumption", "Readings", "Highest water use", "The 50 consumers who used the most water in a month.", true, false),
        new("high-use", "Readings", "High use and possible leaks", "Consumers whose reading this month is far above their usual use, before or after it is billed. Two or more high readings in a row are marked as a possible leak. Usual use is the average of the last three readings that were not high.", true, false, HasPlaces: true),
        new("zero-consumption", "Readings", "Zero consumption", "Bills for a month where no water was recorded: a stopped meter, an empty house or a wrong reading.", true, false),
        new("water-balance", "Water", "Water balance", "Water produced against water billed, by zone: the non-revenue water. It needs the month's water produced, recorded under Readings, and counts the water on bills only. What crews estimate was lost in the leaks they repaired that month is shown as part of the loss, and the rest as not explained.", true, false),
        new("regulator-figures", "Water", "Figures for regulators", "Connections, water, billing, collections and receivables for a month and the year so far, to copy into the regulator's own form. It is not an official form.", true, false),
        new("proof-list", "Billing", "Proof list", "Every bill of a month on one line, drafts too, to check the bills before they are posted.", true, false),
        new("bill-summary", "Billing", "Bill summary", "Bills, consumption and amounts by zone for a month.", true, false),
        new("revenue-by-class", "Billing", "Revenue by classification", "Bills, water used and each kind of charge by consumer classification for a month.", true, false),
        new("surcharges", "Billing", "Surcharges and add-ons", "How much each surcharge and each add-on charge came to on posted bills, and how many bills were exempt, by bill date.", false, true),
        new("discounts", "Billing", "Discounts granted", "Every discount taken off a posted bill, such as senior citizen, by bill date. Early payment incentives have their own report.", false, true),
        new("early-payments", "Billing", "Early payment incentives", "What was taken off posted bills for earlier bills paid early, by bill date.", false, true),
        new("adjustments", "Billing", "Credit and debit memos", "Memos requested in the dates, by type and status.", false, true),
        new("collections", "Collections", "Collections", "Payments received by day and channel.", false, true),
        new("collections-by-cashier", "Collections", "Collections by cashier", "Payments received by each cashier, by channel.", false, true),
        new("daily-cash", "Collections", "Daily cash", "Each cashier session: the cash it should hold, what was counted, and how much it was over or short.", false, true),
        new("payments", "Collections", "Payment register", "Every payment received in the dates, with receipt number, consumer, channel and status.", false, true),
        new("advance-payments", "Collections", "Advance payments", "Payments that were more than what was owed then, and how much was kept in advance.", false, true),
        new("receivable-summary", "Receivables", "Receivable summary", "What was owed at the start, what was added and paid, and what was owed at the end, by zone.", false, true),
        new("ending-balances", "Receivables", "Ending balances", "The same as the receivable summary, with one line for each consumer.", false, true),
        new("delinquent", "Receivables", "Delinquent consumers", "Who owes something past its due date today, for how long and how much. A charge with no due date, such as an opening balance, is late from the day after it was entered.", false, false, HasPlaces: true),
        new("consumer-list", "Consumers", "Consumer list", "Every consumer with address, contact number, email, classification, route, meter, status and what they owe today, in walking order.", false, false),
        new("consumer-ledger", "Consumers", "Consumer ledger", "One consumer's bills month by month, with what was paid on each and what is left.", false, true, true),
        new("ledger", "Consumers", "Ledger", "Every line in one consumer's ledger (bills, payments, penalties, memos, reversals) with the running balance.", false, true, true),
        new("disconnected", "Consumers", "Disconnected consumers", "Who is cut off now, since when, and what they owe.", false, false),
        .. MaintenanceReports,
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
        "high-use" => await HighUseAsync(q, token),
        "zero-consumption" => await ZeroConsumptionAsync(q, token),
        "proof-list" => await ProofListAsync(q, token),
        "surcharges" => await SurchargesAsync(q, token),
        "discounts" => await DiscountsGrantedAsync(q, token),
        "collections-by-cashier" => await CollectionsByCashierAsync(q, token),
        "daily-cash" => await DailyCashAsync(q, token),
        "advance-payments" => await AdvancePaymentsAsync(q, token),
        "receivable-summary" => await ReceivableSummaryAsync(q, token),
        "ending-balances" => await EndingBalancesAsync(q, token),
        "delinquent" => await DelinquentAsync(q, token),
        "consumer-list" => await ConsumerListAsync(q, token),
        "water-balance" => await WaterBalanceAsync(q, token),
        "regulator-figures" => await RegulatorFiguresAsync(q, token),
        _ => await MaintenanceAsync(key, q, token) ?? throw new NotFoundException("The report"),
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
            ["Barangay", "Zone", "Metered consumers", "Entered", "Approved", "Rejected", "Could not read", "Not read yet", "% done"], rows, totals)
        {
            Links = rows.Select(r =>
            {
                ReportLink Unread(string status) => ToReport("unread-meters", new ReportQuery(period.Id, Barangay: (string)r[0]!, Zone: (string)r[1]!, Status: status));
                return Opens((3, Unread(ReadingWord(ReadingStatus.Entered))), (5, Unread(ReadingWord(ReadingStatus.Rejected))), (6, Unread(ReadingWord(ReadingStatus.Unread))), (7, Unread(ReadingWord(null))));
            }).ToList(),
        };
    }

    // ── Unread meters ──────────────────────────────────────────────────────────────────────────────

    private async Task<ReportResult> UnreadMetersAsync(ReportQuery q, CancellationToken token)
    {
        var period = await PeriodAsync(q, token);
        var rows = await db.Consumers.AsNoTracking().Where(c => c.ConsumerState == ConsumerStatus.Active && c.FlatRateAmount == null
                && db.MeterAssignments.Any(a => a.ConsumerId == c.Id && a.ToDate == null)
                && !db.Readings.Any(r => r.ConsumerId == c.Id && r.BillingPeriodId == period.Id && r.ReadingState == ReadingStatus.Approved)
                && (q.Barangay == null || c.Route.Zone.Barangay.Name == q.Barangay) && (q.Zone == null || c.Route.Zone.Name == q.Zone))
            .OrderBy(c => c.Route.Zone.Barangay.Name).ThenBy(c => c.Route.Zone.SortOrder).ThenBy(c => c.Route.Zone.Name).ThenBy(c => c.Route.SortOrder).ThenBy(c => c.Route.Name).ThenBy(c => c.Sequence)
            .Select(c => new
            {
                c.Id, c.AccountNo, c.Name, Zone = c.Route.Zone.Name, Route = c.Route.Name,
                MeterNo = db.MeterAssignments.Where(a => a.ConsumerId == c.Id && a.ToDate == null).Select(a => a.Meter.MeterNo).FirstOrDefault(),
                Reading = db.Readings.Where(r => r.ConsumerId == c.Id && r.BillingPeriodId == period.Id).Select(r => new { r.ReadingState, r.UnreadReason, r.RejectionReason }).FirstOrDefault(),
            }).ToListAsync(token);
        if (q.Status is not null) rows = rows.Where(r => ReadingWord(r.Reading?.ReadingState) == q.Status).ToList();
        var table = rows.Select(r => (IReadOnlyList<object?>)[r.AccountNo, r.Name, r.Zone, r.Route, r.MeterNo,
            r.Reading is null ? "Not read yet" : r.Reading.ReadingState switch
            {
                ReadingStatus.Entered => "Entered, waiting for review",
                ReadingStatus.Rejected => $"Rejected{(r.Reading.RejectionReason is { } why ? $": {why}" : "")}",
                ReadingStatus.Unread => $"Could not read{(r.Reading.UnreadReason is { } u ? $": {u}" : "")}",
                _ => "",
            }]).ToList();
        return new ReportResult("unread-meters", "Unread meters", $"{period.Name} · {table.Count} meter{(table.Count == 1 ? "" : "s")}{Only(q.Barangay, q.Zone, q.Status)}",
            ["Account no.", "Consumer", "Zone", "Route", "Meter no.", "Status"], table, null)
        { Links = rows.Select(r => Opens((0, ToConsumer(r.Id)), (1, ToConsumer(r.Id)))).ToList() };
    }

    // ── Bill summary ───────────────────────────────────────────────────────────────────────────────

    private async Task<ReportResult> BillSummaryAsync(ReportQuery q, CancellationToken token)
    {
        var period = await PeriodAsync(q, token);
        var bills = await db.Bills.AsNoTracking().Where(b => b.BillingPeriodId == period.Id)
            .Select(b => new { b.BarangayName, b.ZoneName, b.BillState, b.Consumption, b.CurrentCharges, b.TotalDue }).ToListAsync(token);
        var order = (await db.Zones.AsNoTracking().Select(z => new { Barangay = z.Barangay.Name, z.Name, z.SortOrder }).ToListAsync(token))
            .GroupBy(z => (z.Barangay, z.Name)).ToDictionary(g => g.Key, g => g.Min(z => z.SortOrder));
        // A bill keeps the names it was made with: a zone renamed since has no number here, and goes last.
        var rows = bills.GroupBy(b => (b.BarangayName, b.ZoneName)).OrderBy(g => g.Key.BarangayName).ThenBy(g => order.GetValueOrDefault(g.Key, int.MaxValue)).ThenBy(g => g.Key.ZoneName).Select(g =>
            (IReadOnlyList<object?>)[g.Key.BarangayName, g.Key.ZoneName, g.Count(), g.Count(b => b.BillState == BillStatus.Draft), g.Count(b => b.BillState != BillStatus.Draft),
                g.Sum(b => b.Consumption), g.Sum(b => b.CurrentCharges), g.Sum(b => BillTotal.ToPay(b.TotalDue)), g.Sum(b => BillTotal.AdvanceLeft(b.TotalDue))]).ToList();
        IReadOnlyList<object?> totals = ["", "Total", Sum(rows, 2), Sum(rows, 3), Sum(rows, 4), Sum(rows, 5), Sum(rows, 6), Sum(rows, 7), Sum(rows, 8)];
        return new ReportResult("bill-summary", "Bill summary", period.Name,
            ["Barangay", "Zone", "Bills", "Drafts", "Posted", "Consumption (m³)", "Charges", "Total due", "Advance left"], rows, totals)
        {
            Links = rows.Select(r =>
            {
                ReportLink Bills(string? status) => ToReport("proof-list", new ReportQuery(period.Id, Barangay: (string)r[0]!, Zone: (string)r[1]!, Status: status));
                return Opens((1, Bills(null)), (2, Bills(null)), (3, Bills(DraftBills)), (4, Bills(PostedBills)), (5, Bills(null)), (6, Bills(null)), (7, Bills(null)), (8, Bills(null)));
            }).ToList(),
        };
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
            ["Date", "Channel", "Payments", "Collected", "Reversed", "Reversed amount"], rows, totals)
        {
            Links = rows.Select(r =>
            {
                ReportLink Payments(PaymentStatus s) => ToReport("payments", new ReportQuery(From: (DateOnly)r[0]!, To: (DateOnly)r[0]!, Channel: (string)r[1]!, Status: s.ToString()));
                return Opens((2, Payments(PaymentStatus.Posted)), (3, Payments(PaymentStatus.Posted)), (4, Payments(PaymentStatus.Reversed)), (5, Payments(PaymentStatus.Reversed)));
            }).ToList(),
        };
    }

    // ── Adjustments ────────────────────────────────────────────────────────────────────────────────

    /// <summary>Memos added up by type and status. Narrowed to a type or a status, it lists the memos themselves.</summary>
    private async Task<ReportResult> AdjustmentsAsync(ReportQuery q, CancellationToken token)
    {
        var (from, to) = Dates(q);
        var start = from.ToDateTime(TimeOnly.MinValue); var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var memos = await db.Adjustments.AsNoTracking().Where(a => a.CreatedAt >= start && a.CreatedAt < end).OrderBy(a => a.CreatedAt)
            .Select(a => new { a.Kind, a.AdjustmentState, a.Amount, a.CreatedAt, a.MemoNumber, a.ConsumerId, a.Consumer.AccountNo, a.Consumer.Name, a.BillId, BillNumber = a.Bill == null ? null : a.Bill.BillNumber, a.Reason }).ToListAsync(token);
        if (q.Type is not null || q.Status is not null)
        {
            var listed = memos.Where(a => (q.Type is null || a.Kind.ToString() == q.Type) && (q.Status is null || a.AdjustmentState.ToString() == q.Status)).ToList();
            return new ReportResult("adjustments", "Credit and debit memos", $"{from:yyyy-MM-dd} to {to:yyyy-MM-dd}{Only(q.Type, q.Status)}",
                ["Date", "Memo no.", "Type", "Status", "Account no.", "Consumer", "Bill no.", "Reason", "Amount"],
                listed.Select(a => (IReadOnlyList<object?>)[DateOnly.FromDateTime(a.CreatedAt), a.MemoNumber ?? "", a.Kind.ToString(), a.AdjustmentState.ToString(), a.AccountNo, a.Name, a.BillNumber ?? "", a.Reason, a.Amount]).ToList(),
                ["Total", "", "", "", "", "", "", "", listed.Sum(a => a.Amount)])
            { Links = listed.Select(a => Opens((4, ToConsumer(a.ConsumerId)), (5, ToConsumer(a.ConsumerId)), (6, a.BillId is { } bill ? ToBill(bill) : null))).ToList() };
        }
        var rows = memos.GroupBy(a => (a.Kind, a.AdjustmentState)).OrderBy(g => g.Key.Kind).ThenBy(g => g.Key.AdjustmentState)
            .Select(g => (IReadOnlyList<object?>)[g.Key.Kind.ToString(), g.Key.AdjustmentState.ToString(), g.Count(), g.Sum(a => a.Amount)]).ToList();
        IReadOnlyList<object?> totals = ["", "Total", Sum(rows, 2), Sum(rows, 3)];
        return new ReportResult("adjustments", "Credit and debit memos", $"{from:yyyy-MM-dd} to {to:yyyy-MM-dd}", ["Type", "Status", "Memos", "Amount"], rows, totals)
        {
            Links = rows.Select(r =>
            {
                var memosOf = ToReport("adjustments", new ReportQuery(From: from, To: to, Type: (string)r[0]!, Status: (string)r[1]!));
                return Opens((2, memosOf), (3, memosOf));
            }).ToList(),
        };
    }

    // ── Consumer ledger ────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// The billing sheet of one consumer: a row for each posted bill with what it charged, what was paid on it (date, amount, receipt
    /// numbers) and what is left of it. What is left is read with the same oldest-first rule as the cashier, so it agrees with the counter.
    /// The early payment discount is what was taken off this bill, plus what was credited when this bill was paid early; that credit came
    /// after the bill, so it is not part of its current charges. A bill line keeps only the name of its surcharge, so the E-VAT is found by
    /// the name of the location's VAT and the maintenance fee by the word "maintenance".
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
            .Select(a => new { a.LedgerEntryId, a.Amount, a.Payment.TransactionDate, a.Payment.ReceiptNumber, a.PaymentId }).ToListAsync(token));

        var vatNames = await db.Surcharges.AsNoTracking().Where(s => s.IsVat).Select(s => s.Name).ToListAsync(token);
        vatNames.Add(SeedDefaults.VatName);
        bool IsVat(BillLine l) => vatNames.Any(n => l.Description.Equals(n, StringComparison.OrdinalIgnoreCase) || l.Description.StartsWith($"{n} (", StringComparison.OrdinalIgnoreCase));
        var credited = EarlyPaymentCredits.Given(ledger).Where(l => l.Reference != null).ToLookup(l => l.Reference!, l => l.Credit);

        var rows = bills.Select(b =>
        {
            var ids = b.BillNumber is { } n && entriesOf.TryGetValue(n, out var list) ? list : [];
            var payments = paid.Where(p => ids.Contains(p.LedgerEntryId)).ToList();
            decimal Of(BillLineKind kind) => b.Lines.Where(l => l.Kind == kind).Sum(l => l.Amount);
            var surcharges = b.Lines.Where(l => l.Kind == BillLineKind.Surcharge).ToList();
            var vat = surcharges.Where(IsVat).Sum(l => l.Amount);
            var maintenance = surcharges.Where(l => !IsVat(l) && l.Description.Contains("maintenance", StringComparison.OrdinalIgnoreCase)).Sum(l => l.Amount);
            var early = -Of(BillLineKind.EarlyPayment) + (b.BillNumber is { } no ? credited[no].Sum() : 0m);
            return (IReadOnlyList<object?>)[b.BillingPeriod.Name, b.BillNumber ?? "", b.MeterNo ?? "", b.CurrentReading, b.Consumption, Of(BillLineKind.Water), maintenance, vat, Of(BillLineKind.Surcharge) - maintenance - vat,
                early, -Of(BillLineKind.Discount), Of(BillLineKind.Penalty), b.CurrentCharges, b.PreviousBalance, BillTotal.ToPay(b.TotalDue), BillTotal.AdvanceLeft(b.TotalDue), b.DueDate,
                payments.Count == 0 ? null : payments.Max(p => p.TransactionDate), payments.Sum(p => p.Amount),
                string.Join(", ", payments.Select(p => p.ReceiptNumber).Distinct()), ids.Sum(x => open.GetValueOrDefault(x))];
        }).ToList();
        IReadOnlyList<object?> totals = ["Total", "", "", null, Sum(rows, 4), Sum(rows, 5), Sum(rows, 6), Sum(rows, 7), Sum(rows, 8), Sum(rows, 9), Sum(rows, 10), Sum(rows, 11), Sum(rows, 12), null, null, null, null, null, Sum(rows, 18), "", Sum(rows, 20)];
        return new ReportResult("consumer-ledger", "Consumer ledger", $"{consumer.AccountNo} · {consumer.Name} · {from:yyyy-MM-dd} to {to:yyyy-MM-dd} · owes {due.Balance:N2} in all",
            ["Period", "Bill no.", "Meter no.", "Present reading", "Consumption (m³)", "Water charge", "Maintenance fee", "E-VAT", "Other surcharges", "Early payment discount", "Other discounts", "Penalty", "Current charges", "Previous balance", "Total due", "Advance left", "Due date", "Date paid", "Amount paid", "OR no.", "Balance left"],
            rows, totals)
        {
            Links = bills.Select(b =>
            {
                var ids = b.BillNumber is { } n && entriesOf.TryGetValue(n, out var list) ? list : [];
                // A bill paid in parts names several receipts in one cell, which can't open them all.
                var receipts = paid.Where(p => ids.Contains(p.LedgerEntryId)).Select(p => p.PaymentId).Distinct().ToList();
                return Opens((1, ToBill(b.Id)), (14, ToBill(b.Id)), (19, receipts.Count == 1 ? ToReceipt(receipts[0]) : null));
            }).ToList(),
        };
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
            .Select(l => new { l.Id, l.ReversesEntryId, l.EntryDate, l.Kind, l.Description, l.Reference, l.Debit, l.Credit }).ToListAsync(token);
        var billIds = (await db.Bills.AsNoTracking().Where(b => b.ConsumerId == id && b.BillNumber != null).Select(b => new { b.Id, Number = b.BillNumber! }).ToListAsync(token)).ToLookup(b => b.Number, b => b.Id);
        var paymentIds = (await db.Payments.AsNoTracking().Where(p => p.ConsumerId == id).Select(p => new { p.Id, p.LedgerEntryId }).ToListAsync(token)).ToLookup(p => p.LedgerEntryId, p => p.Id);

        var reverses = entries.ToDictionary(e => e.Id, e => e.ReversesEntryId);

        var rows = new List<IReadOnlyList<object?>>();
        var links = new List<IReadOnlyDictionary<int, ReportLink>>();
        var before = entries.Where(e => e.EntryDate < from).ToList();
        var balance = before.Sum(e => e.Debit) - before.Sum(e => e.Credit);
        if (before.Count > 0)
        {
            rows.Add([from, "", "Balance brought forward", "", null, null, balance]);
            links.Add(Opens());
        }
        foreach (var e in entries.Where(e => e.EntryDate >= from))
        {
            balance += e.Debit - e.Credit;
            rows.Add([e.EntryDate, e.Kind.ToString(), e.Description, e.Reference ?? "", e.Debit, e.Credit, balance]);
            // A payment, its reversal and the undoing of that open the receipt; a bill, and the penalty or incentive on it, open the bill.
            var payment = paymentIds[e.Id].ToList();
            for (var undone = e.ReversesEntryId; payment.Count == 0 && undone is { } target; undone = reverses.GetValueOrDefault(target)) payment = paymentIds[target].ToList();
            var bill = e.Reference is { } number ? billIds[number].ToList() : [];
            links.Add(Opens((3, payment.Count > 0 ? ToReceipt(payment[0]) : bill.Count > 0 ? ToBill(bill[0]) : null)));
        }
        var shown = entries.Where(e => e.EntryDate >= from).ToList();
        IReadOnlyList<object?> totals = ["Total", "", "", "", shown.Sum(e => e.Debit), shown.Sum(e => e.Credit), balance];
        return new ReportResult("ledger", "Ledger", $"{consumer.AccountNo} · {consumer.Name} · {from:yyyy-MM-dd} to {to:yyyy-MM-dd} · owes {balance:N2}",
            ["Date", "Type", "Description", "Reference", "Debit", "Credit", "Balance"], rows, totals) { Links = links };
    }

    // ── Payment register ───────────────────────────────────────────────────────────────────────────

    private async Task<ReportResult> PaymentRegisterAsync(ReportQuery q, CancellationToken token)
    {
        var (from, to) = Dates(q);
        var found = db.Payments.AsNoTracking();
        string span;
        if (q.SessionId is { } sessionId)
        {
            // All of the session, whatever the dates: a payment can carry an earlier date than the session it was received in.
            var session = await db.CashSessions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sessionId, token) ?? throw new NotFoundException("The cash session");
            found = found.Where(p => p.CashSessionId == sessionId);
            span = $"Session of {session.CashierName}, {session.BusinessDate:yyyy-MM-dd}";
        }
        else
        {
            found = found.Where(p => p.TransactionDate >= from && p.TransactionDate <= to);
            span = $"{from:yyyy-MM-dd} to {to:yyyy-MM-dd}";
        }
        if (q.Channel is { } channel) found = found.Where(p => p.Channel.Name == channel);
        if (q.Cashier is { } cashier) { var name = cashier == NoCashier ? "" : cashier; found = found.Where(p => p.ReceivedBy == name); }
        if (q.Status is not null)
        {
            if (!Enum.TryParse<PaymentStatus>(q.Status, out var state)) throw new RuleException("Payments are either Posted or Reversed.");
            found = found.Where(p => p.PaymentState == state);
        }
        var payments = await found.OrderBy(p => p.TransactionDate).ThenBy(p => p.CreatedAt)
            .Select(p => new { p.Id, p.ConsumerId, p.TransactionDate, p.ReceiptNumber, p.Consumer.AccountNo, Consumer = p.Consumer.Name, Channel = p.Channel.Name, p.Reference, p.Amount, p.AdvanceAmount, p.PaymentState })
            .ToListAsync(token);
        var rows = payments.Select(p => (IReadOnlyList<object?>)[p.TransactionDate, p.ReceiptNumber, p.AccountNo, p.Consumer, p.Channel, p.Reference ?? "", p.Amount, p.AdvanceAmount, p.PaymentState.ToString()]).ToList();
        var counted = q.Status == nameof(PaymentStatus.Reversed) ? PaymentStatus.Reversed : PaymentStatus.Posted;
        var posted = payments.Where(p => p.PaymentState == counted).ToList();
        IReadOnlyList<object?> totals = [$"{counted} total", "", "", "", "", "", posted.Sum(p => p.Amount), posted.Sum(p => p.AdvanceAmount), ""];
        return new ReportResult("payments", "Payment register", $"{span} · {rows.Count} payment{(rows.Count == 1 ? "" : "s")}{Only(q.Channel, q.Cashier, q.Status)}",
            ["Date", "Receipt no.", "Account no.", "Consumer", "Channel", "Reference", "Amount", "Advance", "Status"], rows, totals)
        { Links = payments.Select(p => Opens((1, ToReceipt(p.Id)), (2, ToConsumer(p.ConsumerId)), (3, ToConsumer(p.ConsumerId)))).ToList() };
    }

    // ── Early payment incentives ───────────────────────────────────────────────────────────────────

    private async Task<ReportResult> EarlyPaymentsAsync(ReportQuery q, CancellationToken token)
    {
        var (from, to) = Dates(q);
        var lines = await db.BillLines.AsNoTracking()
            .Where(l => l.Kind == BillLineKind.EarlyPayment && l.Bill.BillState != BillStatus.Draft && l.Bill.BillDate >= from && l.Bill.BillDate <= to)
            .OrderBy(l => l.Bill.BillDate).ThenBy(l => l.Bill.BillNumber).ThenBy(l => l.SortOrder)
            .Select(l => new { l.BillId, l.Bill.ConsumerId, l.Bill.BillDate, l.Bill.BillNumber, l.Bill.AccountNo, l.Bill.ConsumerName, l.Bill.Classification, l.Description, l.Amount }).ToListAsync(token);
        var credits = await db.LedgerEntries.AsNoTracking()
            .Where(l => l.Kind == LedgerEntryKind.EarlyPayment && l.EntryDate >= from && l.EntryDate <= to).NotReversed(db)
            .Select(l => new { l.ConsumerId, l.EntryDate, l.Consumer.AccountNo, l.Consumer.Name, Classification = l.Consumer.Classification.Name, l.Description, l.Credit }).ToListAsync(token);
        var given = credits.Select(c => (On: c.EntryDate, Links: Opens((2, ToConsumer(c.ConsumerId)), (3, ToConsumer(c.ConsumerId))), Row: (IReadOnlyList<object?>)[c.EntryDate, "Credited when paid", c.AccountNo, c.Name, c.Classification, c.Description, c.Credit]))
            .Concat(lines.Select(l => (On: l.BillDate, Links: Opens((1, ToBill(l.BillId)), (2, ToConsumer(l.ConsumerId)), (3, ToConsumer(l.ConsumerId))), Row: (IReadOnlyList<object?>)[l.BillDate, $"Taken off bill {l.BillNumber}", l.AccountNo, l.ConsumerName, l.Classification, l.Description, -l.Amount])))
            .OrderBy(r => r.On).ToList();
        return new ReportResult("early-payments", "Early payment incentives", $"{from:yyyy-MM-dd} to {to:yyyy-MM-dd} · credits still standing, and posted and released bills",
            ["Date", "Given", "Account no.", "Consumer", "Classification", "Incentive", "Amount"], given.Select(r => r.Row).ToList(), ["Total", "", "", "", "", "", credits.Sum(c => c.Credit) - lines.Sum(l => l.Amount)])
        { Links = given.Select(r => r.Links).ToList() };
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
            ["Classification", "Bills", "Consumption (m³)", "Water charge", "Surcharges", "Discounts and incentives", "Penalty", "Current charges", "Total due", "Advance left"], rows, totals)
        {
            Links = rows.Select(r =>
            {
                var billsOf = ToReport("proof-list", new ReportQuery(period.Id, Classification: (string)r[0]!, Status: PostedBills));
                return Opens([.. Enumerable.Range(0, 10).Select(i => (i, (ReportLink?)billsOf))]);
            }).ToList(),
        };
    }

    // ── Highest water use / zero consumption ───────────────────────────────────────────────────────

    private async Task<ReportResult> TopConsumptionAsync(ReportQuery q, CancellationToken token)
    {
        var period = await PeriodAsync(q, token);
        var bills = await db.Bills.AsNoTracking().Where(b => b.BillingPeriodId == period.Id && b.BillState != BillStatus.Draft)
            .OrderByDescending(b => b.Consumption).Take(50)
            .Select(b => new { b.Id, b.ConsumerId, b.AccountNo, b.ConsumerName, b.Classification, b.ZoneName, b.MeterNo, b.Consumption, b.CurrentCharges }).ToListAsync(token);
        var rows = bills.Select((b, i) => (IReadOnlyList<object?>)[i + 1, b.AccountNo, b.ConsumerName, b.Classification, b.ZoneName, b.MeterNo ?? "", b.Consumption, b.CurrentCharges]).ToList();
        return new ReportResult("top-consumption", "Highest water use", $"{period.Name} · top {rows.Count}",
            ["Rank", "Account no.", "Consumer", "Classification", "Zone", "Meter no.", "Consumption (m³)", "Current charges"], rows, null)
        { Links = bills.Select(b => Opens((1, ToConsumer(b.ConsumerId)), (2, ToConsumer(b.ConsumerId)), (6, ToBill(b.Id)), (7, ToBill(b.Id)))).ToList() };
    }

    private async Task<ReportResult> ZeroConsumptionAsync(ReportQuery q, CancellationToken token)
    {
        var period = await PeriodAsync(q, token);
        var bills = await db.Bills.AsNoTracking().Where(b => b.BillingPeriodId == period.Id && b.BillState != BillStatus.Draft && b.Consumption == 0 && b.MeterNo != null)
            .OrderBy(b => b.Consumer.Route.Zone.SortOrder).ThenBy(b => b.ZoneName).ThenBy(b => b.Consumer.Route.SortOrder).ThenBy(b => b.RouteName).ThenBy(b => b.AccountNo)
            .Select(b => new { b.Id, b.ConsumerId, b.AccountNo, b.ConsumerName, b.ZoneName, b.RouteName, b.MeterNo, b.PreviousReading, b.CurrentReading, b.CurrentCharges }).ToListAsync(token);
        var rows = bills.Select(b => (IReadOnlyList<object?>)[b.AccountNo, b.ConsumerName, b.ZoneName, b.RouteName, b.MeterNo, b.PreviousReading, b.CurrentReading, b.CurrentCharges]).ToList();
        return new ReportResult("zero-consumption", "Zero consumption", $"{period.Name} · {rows.Count} bill{(rows.Count == 1 ? "" : "s")}",
            ["Account no.", "Consumer", "Zone", "Route", "Meter no.", "Previous reading", "Present reading", "Current charges"], rows, null)
        { Links = bills.Select(b => Opens((0, ToConsumer(b.ConsumerId)), (1, ToConsumer(b.ConsumerId)), (6, ToBill(b.Id)), (7, ToBill(b.Id)))).ToList() };
    }

    // ── Disconnected ───────────────────────────────────────────────────────────────────────────────

    private async Task<ReportResult> DisconnectedAsync(CancellationToken token)
    {
        var today = LocalClock.Today(clock);
        var people = await db.Consumers.AsNoTracking().Where(c => c.ConsumerState == ConsumerStatus.Disconnected)
            .OrderBy(c => c.Route.Zone.SortOrder).ThenBy(c => c.Route.Zone.Name).ThenBy(c => c.AccountNo)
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
            ["Account no.", "Consumer", "Address", "Zone", "Route", "Order", "Disconnected on", "Days off", "Status", "Balance"], rows, null)
        { Links = people.Select(p => Opens((0, ToConsumer(p.Id)), (1, ToConsumer(p.Id)), (9, ToReport("ledger", new ReportQuery(ConsumerId: p.Id))))).ToList() };
    }

    /// <summary>Adds a numeric column; ints stay ints so the sheet shows counts without decimals.</summary>
    private static object Sum(IReadOnlyList<IReadOnlyList<object?>> rows, int column)
    {
        if (rows.Count > 0 && rows[0][column] is int) return rows.Sum(r => (int)r[column]!);
        return rows.Sum(r => r[column] is decimal d ? d : 0m);
    }
}
