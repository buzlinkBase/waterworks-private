using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;
using static WaterWorks.Core.Analytics.Figures;

namespace WaterWorks.Core.Analytics;

/// <summary>What the bills charged and to whom, by bill date. Drafts can still change, so only posted and released bills count.</summary>
internal sealed partial class BillingAnalytics(WaterWorksContext db, AnalyticsScope scope, AnalyticsQuery query, DateOnly today) : IAnalyticsArea
{
    private static readonly (string Key, string Label, decimal UpTo)[] Bands =
        [("200", "Up to 200", 200m), ("500", "200–500", 500m), ("1000", "500–1,000", 1000m), ("2000", "1,000–2,000", 2000m), ("5000", "2,000–5,000", 5000m), ("more", "Over 5,000", decimal.MaxValue)];

    private static readonly (string Key, string Label, BillLineKind Kind)[] Charges =
        [("water", "Water", BillLineKind.Water), ("surcharges", "Surcharges and E-VAT", BillLineKind.Surcharge), ("penalties", "Penalties", BillLineKind.Penalty), ("installments", "Installments", BillLineKind.ConsumerCharge)];

    private sealed record Row(Guid Id, Guid ConsumerId, string? Number, DateOnly Date, BillStatus State, decimal Amount, decimal Use, bool Metered);
    private sealed record LineSum(DateOnly Date, BillLineKind Kind, bool Metered, decimal Amount);

    private static string BandOf(Row b) => Bands.First(x => b.Amount <= x.UpTo).Key;

    /// <summary>What a bill line adds to a charge's name: "(12%)", "(21 m³ × 2.5)" or "(exempt)".</summary>
    [GeneratedRegex(@" \((?:[\d.,]+%|[\d.,]+ m³ × [\d.,]+|exempt)\)$")]
    private static partial Regex LineDetail();

    internal static string ChargeName(string line) => LineDetail().Replace(line, "");

    private IQueryable<Bill> Posted(DateOnly from, DateOnly to) => db.Bills.AsNoTracking().Where(b => b.BillState != BillStatus.Draft && b.BillDate >= from && b.BillDate <= to);

    private async Task<List<Row>> BillsAsync(DateOnly from, DateOnly to, CancellationToken token) =>
        (await Posted(from, to).Select(b => new Row(b.Id, b.ConsumerId, b.BillNumber, b.BillDate, b.BillState, b.CurrentCharges, b.Consumption, b.ReadingId != null)).ToListAsync(token)).Where(b => scope.Has(b.ConsumerId)).ToList();

    private IQueryable<BillLine> Lines(DateOnly from, DateOnly to)
    {
        var lines = db.BillLines.AsNoTracking().Where(l => l.Bill.BillState != BillStatus.Draft && l.Bill.BillDate >= from && l.Bill.BillDate <= to);
        if (query.ZoneId is { } zone) lines = lines.Where(l => l.Bill.Consumer.Route.ZoneId == zone);
        if (query.ClassificationId is { } kind) lines = lines.Where(l => l.Bill.Consumer.ClassificationId == kind);
        return lines;
    }

    private Task<List<LineSum>> SumsAsync(DateOnly from, DateOnly to, CancellationToken token) =>
        Lines(from, to).Where(l => l.Kind != BillLineKind.PreviousBalance).GroupBy(l => new { l.Bill.BillDate, l.Kind, Metered = l.Bill.ReadingId != null })
            .Select(g => new LineSum(g.Key.BillDate, g.Key.Kind, g.Key.Metered, g.Sum(l => l.Amount))).ToListAsync(token);

    /// <summary>The water charge of metered bills for each cubic metre, before discounts.</summary>
    private static decimal? Price(IEnumerable<LineSum> lines, IEnumerable<Row> bills)
    {
        var use = bills.Where(b => b.Metered).Sum(b => b.Use);
        return use <= 0 ? null : Math.Round(lines.Where(l => l.Metered && l.Kind == BillLineKind.Water).Sum(l => l.Amount) / use, 2);
    }

