using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;
using static WaterWorks.Core.Analytics.Figures;

namespace WaterWorks.Core.Analytics;

/// <summary>What was paid, how, and how soon. A reversed payment is money that never stayed, so it only counts as reversed.</summary>
internal sealed class CollectionAnalytics(WaterWorksContext db, AnalyticsScope scope, DateOnly today) : IAnalyticsArea
{
    private sealed record Row(Guid Id, Guid ConsumerId, string Receipt, DateOnly Date, decimal Amount, decimal Advance, Guid ChannelId, string Channel, string ReceivedBy, bool Reversed, string? Why)
    {
        public (string, string) ByChannel => (ChannelId.ToString(), Channel);
        public (string, string) ByCashier => (ReceivedBy, ReceivedBy == "" ? "Not recorded" : ReceivedBy);
    }
    private sealed record Session(Guid Id, string Cashier, DateOnly Date, decimal Variance);
    private sealed record Applied(Guid PaymentId, string Kind, decimal Amount);

    private const string Advance = "Advance";
    private static readonly Dictionary<string, string> AppliedLabels = new()
    {
        [nameof(LedgerEntryKind.Bill)] = "Bills", [nameof(LedgerEntryKind.Penalty)] = "Penalties", [nameof(LedgerEntryKind.Opening)] = "Balances before Water Works",
        [nameof(LedgerEntryKind.Fee)] = "Fees and deposits", [nameof(LedgerEntryKind.Adjustment)] = "Debit memos", [Advance] = "Paid in advance",
    };

    private async Task<List<Row>> PaymentsAsync(DateOnly from, DateOnly to, CancellationToken token) =>
        (await db.Payments.AsNoTracking().Where(p => p.TransactionDate >= from && p.TransactionDate <= to)
            .Select(p => new Row(p.Id, p.ConsumerId, p.ReceiptNumber, p.TransactionDate, p.Amount, p.AdvanceAmount, p.ChannelId, p.Channel.Name, p.ReceivedBy, p.PaymentState == PaymentStatus.Reversed, p.ReversalReason)).ToListAsync(token))
        .Where(p => scope.Has(p.ConsumerId)).ToList();

    private async Task<List<(Guid ConsumerId, DateOnly Date, decimal Amount)>> BilledAsync(DateOnly from, DateOnly to, CancellationToken token) =>
        (await db.Bills.AsNoTracking().Where(b => b.BillState != BillStatus.Draft && b.BillDate >= from && b.BillDate <= to).Select(b => new { b.ConsumerId, b.BillDate, b.CurrentCharges }).ToListAsync(token))
        .Where(b => scope.Has(b.ConsumerId)).Select(b => (b.ConsumerId, b.BillDate, b.CurrentCharges)).ToList();

    /// <summary>The bills whose due date has passed. One that is due today can still be paid on time.</summary>
    private Task<List<BillFate>> DueAsync(DateOnly from, DateOnly to, CancellationToken token) =>
        BillFates.LoadAsync(db, db.Bills.Where(b => b.DueDate >= from && b.DueDate <= to && b.DueDate < today), scope, token);

    /// <summary>What each payment went to: the kinds of charges it paid, and what was left over.</summary>
    private async Task<List<Applied>> AppliedAsync(IReadOnlyCollection<Row> payments, AnalyticsPeriod period, CancellationToken token)
    {
        var chosen = payments.Select(p => p.Id).ToHashSet();
        var parts = await (from a in db.PaymentAllocations.AsNoTracking()
                           join l in db.LedgerEntries.AsNoTracking() on a.LedgerEntryId equals l.Id
                           where a.Payment.PaymentState == PaymentStatus.Posted && a.Payment.TransactionDate >= period.From && a.Payment.TransactionDate <= period.To
                           select new { a.PaymentId, l.Kind, a.Amount }).ToListAsync(token);
        return [.. parts.Where(a => chosen.Contains(a.PaymentId)).Select(a => new Applied(a.PaymentId, a.Kind.ToString(), a.Amount)),
            .. payments.Where(p => p.Advance > 0).Select(p => new Applied(p.Id, Advance, p.Advance))];
    }

    private async Task<List<Session>> SessionsAsync(AnalyticsPeriod period, CancellationToken token) =>
        await db.CashSessions.AsNoTracking().Where(s => s.SessionState == CashSessionStatus.Closed && s.BusinessDate >= period.From && s.BusinessDate <= period.To)
            .Select(s => new Session(s.Id, s.CashierName, s.BusinessDate, s.Variance ?? 0)).ToListAsync(token);

    private static decimal? DaysToPay(IEnumerable<BillFate> due) => Average(due.Where(f => f.PaidOn is not null).Select(f => (decimal)(f.PaidOn!.Value.DayNumber - f.BillDate.DayNumber)));

