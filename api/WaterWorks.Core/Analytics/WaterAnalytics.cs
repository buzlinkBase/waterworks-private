using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;
using static WaterWorks.Core.Analytics.Figures;

namespace WaterWorks.Core.Analytics;

/// <summary>How much water was billed, and how the readings behind it went.</summary>
internal sealed class WaterAnalytics(WaterWorksContext db, AnalyticsScope scope, DateOnly today) : IAnalyticsArea
{
    private static readonly (string Key, string Label, decimal UpTo)[] Bands =
        [("0", "None", 0m), ("10", "Up to 10 m³", 10m), ("20", "10–20 m³", 20m), ("30", "20–30 m³", 30m), ("50", "30–50 m³", 50m), ("more", "Over 50 m³", decimal.MaxValue)];

    private static readonly (string Key, string Label, ReadingFlags Flag)[] Flags =
        [("high", "High use", ReadingFlags.HighConsumption), ("zero", "No use", ReadingFlags.Zero), ("below", "Below the last one", ReadingFlags.BelowPrevious)];

    private sealed record Row(Guid Id, Guid ConsumerId, string? Number, DateOnly Date, BillStatus State, decimal Use);
    private sealed record Visit(Guid Id, Guid ConsumerId, int Year, int Month, bool Unread, ReadingFlags Flags, string? Why, string? Reader, decimal? Use, DateOnly? ReadOn)
    {
        public DateOnly First => new(Year, Month, 1);
        public string Reason => Text.Clean(Why) ?? "No reason given";
        public string ReadBy => Text.Clean(Reader) ?? "Not recorded";
    }
    private sealed record Device(Guid Id, string Number, MeterStatus State, string Brand, Guid? ConsumerId);

    private static string BandOf(Row b) => Bands.First(x => b.Use <= x.UpTo).Key;

    /// <summary>Metered bills. A flat-rate bill says nothing about water.</summary>
    private async Task<List<Row>> BillsAsync(DateOnly from, DateOnly to, CancellationToken token) =>
        (await db.Bills.AsNoTracking().Where(b => b.BillState != BillStatus.Draft && b.ReadingId != null && b.BillDate >= from && b.BillDate <= to).Select(b => new Row(b.Id, b.ConsumerId, b.BillNumber, b.BillDate, b.BillState, b.Consumption)).ToListAsync(token))
        .Where(b => scope.Has(b.ConsumerId)).ToList();

    /// <summary>The meters visited for the billing months. A rejected reading is taken again, so it is not a visit yet.</summary>
    private async Task<List<Visit>> VisitsAsync(DateOnly from, DateOnly to, CancellationToken token)
    {
        var (first, last) = (from.Year * 12 + from.Month, to.Year * 12 + to.Month);
        return (await db.Readings.AsNoTracking().Where(r => r.ReadingState != ReadingStatus.Rejected && r.BillingPeriod.Year * 12 + r.BillingPeriod.Month >= first && r.BillingPeriod.Year * 12 + r.BillingPeriod.Month <= last)
            .Select(r => new Visit(r.Id, r.ConsumerId, r.BillingPeriod.Year, r.BillingPeriod.Month, r.ReadingState == ReadingStatus.Unread, r.Flags, r.UnreadReason, r.ReaderName, r.Consumption, r.ReadOn)).ToListAsync(token))
            .Where(r => scope.Has(r.ConsumerId)).ToList();
    }

    private async Task<List<Device>> MetersAsync(CancellationToken token)
    {
        var holders = (await db.MeterAssignments.AsNoTracking().Where(a => a.ToDate == null).Select(a => new { a.MeterId, a.ConsumerId }).ToListAsync(token)).ToLookup(a => a.MeterId, a => a.ConsumerId);
        return (await db.Meters.AsNoTracking().Select(m => new { m.Id, m.MeterNo, m.MeterState, Brand = m.Brand != null ? m.Brand.Name : null }).ToListAsync(token))
            .Select(m => new Device(m.Id, m.MeterNo, m.MeterState, m.Brand ?? "No brand", holders[m.Id].Select(c => (Guid?)c).FirstOrDefault()))
            .Where(m => scope.IsEveryone || (m.ConsumerId is { } c && scope.Has(c))).ToList();
    }