    public async Task<AnalyticsResult> GetAsync(AnalyticsPeriod period, CancellationToken token)
    {
        var before = period.Before(today);
        var all = await BillsAsync(before.From, period.To, token);
        var lines = await SumsAsync(before.From, period.To, token);
        var fates = await BillFates.LoadAsync(db, Posted(period.From, period.To), scope, token);
        var now = all.Where(b => period.Covers(b.Date)).ToList();
        var total = now.Sum(b => b.Amount);

        // A year earlier is only compared through today's date while the month is still going on.
        var yearTo = AnalyticsPeriod.Back(period.To > today && period.From <= today ? today : period.To, 12);
        var lastYear = await BillsAsync(period.From.AddMonths(-12), yearTo, token);

        AnalyticsKpi Of(string key, string label, Func<List<Row>, List<LineSum>, decimal?> of, AnalyticsUnit unit = AnalyticsUnit.Currency) => new(key, label,
            of(now, lines.Where(l => period.Covers(l.Date)).ToList()), of(all.Where(b => before.Covers(b.Date)).ToList(), lines.Where(l => before.Covers(l.Date)).ToList()), unit);
        AnalyticsKpi[] kpis =
        [
            Of("billed", "Billed", (b, _) => b.Sum(x => x.Amount)),
            Of("bills", "Bills", (b, _) => b.Count, AnalyticsUnit.Count),
            Of("average", "Average bill", (b, _) => Average(b.Select(x => x.Amount), 2)),
            Of("price", "Average price per m³", (b, l) => Price(l, b)),
            Of("penalties", "Penalties billed", (_, l) => l.Where(x => x.Kind == BillLineKind.Penalty).Sum(x => x.Amount)),
            new("unpaid", "Still unpaid of these bills", fates.Sum(f => f.Open), null, AnalyticsUnit.Currency, true),
        ];

        var classes = new Parts<Row>("classification", now, b => scope.Of(b.ConsumerId).ByClassification, b => b.Amount);
        List<AnalyticsColumn> series = [Money("billed", "Billed"), Number("bills", "Bills"), .. Charges.Select(c => Money(c.Key, c.Label)), Money("settled", "Paid or credited"), Money("unpaid", "Still unpaid"),
            Number("metered", "Metered"), Number("flat", "Flat rate"), Money("average", "Average bill"), Money("price", "Water charge per m³"), .. classes.Columns(AnalyticsUnit.Currency)];
        if (lastYear.Count > 0) series.Insert(0, Money("lastYear", "A year before"));

        var points = period.Months.Select(month =>
        {
            var part = period.Of(month);
            var bills = now.Where(b => part.Covers(b.Date)).ToList();
            var sums = lines.Where(l => part.Covers(l.Date)).ToList();
            var open = fates.Where(f => part.Covers(f.BillDate)).Sum(f => f.Open);
            var values = Values(("billed", bills.Sum(b => b.Amount)), ("bills", bills.Count), ("settled", bills.Sum(b => b.Amount) - open), ("unpaid", open), ("metered", bills.Count(b => b.Metered)), ("flat", bills.Count(b => !b.Metered)),
                ("average", Average(bills.Select(b => b.Amount), 2)), ("price", Price(sums, bills)));
            foreach (var c in Charges) values[c.Key] = sums.Where(l => l.Kind == c.Kind).Sum(l => l.Amount);
            if (lastYear.Count > 0) values["lastYear"] = lastYear.Where(b => AnalyticsPeriod.FirstOf(b.Date) == month.AddMonths(-12)).Sum(b => b.Amount);
            classes.Fill(values, bills);
            return new AnalyticsPoint(AnalyticsPeriod.Label(month), values);
        }).ToList();

        AnalyticsColumn[] columns = [Money("amount", "Billed"), Rate("share", "Share"), Number("bills", "Bills"), Money("average", "Average bill"), Volume("use", "Water used")];
        (string, decimal?)[] Sum(List<Row> b) => [("amount", b.Sum(x => x.Amount)), ("share", Percent(b.Sum(x => x.Amount), total)), ("bills", b.Count), ("average", Average(b.Select(x => x.Amount), 2)), ("use", b.Sum(x => x.Use))];
        var named = await Lines(period.From, period.To).Where(l => l.Kind == BillLineKind.Surcharge && l.Amount != 0).GroupBy(l => l.Description).Select(g => new { Name = g.Key, Amount = g.Sum(l => l.Amount), N = g.Count() }).ToListAsync(token);
        var skipped = await NotBilledAsync(period, token);
        return new AnalyticsResult(period.From, period.To, kpis, series, points,
        [
            By("classification", "By classification", columns, now, b => scope.Of(b.ConsumerId).ByClassification, Sum),
            By("zone", "By zone", columns, now, b => scope.Of(b.ConsumerId).ByZone, Sum),
            By("route", "By route", columns, now, b => scope.Of(b.ConsumerId).ByRoute, Sum),
            Listing("band", "Bills by amount", [Number("bills", "Bills"), Money("amount", "Billed"), Rate("share", "Share of billing")], Bands.Select(b => (b.Key, b.Label)).ToList(), now, BandOf,
                b => [("bills", b.Count), ("amount", b.Sum(x => x.Amount)), ("share", Percent(b.Sum(x => x.Amount), total))]),
            By("surcharge", "Surcharges and E-VAT", [Money("amount", "Billed"), Number("bills", "Bill lines")], named, n => (ChargeName(n.Name), ChargeName(n.Name)), n => [("amount", n.Sum(x => x.Amount)), ("bills", n.Sum(x => x.N))]),
            By("skipped", "Why consumers were not billed", [Number("times", "Times")], skipped, e => (e.Kind.ToString(), Words(e.Kind)), e => [("times", e.Count)]),
            By("consumer", $"Billed the most (top {Listed})", columns, now, b => scope.Of(b.ConsumerId).ByConsumer, Sum, Listed),
        ]);
    }

