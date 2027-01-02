using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Reports;

/// <summary>Reports on what consumers owe. All of them are read from the ledger, so they agree with each other and with the aging page.</summary>
public sealed partial class ReportService
{
    // ── Delinquent consumers ───────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Who owes something past its due date. What is open comes from the cashier's oldest-first rule. A charge that is not on a bill (an
    /// opening balance, a fee, a debit memo) has no due date, so it is late from the day after it was entered.
    /// </summary>
    private async Task<ReportResult> DelinquentAsync(ReportQuery q, CancellationToken token)
    {
        var today = LocalClock.Today(clock);
        var (wanted, place) = await InPlaceAsync(q, token);
        var ledger = await db.LedgerEntries.AsNoTracking().Where(l => wanted.Any(c => c.Id == l.ConsumerId))
            .Select(l => new { l.ConsumerId, Row = new LedgerRow(l.Id, l.EntryDate, l.CreatedAt, l.Kind, l.Description, l.Reference, l.Debit, l.Credit, l.ReversesEntryId) }).ToListAsync(token);
        var dueDates = await db.Bills.AsNoTracking().Where(b => b.BillState != BillStatus.Draft && b.BillNumber != null)
            .Select(b => new { Number = b.BillNumber!, b.DueDate }).ToDictionaryAsync(b => b.Number, b => b.DueDate, token);
        var people = await wanted
            .Select(c => new { c.Id, c.AccountNo, c.Name, c.Address, c.ContactNo, Zone = c.Route.Zone.Name, Route = c.Route.Name, c.ConsumerState }).ToDictionaryAsync(c => c.Id, token);

        var rows = new List<(int Days, decimal Amount, Guid Id, IReadOnlyList<object?> Row)>();
        foreach (var group in ledger.GroupBy(l => l.ConsumerId))
        {
            if (!people.TryGetValue(group.Key, out var p)) continue;
            var due = Receivables.Compute(group.Key, group.Select(l => l.Row).ToList());
            DateOnly DueOn(OpenItem i) => i.Reference is { } r && dueDates.TryGetValue(r, out var d) ? d : i.Date;
            var late = due.OpenItems.Where(i => DueOn(i) < today).ToList();
            if (late.Count == 0) continue;
            var bills = late.Where(i => i.Reference is { } r && dueDates.ContainsKey(r)).ToList();
            var oldest = late.Min(DueOn);
            var days = today.DayNumber - oldest.DayNumber;
            var amount = late.Sum(i => i.Open);
            rows.Add((days, amount, p.Id, [p.AccountNo, p.Name, p.Address ?? "", p.ContactNo ?? "", p.Zone, p.Route, p.ConsumerState.ToString(), bills.Select(i => i.Reference).Distinct().Count(), oldest, days,
                bills.Sum(i => i.Open), amount - bills.Sum(i => i.Open), amount, due.Balance]));
        }
        rows = rows.OrderByDescending(r => r.Days).ThenByDescending(r => r.Amount).ToList();
        var table = rows.Select(r => r.Row).ToList();
        return new ReportResult("delinquent", "Delinquent consumers", $"As of {today:yyyy-MM-dd} · {table.Count} consumer{(table.Count == 1 ? "" : "s")}{place}",
            ["Account no.", "Consumer", "Address", "Contact no.", "Zone", "Route", "Status", "Overdue bills", "Oldest due date", "Days late", "Overdue on bills", "Other overdue", "Total overdue", "Balance"], table,
            ["Total", "", "", "", "", "", "", Sum(table, 7), null, null, Sum(table, 10), Sum(table, 11), Sum(table, 12), Sum(table, 13)])
        { Links = rows.Select(r => Opens((0, ToConsumer(r.Id)), (1, ToConsumer(r.Id)), (13, ToReport("ledger", new ReportQuery(ConsumerId: r.Id))))).ToList() };
    }

    // ── Receivable summary / ending balances ───────────────────────────────────────────────────────

    /// <summary>How one consumer's balance moved between two dates. The parts always add up to <see cref="Ending"/>.</summary>
    private sealed record Movement(Guid Id, string AccountNo, string Name, string Classification, string Barangay, string Zone, int ZoneOrder, decimal Opening, decimal Bills, decimal Penalties, decimal Other, decimal Payments, decimal Credits, decimal Reversals)
    {
        public decimal Ending => Opening + Bills + Penalties + Other - Payments - Credits + Reversals;
    }