    private static bool Has(Visit v, ReadingFlags flag) => !v.Unread && v.Flags.HasFlag(flag);

    public async Task<AnalyticsResult> GetAsync(AnalyticsPeriod period, CancellationToken token)
    {
        var before = period.Before(today);
        var all = await BillsAsync(before.From, period.To, token);
        var visits = await VisitsAsync(before.From, period.To, token);
        var (whole, wholeBefore) = (period.WholeMonths, before.WholeMonths);
        var now = all.Where(b => period.Covers(b.Date)).ToList();
        var seen = visits.Where(v => whole.Covers(v.First)).ToList();
        var total = now.Sum(b => b.Use);
        // A period inside one month has that same month before it, too: its readings are not a comparison.
        var comparable = wholeBefore.To < whole.From;

        AnalyticsKpi OfBills(string key, string label, Func<List<Row>, decimal?> of, AnalyticsUnit unit) => new(key, label, of(now), of(all.Where(b => before.Covers(b.Date)).ToList()), unit);
        AnalyticsKpi OfVisits(string key, string label, Func<List<Visit>, decimal?> of, AnalyticsUnit unit) => new(key, label, of(seen), comparable ? of(visits.Where(v => wholeBefore.Covers(v.First)).ToList()) : null, unit);
        AnalyticsKpi[] kpis =
        [
            OfBills("use", "Water billed", b => b.Sum(x => x.Use), AnalyticsUnit.Volume),
            OfBills("average", "Average use per bill", b => Average(b.Select(x => x.Use)), AnalyticsUnit.Volume),
            OfBills("none", "Bills with no use", b => b.Count(x => x.Use == 0), AnalyticsUnit.Count),
            OfVisits("rate", "Meters read", v => Percent(v.Count(x => !x.Unread), v.Count), AnalyticsUnit.Percent),
            OfVisits("unread", "Not read", v => v.Count(x => x.Unread), AnalyticsUnit.Count),
            OfVisits("high", "High-use readings", v => v.Count(x => Has(x, ReadingFlags.HighConsumption)), AnalyticsUnit.Count),
        ];

        var classes = new Parts<Row>("classification", now, b => scope.Of(b.ConsumerId).ByClassification, b => b.Use);
        List<AnalyticsColumn> series = [Volume("use", "Water billed"), Volume("average", "Average use per bill"), Number("read", "Read"), Number("unread", "Not read"), Rate("rate", "Of the meters visited"),
            .. Flags.Select(f => Number(f.Key, f.Label)), .. classes.Columns(AnalyticsUnit.Volume)];
        var points = period.Months.Select(month =>
        {
            var part = period.Of(month);
            var bills = now.Where(b => part.Covers(b.Date)).ToList();
            var of = seen.Where(v => v.First == month).ToList();
            var read = of.Count(v => !v.Unread);
            var values = Values(("use", bills.Sum(b => b.Use)), ("average", Average(bills.Select(b => b.Use))), ("read", read), ("unread", of.Count - read), ("rate", Percent(read, of.Count)));
            foreach (var f in Flags) values[f.Key] = of.Count(v => Has(v, f.Flag));
            classes.Fill(values, bills);
            return new AnalyticsPoint(AnalyticsPeriod.Label(month), values);
        }).ToList();

        AnalyticsColumn[] columns = [Volume("use", "Water billed"), Rate("share", "Share"), Volume("average", "Average per bill"), Number("bills", "Bills")];
        (string, decimal?)[] Sum(List<Row> b) => [("use", b.Sum(x => x.Use)), ("share", Percent(b.Sum(x => x.Use), total)), ("average", Average(b.Select(x => x.Use))), ("bills", b.Count)];
        var meters = await MetersAsync(token);
        return new AnalyticsResult(period.From, period.To, kpis, series, points,
        [
            By("classification", "By classification", columns, now, b => scope.Of(b.ConsumerId).ByClassification, Sum),
            By("zone", "By zone", columns, now, b => scope.Of(b.ConsumerId).ByZone, Sum),
            By("route", "By route", columns, now, b => scope.Of(b.ConsumerId).ByRoute, Sum),
            Listing("band", "Bills by water used", [Number("bills", "Bills"), Volume("use", "Water billed"), Rate("share", "Share of the water")], Bands.Select(b => (b.Key, b.Label)).ToList(), now, BandOf,
                b => [("bills", b.Count), ("use", b.Sum(x => x.Use)), ("share", Percent(b.Sum(x => x.Use), total))]),
            By("reader", "By meter reader", [Number("read", "Read"), Number("unread", "Not read"), Rate("rate", "Share read")], seen, v => (v.ReadBy, v.ReadBy),
                v => [("read", v.Count(x => !x.Unread)), ("unread", v.Count(x => x.Unread)), ("rate", Percent(v.Count(x => !x.Unread), v.Count))]),
            By("reason", "Why meters were not read", [Number("times", "Times")], seen.Where(v => v.Unread), v => (v.Reason.ToLowerInvariant(), v.Reason), v => [("times", v.Count)]),
            By("meter", "Meters, today", [Number("meters", "Meters")], meters, m => (m.State.ToString(), Words(m.State)), m => [("meters", m.Count)]),
            By("brand", "Installed meters by brand, today", [Number("meters", "Meters")], meters.Where(m => m.State == MeterStatus.Installed), m => (m.Brand, m.Brand), m => [("meters", m.Count)]),
            By("consumer", $"Used the most (top {Listed})", columns, now, b => scope.Of(b.ConsumerId).ByConsumer, Sum, Listed),
        ]);
    }