    private sealed record Skipped(Guid Id, Guid ConsumerId, Guid PeriodId, int Year, int Month, DateTime At, BillExceptionKind Kind, string Message);

    /// <summary>
    /// Consumers a run could not bill who still have no bill for that billing period, with the reason their latest run gave. Someone counts
    /// once for each period.
    /// </summary>
    private async Task<List<Skipped>> NotBilledAsync(AnalyticsPeriod period, CancellationToken token)
    {
        var (first, last) = (period.From.Year * 12 + period.From.Month, period.To.Year * 12 + period.To.Month);
        var rows = await db.BillExceptions.AsNoTracking()
            .Where(e => e.BillRun.BillingPeriod.Year * 12 + e.BillRun.BillingPeriod.Month >= first && e.BillRun.BillingPeriod.Year * 12 + e.BillRun.BillingPeriod.Month <= last
                && !db.Bills.Any(b => b.ConsumerId == e.ConsumerId && b.BillingPeriodId == e.BillRun.BillingPeriodId))
            .Select(e => new Skipped(e.Id, e.ConsumerId, e.BillRun.BillingPeriodId, e.BillRun.BillingPeriod.Year, e.BillRun.BillingPeriod.Month, e.BillRun.GeneratedAt, e.Kind, e.Message)).ToListAsync(token);
        return rows.Where(e => scope.Has(e.ConsumerId)).GroupBy(e => (e.ConsumerId, e.PeriodId)).Select(g => g.MaxBy(e => e.At)!).ToList();
    }

    public async Task<AnalyticsRecords> RecordsAsync(AnalyticsPeriod period, AnalyticsDrill drill, CancellationToken token)
    {
        var part = period.In(drill.Month);
        AnalyticsRecord Bill(Row b, decimal amount) => scope.Record("bill", b.Id, b.ConsumerId, b.Number ?? "", b.Date, b.State.ToString(), amount);

        if (drill.Figure == "skipped")
            return AnalyticsRecords.Of((await NotBilledAsync(period, token)).Where(e => e.Kind.ToString() == drill.Key)
                .Select(e => scope.Record("consumer", e.Id, e.ConsumerId, scope.Of(e.ConsumerId).AccountNo, new DateOnly(e.Year, e.Month, 1), null, null, e.Message)));

        var bills = await BillsAsync(period.From, period.To, token);
        var months = bills.Where(b => part.Covers(b.Date)).ToList();
        var kind = Charges.FirstOrDefault(c => c.Key == drill.Figure);
        if (kind.Key is not null || drill.Figure == "surcharge")
        {
            var wanted = kind.Key is null ? BillLineKind.Surcharge : kind.Kind;
            var lines = await Lines(part.From, part.To).Where(l => l.Kind == wanted && l.Amount != 0).Select(l => new { l.BillId, l.Description, l.Amount }).ToListAsync(token);
            var amounts = lines.Where(l => kind.Key is not null || ChargeName(l.Description) == drill.Key).GroupBy(l => l.BillId).ToDictionary(g => g.Key, g => g.Sum(l => l.Amount));
            return AnalyticsRecords.Of(months.Where(b => amounts.ContainsKey(b.Id)).Select(b => Bill(b, amounts[b.Id])));
        }
        if (drill.Figure is "unpaid" or "settled")
        {
            var open = (await BillFates.LoadAsync(db, Posted(part.From, part.To), scope, token)).ToDictionary(f => f.Id, f => f.Open);
            return AnalyticsRecords.Of(months.Select(b => Bill(b, drill.Figure == "unpaid" ? open.GetValueOrDefault(b.Id) : b.Amount - open.GetValueOrDefault(b.Id))).Where(r => r.Amount != 0));
        }
        var classes = new Parts<Row>("classification", bills, b => scope.Of(b.ConsumerId).ByClassification, b => b.Amount);
        Func<Row, bool> of = drill.Figure switch
        {
            "billed" or "bills" => _ => true,
            "metered" => b => b.Metered,
            "flat" => b => !b.Metered,
            "band" => b => BandOf(b) == drill.Key,
            "classification" => b => classes.Has(b, drill.Key),
            "zone" or "route" or "consumer" => b => scope.Of(b.ConsumerId).KeyIn(drill.Figure) == drill.Key,
            _ => throw NoSuchFigure(),
        };
        return AnalyticsRecords.Of(months.Where(of).Select(b => Bill(b, b.Amount)));
    }
}
