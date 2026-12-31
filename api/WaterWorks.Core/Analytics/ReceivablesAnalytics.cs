using WaterWorks.Core.Aging;
using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;
using static WaterWorks.Core.Analytics.Figures;

namespace WaterWorks.Core.Analytics;

/// <summary>Who owes, how much and for how long. It is today's aging report, with what was owed at the end of each month beside it.</summary>
internal sealed class ReceivablesAnalytics(WaterWorksContext db, IAgingService aging, AnalyticsScope scope, DateOnly today) : IAnalyticsArea
{
    private sealed record Debt(Guid ConsumerId, decimal Owed, decimal Overdue, decimal Oldest, IReadOnlyList<decimal> Amounts);

    private async Task<(IReadOnlyList<string> Buckets, List<Debt> Debts)> TodayAsync(CancellationToken token)
    {
        var report = await aging.GetAsync(today, token);
        // Everything past the first bucket is older than the shortest boundary: that is what is overdue.
        return (report.Buckets, report.Rows.Where(r => scope.Has(r.ConsumerId)).Select(r => new Debt(r.ConsumerId, r.Total, r.Total - r.Amounts[0], r.Amounts[^1], r.Amounts)).ToList());
    }

    /// <summary>What each consumer's ledger came to by each of the days. Negative: held in advance.</summary>
    private async Task<List<Dictionary<Guid, decimal>>> BalancesAsync(IReadOnlyList<DateOnly> days, CancellationToken token)
    {
        var last = days[^1];
        var moves = (await db.LedgerEntries.AsNoTracking().Where(l => l.EntryDate <= last).GroupBy(l => new { l.ConsumerId, l.EntryDate }).Select(g => new { g.Key.ConsumerId, g.Key.EntryDate, Net = g.Sum(l => l.Debit - l.Credit) }).ToListAsync(token))
            .Where(m => scope.Has(m.ConsumerId)).OrderBy(m => m.EntryDate).ToList();
        var (running, next, result) = (new Dictionary<Guid, decimal>(), 0, new List<Dictionary<Guid, decimal>>());
        foreach (var day in days)
        {
            for (; next < moves.Count && moves[next].EntryDate <= day; next++) running[moves[next].ConsumerId] = running.GetValueOrDefault(moves[next].ConsumerId) + moves[next].Net;
            result.Add(new Dictionary<Guid, decimal>(running));
        }
        return result;
    }

    /// <summary>The last day of the month that has come, inside the period.</summary>
    private DateOnly EndOf(AnalyticsPeriod period, DateOnly month) { var end = period.Of(month).To; return end > today ? today : end; }

