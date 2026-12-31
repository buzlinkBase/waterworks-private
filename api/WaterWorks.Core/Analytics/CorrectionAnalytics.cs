using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;
using static WaterWorks.Core.Analytics.Figures;

namespace WaterWorks.Core.Analytics;

/// <summary>What was taken off the bills or put right after them: discounts, memos and disputes.</summary>
internal sealed class CorrectionAnalytics(WaterWorksContext db, AnalyticsScope scope, DateOnly today) : IAnalyticsArea
{
    private sealed record Discount(Guid BillId, Guid ConsumerId, string? Number, DateOnly Date, string Name, decimal Amount);
    private sealed record Memo(Guid Id, Guid ConsumerId, string? Number, DateOnly Date, MemoKind Kind, AdjustmentCategory Category, decimal Amount, string Reason, string AskedBy);
    private sealed record Dispute(Guid Id, Guid ConsumerId, string? Number, DisputeStatus State, DateOnly RaisedOn, DateOnly? ClosedOn, string Reason)
    {
        public decimal? Days => ClosedOn is { } day ? day.DayNumber - RaisedOn.DayNumber : null;
    }
    private sealed record Change(Guid ConsumerId, decimal Discount = 0, decimal Credit = 0, decimal Debit = 0, int Dispute = 0);
    private sealed record Enrollment(Guid Id, Guid ConsumerId, string Type, DateOnly? Until);

    private async Task<List<Discount>> DiscountsAsync(DateOnly from, DateOnly to, CancellationToken token) =>
        (await db.BillLines.AsNoTracking().Where(l => l.Kind == BillLineKind.Discount && l.Amount != 0 && l.Bill.BillState != BillStatus.Draft && l.Bill.BillDate >= from && l.Bill.BillDate <= to)
            .Select(l => new { l.BillId, l.Bill.ConsumerId, l.Bill.BillNumber, l.Bill.BillDate, l.Description, l.Amount }).ToListAsync(token))
        .Where(l => scope.Has(l.ConsumerId)).Select(l => new Discount(l.BillId, l.ConsumerId, l.BillNumber, l.BillDate, BillingAnalytics.ChargeName(l.Description), -l.Amount)).ToList();

    /// <summary>Approved memos, by the day they entered the ledger. One that was turned down changed nothing.</summary>
    private async Task<List<Memo>> MemosAsync(DateOnly from, DateOnly to, CancellationToken token) =>
        (await db.Adjustments.AsNoTracking().Where(a => a.AdjustmentState == AdjustmentStatus.Approved && a.EntryDate >= from && a.EntryDate <= to)
            .Select(a => new Memo(a.Id, a.ConsumerId, a.MemoNumber, a.EntryDate!.Value, a.Kind, a.Category, a.Amount, a.Reason, a.RequestedBy)).ToListAsync(token)).Where(a => scope.Has(a.ConsumerId)).ToList();

    private async Task<List<Dispute>> DisputesAsync(CancellationToken token) =>
        (await db.BillDisputes.AsNoTracking().Select(d => new { d.Id, d.ConsumerId, d.Bill.BillNumber, d.DisputeState, d.CreatedAt, d.ClosedAt, d.Reason }).ToListAsync(token)).Where(d => scope.Has(d.ConsumerId))
        .Select(d => new Dispute(d.Id, d.ConsumerId, d.BillNumber, d.DisputeState, LocalClock.DateOf(d.CreatedAt), d.DisputeState != DisputeStatus.Open && d.ClosedAt is { } at ? LocalClock.DateOf(at) : null, d.Reason)).ToList();

    /// <summary>Discounts in force today.</summary>
    private async Task<List<Enrollment>> EnrolledAsync(CancellationToken token) =>
        (await db.DiscountEnrollments.AsNoTracking().Where(e => e.EnrollmentState == EnrollmentStatus.Approved && (e.ValidFrom == null || e.ValidFrom <= today) && (e.ValidTo == null || e.ValidTo >= today))
            .Select(e => new Enrollment(e.Id, e.ConsumerId, e.DiscountType.Name, e.ValidTo)).ToListAsync(token)).Where(e => scope.Has(e.ConsumerId)).ToList();

