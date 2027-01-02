using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Aging;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;
using static WaterWorks.Core.Analytics.Figures;

namespace WaterWorks.Core.Analytics;

/// <summary>
/// The classifications against each other: how many of the consumers each one is, beside its part of the water, the billing and the debts.
/// A consumer here has a connection, on or cut: applicants have none yet, and closed accounts none anymore.
/// </summary>
internal sealed class ClassificationAnalytics(WaterWorksContext db, IAgingService aging, AnalyticsScope scope, DateOnly today) : IAnalyticsArea
{
    private sealed record Row(Guid Id, Guid ConsumerId, string? Number, DateOnly Date, BillStatus State, decimal Amount, decimal Use, bool Metered);

    /// <summary>What one consumer, bill or debt adds to its classification.</summary>
    private sealed record Mark((string, string) Place, int Consumers = 0, decimal Owed = 0, Row? Bill = null);

    private static bool IsConnected(Person p) => p.State is ConsumerStatus.Active or ConsumerStatus.Disconnected;

    private (string Key, string Label) ClassOf(Guid consumer) => scope.Of(consumer).ByClassification;

    private async Task<List<Row>> BillsAsync(DateOnly from, DateOnly to, CancellationToken token) =>
        // A flat-rate bill says nothing about water.
        (await db.Bills.AsNoTracking().Where(b => b.BillState != BillStatus.Draft && b.BillDate >= from && b.BillDate <= to)
            .Select(b => new Row(b.Id, b.ConsumerId, b.BillNumber, b.BillDate, b.BillState, b.CurrentCharges, b.ReadingId != null ? b.Consumption : 0, b.ReadingId != null)).ToListAsync(token))
        .Where(b => scope.Has(b.ConsumerId)).ToList();

    private async Task<List<(Guid Consumer, decimal Owed)>> DebtsAsync(CancellationToken token) =>
        (await aging.GetAsync(today, token)).Rows.Where(r => scope.Has(r.ConsumerId)).Select(r => (r.ConsumerId, r.Total)).ToList();

