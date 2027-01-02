using Microsoft.EntityFrameworkCore;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Reports;

/// <summary>Reports on the money received: by whom, in which session, and what was paid ahead.</summary>
public sealed partial class ReportService
{
    // ── Collections by cashier ─────────────────────────────────────────────────────────────────────

    private async Task<ReportResult> CollectionsByCashierAsync(ReportQuery q, CancellationToken token)
    {
        var (from, to) = Dates(q);
        var payments = await db.Payments.AsNoTracking().Where(p => p.TransactionDate >= from && p.TransactionDate <= to)
            .Select(p => new { p.ReceivedBy, Channel = p.Channel.Name, p.Amount, p.PaymentState }).ToListAsync(token);
        var rows = payments.GroupBy(p => (Cashier: p.ReceivedBy == "" ? NoCashier : p.ReceivedBy, p.Channel)).OrderBy(g => g.Key.Cashier).ThenBy(g => g.Key.Channel).Select(g =>
        {
            var posted = g.Where(p => p.PaymentState == PaymentStatus.Posted).ToList();
            var reversed = g.Where(p => p.PaymentState == PaymentStatus.Reversed).ToList();
            return (IReadOnlyList<object?>)[g.Key.Cashier, g.Key.Channel, posted.Count, posted.Sum(p => p.Amount), reversed.Count, reversed.Sum(p => p.Amount)];
        }).ToList();
        return new ReportResult("collections-by-cashier", "Collections by cashier", $"{from:yyyy-MM-dd} to {to:yyyy-MM-dd}",
            ["Cashier", "Channel", "Payments", "Collected", "Reversed", "Reversed amount"], rows, ["Total", "", Sum(rows, 2), Sum(rows, 3), Sum(rows, 4), Sum(rows, 5)])
        {
            Links = rows.Select(r =>
            {
                ReportLink Payments(PaymentStatus s) => ToReport("payments", new ReportQuery(From: from, To: to, Cashier: (string)r[0]!, Channel: (string)r[1]!, Status: s.ToString()));
                return Opens((2, Payments(PaymentStatus.Posted)), (3, Payments(PaymentStatus.Posted)), (4, Payments(PaymentStatus.Reversed)), (5, Payments(PaymentStatus.Reversed)));
            }).ToList(),
        };
    }

    // ── Daily cash ─────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Each cashier session with the cash it should hold and what was counted. Cash is worked out as the cashier screen does: all cash that
    /// came in during the session, less what was handed back in it, also for payments another session had received.
    /// </summary>
    private async Task<ReportResult> DailyCashAsync(ReportQuery q, CancellationToken token)
    {
        var (from, to) = Dates(q);
        var inRange = db.CashSessions.AsNoTracking().Where(s => s.BusinessDate >= from && s.BusinessDate <= to);
        var sessions = await inRange.OrderBy(s => s.BusinessDate).ThenBy(s => s.OpenedAt).ToListAsync(token);
        var received = (await db.Payments.AsNoTracking().Where(p => inRange.Any(s => s.Id == p.CashSessionId))
            .Select(p => new { p.CashSessionId, p.Amount, p.PaymentState, p.Channel.IsCash }).ToListAsync(token)).ToLookup(p => p.CashSessionId);
        var refunded = (await db.Payments.AsNoTracking().Where(p => p.Channel.IsCash && inRange.Any(s => s.Id == p.ReversedInSessionId))
            .Select(p => new { p.ReversedInSessionId, p.Amount }).ToListAsync(token)).ToLookup(p => p.ReversedInSessionId, p => p.Amount);
        var rows = sessions.Select(s =>
        {
            var cash = received[s.Id].Where(p => p.IsCash).Sum(p => p.Amount);
            var other = received[s.Id].Where(p => !p.IsCash && p.PaymentState == PaymentStatus.Posted).Sum(p => p.Amount);
            var back = refunded[s.Id].Sum();
            return (IReadOnlyList<object?>)[s.BusinessDate, s.CashierName, s.SessionState.ToString(), s.OpeningFloat, cash, back, s.ExpectedCash ?? s.OpeningFloat + cash - back, s.CountedCash, s.Variance, other, s.Notes ?? ""];
        }).ToList();
        return new ReportResult("daily-cash", "Daily cash", $"{from:yyyy-MM-dd} to {to:yyyy-MM-dd} · {rows.Count} session{(rows.Count == 1 ? "" : "s")}",
            ["Date", "Cashier", "Status", "Opening float", "Cash received", "Cash handed back", "Expected cash", "Counted cash", "Over or short", "Other channels", "Note"], rows,
            ["Total", "", "", .. Enumerable.Range(3, 7).Select(i => Sum(rows, i)), ""])
        // The cashier opens every payment of the session. No single amount here adds up to that list, so none of them opens it.
        { Links = sessions.Select(s => Opens((1, ToReport("payments", new ReportQuery(SessionId: s.Id))))).ToList() };
    }

    // ── Advance payments ───────────────────────────────────────────────────────────────────────────

    private async Task<ReportResult> AdvancePaymentsAsync(ReportQuery q, CancellationToken token)
    {
        var (from, to) = Dates(q);
        var payments = await db.Payments.AsNoTracking().Where(p => p.TransactionDate >= from && p.TransactionDate <= to && p.PaymentState == PaymentStatus.Posted && p.AdvanceAmount > 0)
            .OrderBy(p => p.TransactionDate).ThenBy(p => p.CreatedAt)
            .Select(p => new { p.Id, p.ConsumerId, p.TransactionDate, p.ReceiptNumber, p.Consumer.AccountNo, p.Consumer.Name, Classification = p.Consumer.Classification.Name, Channel = p.Channel.Name, p.Amount, p.AdvanceAmount }).ToListAsync(token);
        var rows = payments.Select(p => (IReadOnlyList<object?>)[p.TransactionDate, p.ReceiptNumber, p.AccountNo, p.Name, p.Classification, p.Channel, p.Amount, p.Amount - p.AdvanceAmount, p.AdvanceAmount]).ToList();
        return new ReportResult("advance-payments", "Advance payments", $"{from:yyyy-MM-dd} to {to:yyyy-MM-dd} · {rows.Count} payment{(rows.Count == 1 ? "" : "s")}",
            ["Date", "Receipt no.", "Account no.", "Consumer", "Classification", "Channel", "Amount paid", "Paid on charges", "Advance"], rows, ["Total", "", "", "", "", "", Sum(rows, 6), Sum(rows, 7), Sum(rows, 8)])
        { Links = payments.Select(p => Opens((1, ToReceipt(p.Id)), (2, ToConsumer(p.ConsumerId)), (3, ToConsumer(p.ConsumerId)))).ToList() };
    }
}