    public async Task<AnalyticsResult> GetAsync(AnalyticsPeriod period, CancellationToken token)
    {
        var before = period.Before(today);
        var discounts = await DiscountsAsync(before.From, period.To, token);
        var memos = await MemosAsync(before.From, period.To, token);
        var disputes = await DisputesAsync(token);
        AnalyticsKpi Of(string key, string label, Func<AnalyticsPeriod, decimal?> of, AnalyticsUnit unit = AnalyticsUnit.Currency) => new(key, label, of(period), of(before), unit);
        decimal Sum(MemoKind kind, AnalyticsPeriod r) => memos.Where(m => m.Kind == kind && r.Covers(m.Date)).Sum(m => m.Amount);
        AnalyticsKpi[] kpis =
        [
            Of("discounts", "Discounts given", r => discounts.Where(d => r.Covers(d.Date)).Sum(d => d.Amount)),
            Of("discounted", "Bills with a discount", r => discounts.Where(d => r.Covers(d.Date)).Select(d => d.BillId).Distinct().Count(), AnalyticsUnit.Count),
            Of("credit", "Credit memos", r => Sum(MemoKind.Credit, r)),
            Of("debit", "Debit memos", r => Sum(MemoKind.Debit, r)),
            Of("raised", "Disputes raised", r => disputes.Count(d => r.Covers(d.RaisedOn)), AnalyticsUnit.Count),
            Of("days", "Average days to close a dispute", r => Average(disputes.Where(d => r.Covers(d.ClosedOn)).Select(d => d.Days!.Value)), AnalyticsUnit.Days),
            new("open", "Disputes open", disputes.Count(d => d.State == DisputeStatus.Open), null, AnalyticsUnit.Count, true),
        ];
        var (given, made, raised) = (discounts.Where(d => period.Covers(d.Date)).ToList(), memos.Where(m => period.Covers(m.Date)).ToList(), disputes.Where(d => period.Covers(d.RaisedOn)).ToList());
        var types = new Parts<Discount>("type", given, d => (d.Name, d.Name), d => d.Amount);
        List<AnalyticsColumn> series = [Money("discounts", "Discounts"), Money("credit", "Credit (owes less)"), Money("debit", "Debit (owes more)"), Number("raised", "Raised"), Number("closed", "Closed"), .. types.Columns(AnalyticsUnit.Currency)];
        var points = period.Months.Select(month =>
        {
            var part = period.Of(month);
            var of = given.Where(d => part.Covers(d.Date)).ToList();
            var values = Values(("discounts", of.Sum(d => d.Amount)), ("credit", Sum(MemoKind.Credit, part)), ("debit", Sum(MemoKind.Debit, part)), ("raised", raised.Count(d => part.Covers(d.RaisedOn))), ("closed", disputes.Count(d => part.Covers(d.ClosedOn))));
            types.Fill(values, of);
            return new AnalyticsPoint(AnalyticsPeriod.Label(month), values);
        }).ToList();
        (string, decimal?)[] Memos(List<Memo> m) => [("credit", m.Where(x => x.Kind == MemoKind.Credit).Sum(x => x.Amount)), ("debit", m.Where(x => x.Kind == MemoKind.Debit).Sum(x => x.Amount)), ("memos", m.Count)];
        AnalyticsColumn[] memoColumns = [Money("credit", "Credit"), Money("debit", "Debit"), Number("memos", "Memos")];
        return new AnalyticsResult(period.From, period.To, kpis, series, points,
        [
            By("type", "Discounts by type", [Money("amount", "Given"), Number("bills", "Bills"), Money("average", "Average per bill")], given, d => (d.Name, d.Name),
                d => [("amount", d.Sum(x => x.Amount)), ("bills", d.Select(x => x.BillId).Distinct().Count()), ("average", Math.Round(d.Sum(x => x.Amount) / d.Select(x => x.BillId).Distinct().Count(), 2))]),
            By("enrolled", "Enrolled in a discount, today", [Number("consumers", "Consumers")], await EnrolledAsync(token), e => (e.Type, e.Type), e => [("consumers", e.Count)]),
            By("category", "Memos by reason", memoColumns, made, m => (m.Category.ToString(), Words(m.Category)), Memos),
            By("asker", "Memos by who asked", memoColumns, made, m => (m.AskedBy, m.AskedBy), Memos),
            By("outcome", "Disputes raised, by where they stand", [Number("disputes", "Disputes")], raised, d => (d.State.ToString(), Words(d.State)), d => [("disputes", d.Count)]),
            By("zone", "By zone", [Money("discounts", "Discounts"), Money("credit", "Credit memos"), Money("debit", "Debit memos"), Number("disputes", "Disputes raised")],
                given.Select(d => new Change(d.ConsumerId, Discount: d.Amount)).Concat(made.Select(m => m.Kind == MemoKind.Credit ? new Change(m.ConsumerId, Credit: m.Amount) : new Change(m.ConsumerId, Debit: m.Amount)))
                    .Concat(raised.Select(d => new Change(d.ConsumerId, Dispute: 1))), x => scope.Of(x.ConsumerId).ByZone,
                x => [("discounts", x.Sum(i => i.Discount)), ("credit", x.Sum(i => i.Credit)), ("debit", x.Sum(i => i.Debit)), ("disputes", x.Sum(i => i.Dispute))]),
        ]);
    }