    private async Task<List<Movement>> MovementsAsync(DateOnly from, DateOnly to, ReportQuery q, CancellationToken token)
    {
        var opening = await db.LedgerEntries.AsNoTracking().Where(l => l.EntryDate < from).GroupBy(l => l.ConsumerId)
            .Select(g => new { g.Key, B = g.Sum(l => l.Debit) - g.Sum(l => l.Credit) }).ToDictionaryAsync(x => x.Key, x => x.B, token);
        var moves = (await db.LedgerEntries.AsNoTracking().Where(l => l.EntryDate >= from && l.EntryDate <= to).GroupBy(l => new { l.ConsumerId, l.Kind })
            .Select(g => new { g.Key.ConsumerId, g.Key.Kind, Debit = g.Sum(l => l.Debit), Credit = g.Sum(l => l.Credit) }).ToListAsync(token)).ToLookup(m => m.ConsumerId);
        var people = await db.Consumers.AsNoTracking()
            .Where(c => (q.Barangay == null || c.Route.Zone.Barangay.Name == q.Barangay) && (q.Zone == null || c.Route.Zone.Name == q.Zone)).OrderBy(c => c.AccountNo)
            .Select(c => new { c.Id, c.AccountNo, c.Name, Classification = c.Classification.Name, Barangay = c.Route.Zone.Barangay.Name, Zone = c.Route.Zone.Name, ZoneOrder = c.Route.Zone.SortOrder }).ToListAsync(token);

        return people.Where(p => opening.ContainsKey(p.Id) || moves.Contains(p.Id)).Select(p =>
        {
            decimal Net(LedgerEntryKind k) => moves[p.Id].Where(m => m.Kind == k).Sum(m => m.Debit - m.Credit);
            // Opening balances, fees, memos and incentives: what adds to the debt on one side, what takes from it on the other.
            var rest = moves[p.Id].Where(m => m.Kind is not (LedgerEntryKind.Bill or LedgerEntryKind.Penalty or LedgerEntryKind.Payment or LedgerEntryKind.Reversal)).ToList();
            return new Movement(p.Id, p.AccountNo, p.Name, p.Classification, p.Barangay, p.Zone, p.ZoneOrder, opening.GetValueOrDefault(p.Id), Net(LedgerEntryKind.Bill), Net(LedgerEntryKind.Penalty),
                rest.Sum(m => m.Debit), -Net(LedgerEntryKind.Payment), rest.Sum(m => m.Credit), Net(LedgerEntryKind.Reversal));
        }).ToList();
    }

    private static readonly string[] MovementColumns = ["Opening balance", "Bills posted", "Penalties", "Other charges", "Payments received", "Credits", "Reversals", "Ending balance"];

    private async Task<ReportResult> ReceivableSummaryAsync(ReportQuery q, CancellationToken token)
    {
        var (from, to) = Dates(q);
        var rows = (await MovementsAsync(from, to, q, token)).GroupBy(m => (m.Barangay, m.ZoneOrder, m.Zone)).OrderBy(g => g.Key.Barangay).ThenBy(g => g.Key.ZoneOrder).ThenBy(g => g.Key.Zone)
            .Select(g => (IReadOnlyList<object?>)[g.Key.Barangay, g.Key.Zone, g.Count(), g.Sum(m => m.Opening), g.Sum(m => m.Bills), g.Sum(m => m.Penalties), g.Sum(m => m.Other), g.Sum(m => m.Payments), g.Sum(m => m.Credits), g.Sum(m => m.Reversals),
                g.Sum(m => m.Ending), g.Sum(m => Math.Max(m.Ending, 0m)), g.Sum(m => Math.Max(-m.Ending, 0m))]).ToList();
        return new ReportResult("receivable-summary", "Receivable summary", $"{from:yyyy-MM-dd} to {to:yyyy-MM-dd}{Only(q.Barangay, q.Zone)}",
            ["Barangay", "Zone", "Consumers", .. MovementColumns, "Owed", "Held in advance"], rows, ["Total", "", .. Enumerable.Range(2, 11).Select(i => Sum(rows, i))])
        {
            Links = rows.Select(r =>
            {
                var consumersOf = ToReport("ending-balances", new ReportQuery(From: from, To: to, Barangay: (string)r[0]!, Zone: (string)r[1]!));
                return Opens([.. Enumerable.Range(1, 10).Select(i => (i, (ReportLink?)consumersOf))]);
            }).ToList(),
        };
    }

    private async Task<ReportResult> EndingBalancesAsync(ReportQuery q, CancellationToken token)
    {
        var (from, to) = Dates(q);
        var moved = await MovementsAsync(from, to, q, token);
        var rows = moved.Select(m => (IReadOnlyList<object?>)[m.AccountNo, m.Name, m.Classification, m.Zone, m.Opening, m.Bills, m.Penalties, m.Other, m.Payments, m.Credits, m.Reversals, m.Ending]).ToList();
        return new ReportResult("ending-balances", "Ending balances", $"{from:yyyy-MM-dd} to {to:yyyy-MM-dd} · {rows.Count} consumer{(rows.Count == 1 ? "" : "s")}{Only(q.Barangay, q.Zone)}",
            ["Account no.", "Consumer", "Classification", "Zone", .. MovementColumns], rows, ["Total", "", "", "", .. Enumerable.Range(4, 8).Select(i => Sum(rows, i))])
        { Links = moved.Select(m => Opens((0, ToConsumer(m.Id)), (1, ToConsumer(m.Id)), (11, ToReport("ledger", new ReportQuery(From: from, To: to, ConsumerId: m.Id))))).ToList() };
    }
}