    public async Task<AnalyticsResult> GetAsync(AnalyticsPeriod period, CancellationToken token)
    {
        var before = period.Before(today);
        var all = await PaymentsAsync(before.From, period.To, token);
        var billed = await BilledAsync(before.From, period.To, token);
        var due = await DueAsync(before.From, period.To, token);
        var now = all.Where(p => period.Covers(p.Date) && !p.Reversed).ToList();
        var total = now.Sum(p => p.Amount);

        AnalyticsKpi Of(string key, string label, Func<AnalyticsPeriod, List<Row>, decimal?> of, AnalyticsUnit unit = AnalyticsUnit.Currency) =>
            new(key, label, of(period, now), of(before, all.Where(p => before.Covers(p.Date) && !p.Reversed).ToList()), unit);
        AnalyticsKpi[] kpis =
        [
            Of("collected", "Collected", (_, p) => p.Sum(x => x.Amount)),
            Of("efficiency", "Collected ÷ billed", (r, p) => Percent(p.Sum(x => x.Amount), billed.Where(b => r.Covers(b.Date)).Sum(b => b.Amount)), AnalyticsUnit.Percent),
            Of("payments", "Payments", (_, p) => p.Count, AnalyticsUnit.Count),
            Of("payers", "Consumers who paid", (_, p) => p.Select(x => x.ConsumerId).Distinct().Count(), AnalyticsUnit.Count),
            Of("average", "Average payment", (_, p) => Average(p.Select(x => x.Amount), 2)),
            Of("rate", "Bills paid on time", (r, _) => { var of = due.Where(f => r.Covers(f.DueDate)).ToList(); return Percent(of.Count(f => f.OnTime), of.Count); }, AnalyticsUnit.Percent),
            Of("days", "Average days to pay", (r, _) => DaysToPay(due.Where(f => r.Covers(f.DueDate))), AnalyticsUnit.Days),
            Of("reversed", "Reversed payments", (r, _) => all.Where(p => p.Reversed && r.Covers(p.Date)).Sum(p => p.Amount)),
        ];

        var channels = new Parts<Row>("channel", now, p => p.ByChannel, p => p.Amount);
        List<AnalyticsColumn> series = [Money("billed", "Billed"), Money("collected", "Collected"), Rate("efficiency", "Collected ÷ billed"), Number("payments", "Payments"), Money("reversed", "Reversed"),
            Number("onTime", "Paid on time"), Number("late", "Late or unpaid"), Rate("rate", "Paid by the due date"), Days("days", "Days from bill to full payment"), .. channels.Columns(AnalyticsUnit.Currency)];
        var points = period.Months.Select(month =>
        {
            var part = period.Of(month);
            var payments = now.Where(p => part.Covers(p.Date)).ToList();
            var (bill, paid) = (billed.Where(b => part.Covers(b.Date)).Sum(b => b.Amount), payments.Sum(p => p.Amount));
            var bills = due.Where(f => part.Covers(f.DueDate)).ToList();
            var onTime = bills.Count(f => f.OnTime);
            var values = Values(("billed", bill), ("collected", paid), ("efficiency", Percent(paid, bill)), ("payments", payments.Count), ("reversed", all.Where(p => p.Reversed && part.Covers(p.Date)).Sum(p => p.Amount)),
                ("onTime", onTime), ("late", bills.Count - onTime), ("rate", Percent(onTime, bills.Count)), ("days", DaysToPay(bills)));
            channels.Fill(values, payments);
            return new AnalyticsPoint(AnalyticsPeriod.Label(month), values);
        }).ToList();

        AnalyticsColumn[] columns = [Money("collected", "Collected"), Rate("share", "Share"), Number("payments", "Payments"), Money("average", "Average")];
        (string, decimal?)[] Sum(List<Row> p) => [("collected", p.Sum(x => x.Amount)), ("share", Percent(p.Sum(x => x.Amount), total)), ("payments", p.Count), ("average", Average(p.Select(x => x.Amount), 2))];
        AnalyticsBreakdown Against(string key, string title, Func<Person, (string, string)> of) => By(key, title, [Money("collected", "Collected"), Money("billed", "Billed"), Rate("efficiency", "Collected ÷ billed")],
            now.Select(p => (p.ConsumerId, Paid: p.Amount, Billed: 0m)).Concat(billed.Where(b => period.Covers(b.Date)).Select(b => (b.ConsumerId, Paid: 0m, Billed: b.Amount))), x => of(scope.Of(x.ConsumerId)),
            x => [("collected", x.Sum(i => i.Paid)), ("billed", x.Sum(i => i.Billed)), ("efficiency", Percent(x.Sum(i => i.Paid), x.Sum(i => i.Billed)))]);
        List<AnalyticsBreakdown> breakdowns =
        [
            By("channel", "By payment channel", columns, now, p => p.ByChannel, Sum),
            By("applied", "What payments went to", [Money("amount", "Paid"), Number("payments", "Payments")], await AppliedAsync(now, period, token), a => (a.Kind, AppliedLabels.GetValueOrDefault(a.Kind, a.Kind)),
                a => [("amount", a.Sum(x => x.Amount)), ("payments", a.Select(x => x.PaymentId).Distinct().Count())]),
            Against("zone", "By zone", p => p.ByZone),
            Against("classification", "By classification", p => p.ByClassification),
            By("cashier", "By who received it", columns, now, p => p.ByCashier, Sum),
            Listing("weekday", "By day of the week", columns, Enumerable.Range(1, 7).Select(d => ((DayOfWeek)(d % 7)).ToString()).Select(d => (d, d)).ToList(), now, p => p.Date.DayOfWeek.ToString(), Sum),
        ];
        // A cash drawer belongs to no zone or classification.
        if (scope.IsEveryone)
            breakdowns.Add(By("session", "Cash counts, by cashier", [Money("short", "Short"), Money("over", "Over"), Number("sessions", "Sessions closed")], await SessionsAsync(period, token), s => (s.Cashier, s.Cashier),
                s => [("short", -s.Where(x => x.Variance < 0).Sum(x => x.Variance)), ("over", s.Where(x => x.Variance > 0).Sum(x => x.Variance)), ("sessions", s.Count)]));
        return new AnalyticsResult(period.From, period.To, kpis, series, points, breakdowns);
    }