    public async Task<AnalyticsRecords> RecordsAsync(AnalyticsPeriod period, AnalyticsDrill drill, CancellationToken token)
    {
        var part = period.In(drill.Month);
        if (drill.Figure is "discounts" or "discounted" or "type" or "zone")
        {
            var all = await DiscountsAsync(period.From, period.To, token);
            var types = new Parts<Discount>("type", all, d => (d.Name, d.Name), d => d.Amount);
            var bills = all.Where(d => part.Covers(d.Date) && drill.Figure switch { "type" => types.Has(d, drill.Key), "zone" => scope.Of(d.ConsumerId).KeyIn("zone") == drill.Key, _ => true })
                .GroupBy(d => d.BillId).Select(g => scope.Record("bill", g.Key, g.First().ConsumerId, g.First().Number ?? "", g.First().Date, null, g.Sum(d => d.Amount), string.Join(", ", g.Select(d => d.Name).Distinct())));
            if (drill.Figure != "zone") return AnalyticsRecords.Of(bills);
            // A zone's row is all three, so its list is too.
            var others = (await MemosAsync(part.From, part.To, token)).Where(m => scope.Of(m.ConsumerId).KeyIn("zone") == drill.Key).Select(OfMemo)
                .Concat((await DisputesAsync(token)).Where(d => part.Covers(d.RaisedOn) && scope.Of(d.ConsumerId).KeyIn("zone") == drill.Key).Select(d => OfDispute(d, d.RaisedOn)));
            var records = AnalyticsRecords.Of(bills.Concat(others));
            // Amounts taken off and added don't make one total.
            return records with { TotalAmount = null };
        }
        switch (drill.Figure)
        {
            case "credit": return await Memos(m => m.Kind == MemoKind.Credit);
            case "debit": return await Memos(m => m.Kind == MemoKind.Debit);
            case "category": return await Memos(m => m.Category.ToString() == drill.Key) with { TotalAmount = null };
            case "asker": return await Memos(m => m.AskedBy == (drill.Key ?? "")) with { TotalAmount = null };
            case "raised": return await Disputes(d => part.Covers(d.RaisedOn), d => d.RaisedOn);
            case "outcome": return await Disputes(d => part.Covers(d.RaisedOn) && d.State.ToString() == drill.Key, d => d.RaisedOn);
            case "closed" or "days": return await Disputes(d => part.Covers(d.ClosedOn), d => d.ClosedOn);
            case "open": return await Disputes(d => d.State == DisputeStatus.Open, d => d.RaisedOn);
            case "enrolled":
                return AnalyticsRecords.Of((await EnrolledAsync(token)).Where(e => e.Type == drill.Key).Select(e => scope.Record("discount", e.Id, e.ConsumerId, scope.Of(e.ConsumerId).AccountNo, null, null, null,
                    e.Until is { } day ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Until {day:MMM d, yyyy}") : "No end date")));
            default: throw NoSuchFigure();
        }

        AnalyticsRecord OfMemo(Memo m) => scope.Record("memo", m.Id, m.ConsumerId, m.Number ?? "", m.Date, m.Kind.ToString(), m.Amount, m.Reason);
        AnalyticsRecord OfDispute(Dispute d, DateOnly? on) => scope.Record("dispute", d.Id, d.ConsumerId, d.Number ?? "", on, d.State.ToString(), null, d.Reason);
        async Task<AnalyticsRecords> Memos(Func<Memo, bool> of) => AnalyticsRecords.Of((await MemosAsync(part.From, part.To, token)).Where(of).Select(OfMemo));
        async Task<AnalyticsRecords> Disputes(Func<Dispute, bool> of, Func<Dispute, DateOnly?> on) => AnalyticsRecords.Of((await DisputesAsync(token)).Where(of).Select(d => OfDispute(d, on(d))));
    }
}