    /// <summary>The classifications with a color of their own, most consumers first. One order for the whole page, so each keeps its color on every chart.</summary>
    private (List<(string Key, string Label)> Top, bool HasOther) Rank(IEnumerable<Row> bills)
    {
        var ranked = scope.People.Where(IsConnected).Select(p => (Class: p.ByClassification, Count: 1)).Concat(bills.Select(b => (Class: ClassOf(b.ConsumerId), Count: 0)))
            .GroupBy(x => x.Class.Item1).OrderByDescending(g => g.Sum(x => x.Count)).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => g.First().Class).ToList();
        // One too many still fits in the place "Others" would take.
        var hasOther = ranked.Count > Charted + 1;
        return (ranked.Take(hasOther ? Charted : Charted + 1).ToList(), hasOther);
    }

    private static decimal? AverageUse(IEnumerable<Row> bills) => Average(bills.Where(b => b.Metered).Select(b => b.Use));
    private static decimal? AverageBill(IEnumerable<Row> bills) => Average(bills.Select(b => b.Amount), 2);

    public async Task<AnalyticsResult> GetAsync(AnalyticsPeriod period, CancellationToken token)
    {
        var before = period.Before(today);
        var all = await BillsAsync(before.From, period.To, token);
        var (now, then) = (all.Where(b => period.Covers(b.Date)).ToList(), all.Where(b => before.Covers(b.Date)).ToList());
        var debts = await DebtsAsync(token);
        var connected = scope.People.Where(IsConnected).ToList();
        var (use, billed, owed) = (now.Sum(b => b.Use), now.Sum(b => b.Amount), debts.Sum(d => d.Owed));
        var (top, hasOther) = Rank(now);

        var largest = connected.GroupBy(p => p.ByClassification).OrderByDescending(g => g.Count()).ThenBy(g => g.Key.Item1, StringComparer.Ordinal).FirstOrDefault();
        AnalyticsKpi[] kpis =
        [
            new("consumers", "Consumers", connected.Count, null, AnalyticsUnit.Count, true),
            new("largest", largest is null ? "Largest classification" : $"Largest: {largest.Key.Item2}", Percent(largest?.Count() ?? 0, connected.Count), null, AnalyticsUnit.Percent, true),
            new("use", "Water billed", use, then.Sum(b => b.Use), AnalyticsUnit.Volume),
            new("billed", "Billed", billed, then.Sum(b => b.Amount), AnalyticsUnit.Currency),
            new("owed", "Owed", owed, null, AnalyticsUnit.Currency, true),
        ];

        List<(string Key, string Label)> parts = hasOther ? [.. top, (Other, "Others")] : top;
        bool In(Guid consumer, string part) => IsIn(top, ClassOf(consumer).Key, part);
        List<AnalyticsColumn> series = [.. parts.Select(p => Number($"bills:{p.Key}", p.Label)), .. parts.Select(p => Volume($"averageUse:{p.Key}", p.Label)), .. parts.Select(p => Money($"averageBill:{p.Key}", p.Label))];
        var points = period.Months.Select(month =>
        {
            var span = period.Of(month);
            var bills = now.Where(b => span.Covers(b.Date)).ToList();
            return new AnalyticsPoint(AnalyticsPeriod.Label(month), Values([.. parts.SelectMany(p =>
            {
                var own = bills.Where(b => In(b.ConsumerId, p.Key)).ToList();
                return new (string, decimal?)[] { ($"bills:{p.Key}", own.Count), ($"averageUse:{p.Key}", AverageUse(own)), ($"averageBill:{p.Key}", AverageBill(own)) };
            })]));
        }).ToList();

        var marks = connected.Select(p => new Mark(p.ByClassification, Consumers: 1)).Concat(debts.Select(d => new Mark(ClassOf(d.Consumer), Owed: d.Owed))).Concat(now.Select(b => new Mark(ClassOf(b.ConsumerId), Bill: b))).ToList();
        static List<Row> Bills(List<Mark> m) => m.Where(x => x.Bill is not null).Select(x => x.Bill!).ToList();
        return new AnalyticsResult(period.From, period.To, kpis, series, points,
        [
            By("share", "Each classification's share", [Rate("consumers", "Of the consumers"), Rate("use", "Of the water"), Rate("billed", "Of the billing"), Rate("owed", "Of what is owed")], marks, m => m.Place,
                m => [("consumers", Percent(m.Sum(x => x.Consumers), connected.Count)), ("use", Percent(Bills(m).Sum(b => b.Use), use)), ("billed", Percent(Bills(m).Sum(b => b.Amount), billed)), ("owed", Percent(m.Sum(x => x.Owed), owed))]),
            By("classification", "Consumers by classification, today", [Number("consumers", "Consumers"), Rate("share", "Share"), Number("active", "Active"), Number("off", "Disconnected"), Rate("offRate", "Share disconnected")],
                connected, p => p.ByClassification, p =>
                {
                    var off = p.Count(x => x.State == ConsumerStatus.Disconnected);
                    return [("consumers", p.Count), ("share", Percent(p.Count, connected.Count)), ("active", p.Count - off), ("off", off), ("offRate", Percent(off, p.Count))];
                }),
            By("billing", "Billing and water by classification", [Money("billed", "Billed"), Number("bills", "Bills"), Money("averageBill", "Average bill"), Volume("use", "Water billed"), Volume("averageUse", "Average use per bill"), Money("owed", "Owed, today")],
                marks, m => m.Place, m =>
                {
                    var bills = Bills(m);
                    return [("billed", bills.Sum(b => b.Amount)), ("bills", bills.Count), ("averageBill", AverageBill(bills)), ("use", bills.Sum(b => b.Use)), ("averageUse", AverageUse(bills)), ("owed", m.Sum(x => x.Owed))];
                }),
            By("zone", "Classifications in each zone, today", [Number("consumers", "Consumers"), .. parts.Select(p => Number($"in:{p.Key}", p.Label))], connected, p => p.ByZone,
                p => [("consumers", p.Count), .. parts.Select(c => ($"in:{c.Key}", (decimal?)p.Count(x => In(x.Id, c.Key))))]),
        ]);
    }

    private static bool IsIn(List<(string Key, string Label)> top, string classification, string? part) => part == Other ? top.All(t => t.Key != classification) : classification == part;

    public async Task<AnalyticsRecords> RecordsAsync(AnalyticsPeriod period, AnalyticsDrill drill, CancellationToken token)
    {
        switch (drill.Figure)
        {
            case "consumers": return People(_ => true);
            case "share" or "classification" or "zone": return People(p => p.KeyIn(drill.Figure == "zone" ? "zone" : "classification") == drill.Key);
            case "largest":
                var largest = Rank([]).Top.Select(t => t.Key).FirstOrDefault();
                return People(p => p.ByClassification.Item1 == largest);
            case "owed":
                return AnalyticsRecords.Of((await DebtsAsync(token)).Select(d => scope.Record("consumer", d.Consumer, d.Consumer, scope.Of(d.Consumer).AccountNo, null, scope.Of(d.Consumer).State.ToString(), d.Owed)));
        }

        var part = period.In(drill.Month);
        // The whole period, so that "Others" are the same ones as on the chart.
        var all = await BillsAsync(period.From, period.To, token);
        var top = Rank(all).Top;
        bool InPart(Row b) => IsIn(top, ClassOf(b.ConsumerId).Key, drill.Key);
        var (of, isWater) = drill.Figure switch
        {
            "billed" => ((Func<Row, bool>)(_ => true), false),
            "use" => (b => b.Metered, true),
            "bills" or "billing" or "averageBill" => (InPart, false),
            "averageUse" => (b => b.Metered && InPart(b), true),
            _ => throw NoSuchFigure(),
        };
        return AnalyticsRecords.Of(all.Where(b => part.Covers(b.Date) && of(b)).Select(b => scope.Record("bill", b.Id, b.ConsumerId, b.Number ?? "", b.Date, b.State.ToString(), isWater ? b.Use : b.Amount)),
            isWater ? AnalyticsUnit.Volume : AnalyticsUnit.Currency);

        AnalyticsRecords People(Func<Person, bool> which) => AnalyticsRecords.Of(scope.People.Where(p => IsConnected(p) && which(p)).Select(p => scope.Record("consumer", p.Id, p.Id, p.AccountNo, null, p.State.ToString(), null)));
    }
}