    public async Task<AnalyticsRecords> RecordsAsync(AnalyticsPeriod period, AnalyticsDrill drill, CancellationToken token)
    {
        if (drill.Figure is "meter" or "brand")
            return AnalyticsRecords.Of((await MetersAsync(token)).Where(m => drill.Figure == "meter" ? m.State.ToString() == drill.Key : m.State == MeterStatus.Installed && m.Brand == drill.Key)
                .Select(m => m.ConsumerId is { } c ? scope.Record("meter", m.Id, c, m.Number, null, Words(m.State), null, m.Brand) : new AnalyticsRecord("meter", m.Id, null, m.Number, null, m.Brand, Words(m.State), null, null)));

        var part = period.In(drill.Month);
        var flag = Flags.FirstOrDefault(f => f.Key == drill.Figure);
        if (flag.Key is not null || drill.Figure is "read" or "unread" or "rate" or "reader" or "reason")
        {
            Func<Visit, bool> visited = drill.Figure switch
            {
                "read" => v => !v.Unread,
                "unread" => v => v.Unread,
                "rate" => _ => true,
                "reader" => v => v.ReadBy == drill.Key,
                "reason" => v => v.Unread && v.Reason.ToLowerInvariant() == drill.Key,
                _ => v => Has(v, flag.Flag),
            };
            return AnalyticsRecords.Of((await VisitsAsync(part.From, part.To, token)).Where(visited)
                .Select(v => scope.Record("reading", v.Id, v.ConsumerId, v.First.ToString("MMM yyyy", System.Globalization.CultureInfo.InvariantCulture), v.ReadOn ?? v.First, v.Unread ? "Not read" : "Read", v.Unread ? null : v.Use, v.Unread ? v.Reason : null)), AnalyticsUnit.Volume);
        }
        var all = await BillsAsync(period.From, period.To, token);
        var classes = new Parts<Row>("classification", all, b => scope.Of(b.ConsumerId).ByClassification, b => b.Use);
        Func<Row, bool> of = drill.Figure switch
        {
            "use" => _ => true,
            "none" => b => b.Use == 0,
            "band" => b => BandOf(b) == drill.Key,
            "classification" => b => classes.Has(b, drill.Key),
            "zone" or "route" or "consumer" => b => scope.Of(b.ConsumerId).KeyIn(drill.Figure) == drill.Key,
            _ => throw NoSuchFigure(),
        };
        return AnalyticsRecords.Of(all.Where(b => part.Covers(b.Date) && of(b)).Select(b => scope.Record("bill", b.Id, b.ConsumerId, b.Number ?? "", b.Date, b.State.ToString(), b.Use)), AnalyticsUnit.Volume);
    }
}