    public async Task<AnalyticsRecords> RecordsAsync(AnalyticsPeriod period, AnalyticsDrill drill, CancellationToken token)
    {
        var part = period.In(drill.Month);
        if (drill.Figure is "onTime" or "late" or "rate" or "days")
            return AnalyticsRecords.Of((await DueAsync(part.From, part.To, token)).Where(f => drill.Figure switch { "onTime" => f.OnTime, "late" => !f.OnTime, "days" => f.PaidOn is not null, _ => true })
                .Select(f => scope.Record("bill", f.Id, f.ConsumerId, f.Number ?? "", f.BillDate, f.OnTime ? "On time" : f.PaidOn is null ? "Unpaid" : "Late", f.Charges,
                    string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Due {f.DueDate:MMM d, yyyy}{(f.PaidOn is { } day ? $", paid {day:MMM d, yyyy}" : "")}"))));
        if (drill.Figure == "session")
            return AnalyticsRecords.Of((scope.IsEveryone ? await SessionsAsync(period, token) : []).Where(s => s.Cashier == drill.Key)
                .Select(s => new AnalyticsRecord("cash-session", s.Id, null, s.Cashier, s.Date, "Cash session", s.Variance < 0 ? "Short" : s.Variance > 0 ? "Over" : "Balanced", s.Variance, null)));

        var all = await PaymentsAsync(period.From, period.To, token);
        var posted = all.Where(p => !p.Reversed).ToList();
        AnalyticsRecord Payment(Row p, decimal amount) => scope.Record("payment", p.Id, p.ConsumerId, p.Receipt, p.Date, p.Reversed ? "Reversed" : "Posted", amount, p.Reversed ? p.Why : p.Channel);
        if (drill.Figure == "applied")
        {
            var amounts = (await AppliedAsync(posted, period, token)).Where(a => a.Kind == drill.Key).GroupBy(a => a.PaymentId).ToDictionary(g => g.Key, g => g.Sum(a => a.Amount));
            return AnalyticsRecords.Of(posted.Where(p => amounts.ContainsKey(p.Id)).Select(p => Payment(p, amounts[p.Id])));
        }
        var channels = new Parts<Row>("channel", posted, p => p.ByChannel, p => p.Amount);
        Func<Row, bool> of = drill.Figure switch
        {
            "collected" or "payments" => _ => true,
            "reversed" => p => p.Reversed,
            "channel" => p => channels.Has(p, drill.Key),
            "cashier" => p => p.ReceivedBy == (drill.Key ?? ""),
            "weekday" => p => p.Date.DayOfWeek.ToString() == drill.Key,
            "zone" or "classification" => p => scope.Of(p.ConsumerId).KeyIn(drill.Figure) == drill.Key,
            _ => throw NoSuchFigure(),
        };
        return AnalyticsRecords.Of((drill.Figure == "reversed" ? all : posted).Where(p => part.Covers(p.Date) && of(p)).Select(p => Payment(p, p.Amount)));
    }
}