    public async Task<AnalyticsResult> GetAsync(AnalyticsPeriod period, CancellationToken token)
    {
        var (buckets, debts) = await TodayAsync(token);
        var months = period.Months.Where(m => m <= today).ToList();
        var balances = await BalancesAsync([.. months.Select(m => EndOf(period, m)), today], token);
        var total = debts.Sum(d => d.Owed);

        AnalyticsKpi Now(string key, string label, decimal? value, AnalyticsUnit unit = AnalyticsUnit.Currency) => new(key, label, value, null, unit, true);
        AnalyticsKpi[] kpis =
        [
            Now("owed", "Owed", total),
            Now("overdue", $"Older than {buckets[0].Split('–')[^1]}", debts.Sum(d => d.Overdue)),
            Now("oldest", buckets[^1], debts.Sum(d => d.Oldest)),
            Now("owing", "Consumers who owe", debts.Count, AnalyticsUnit.Count),
            Now("average", "Average owed", Average(debts.Select(d => d.Owed), 2)),
            Now("advance", "Held in advance", -balances[^1].Values.Where(b => b < 0).Sum()),
        ];
        var points = months.Select((month, i) => new AnalyticsPoint(AnalyticsPeriod.Label(month), Values(("owedThen", balances[i].Values.Where(b => b > 0).Sum()), ("owingThen", balances[i].Values.Count(b => b > 0)),
            ("advanceThen", -balances[i].Values.Where(b => b < 0).Sum())))).ToList();

        AnalyticsColumn[] columns = [Money("owed", "Owed"), Money("overdue", "Overdue"), Rate("share", "Share"), Number("consumers", "Consumers")];
        (string, decimal?)[] Sum(List<Debt> d) => [("owed", d.Sum(x => x.Owed)), ("overdue", d.Sum(x => x.Overdue)), ("share", Percent(d.Sum(x => x.Owed), total)), ("consumers", d.Count)];
        return new AnalyticsResult(period.From, period.To, kpis, [Money("owedThen", "Owed"), Number("owingThen", "Consumers who owe"), Money("advanceThen", "Held in advance")], points,
        [
            new("age", "By age of the debt", [Money("owed", "Owed"), Rate("share", "Share"), Number("consumers", "Consumers")], buckets.Select((label, i) =>
                new AnalyticsRow(i.ToString(), label, Values(("owed", debts.Sum(d => d.Amounts[i])), ("share", Percent(debts.Sum(d => d.Amounts[i]), total)), ("consumers", debts.Count(d => d.Amounts[i] > 0))))).ToList()),
            By("state", "By consumer status", columns, debts, d => (scope.Of(d.ConsumerId).State.ToString(), Words(scope.Of(d.ConsumerId).State)), Sum),
            By("zone", "By zone", columns, debts, d => scope.Of(d.ConsumerId).ByZone, Sum),
            By("route", "By route", columns, debts, d => scope.Of(d.ConsumerId).ByRoute, Sum),
            By("classification", "By classification", columns, debts, d => scope.Of(d.ConsumerId).ByClassification, Sum),
            By("consumer", $"Largest balances (top {Listed})", [Money("owed", "Owed"), Money("overdue", "Overdue"), Money("oldest", buckets[^1])], debts, d => scope.Of(d.ConsumerId).ByConsumer,
                d => [("owed", d.Sum(x => x.Owed)), ("overdue", d.Sum(x => x.Overdue)), ("oldest", d.Sum(x => x.Oldest))], Listed),
        ]);
    }

    public async Task<AnalyticsRecords> RecordsAsync(AnalyticsPeriod period, AnalyticsDrill drill, CancellationToken token)
    {
        AnalyticsRecord Consumer(Guid id, decimal amount) => scope.Record("consumer", id, id, scope.Of(id).AccountNo, null, scope.Of(id).State.ToString(), amount);
        if (drill.Figure is "owedThen" or "advanceThen" or "advance")
        {
            var day = drill.Figure == "advance" ? today : EndOf(period, AnalyticsPeriod.FirstOf(period.In(drill.Month).To));
            var sign = drill.Figure == "owedThen" ? 1 : -1;
            return AnalyticsRecords.Of((await BalancesAsync([day], token))[0].Where(b => sign * b.Value > 0).Select(b => Consumer(b.Key, sign * b.Value)));
        }
        var (buckets, debts) = await TodayAsync(token);
        if (drill.Figure == "age")
            return int.TryParse(drill.Key, out var i) && i >= 0 && i < buckets.Count ? AnalyticsRecords.Of(debts.Where(d => d.Amounts[i] > 0).Select(d => Consumer(d.ConsumerId, d.Amounts[i]))) : throw NoSuchFigure();
        (Func<Debt, bool> Of, Func<Debt, decimal> Amount) figure = drill.Figure switch
        {
            "owed" => (_ => true, d => d.Owed),
            "overdue" => (d => d.Overdue > 0, d => d.Overdue),
            "oldest" => (d => d.Oldest > 0, d => d.Oldest),
            "state" => (d => scope.Of(d.ConsumerId).State.ToString() == drill.Key, d => d.Owed),
            "zone" or "route" or "classification" or "consumer" => (d => scope.Of(d.ConsumerId).KeyIn(drill.Figure) == drill.Key, d => d.Owed),
            _ => throw NoSuchFigure(),
        };
        return AnalyticsRecords.Of(debts.Where(figure.Of).Select(d => Consumer(d.ConsumerId, figure.Amount(d))));
    }
}
