using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Analytics;

/// <summary>The bills that fell due in a month, and how many of them were fully paid by their due date. Percent is null when none fell due.</summary>
public sealed record OnTimePoint(string Month, int Due, int OnTime, decimal? Percent);

/// <param name="Percent">Of the meters visited, those that could be read. Null when none was visited.</param>
public sealed record ReadingPoint(string Month, int Read, int Unread, decimal? Percent);

public sealed record ServicePoint(string Month, int NewConnections, int Disconnected, int Reconnected);

public sealed record CountItem(string Name, int Count);

/// <summary>One zone, with the consumers who are in it now: what they were billed, paid and used in the months, and what they owe today.</summary>
public sealed record ZoneItem(Guid ZoneId, string Zone, string Barangay, int Active, decimal Billed, decimal Collected, decimal? Efficiency, decimal Consumption, decimal Owed);

public sealed record AnalyticsDetailsDto(
    IReadOnlyList<OnTimePoint> OnTime, int BillsDue, int BillsOnTime, decimal? OnTimePercent,
    IReadOnlyList<BucketItem> Makeup, decimal DiscountsGiven,
    IReadOnlyList<ZoneItem> Zones,
    IReadOnlyList<BucketItem> ArrearsByRoute,
    IReadOnlyList<CountItem> UseBands,
    IReadOnlyList<ReadingPoint> Readings, IReadOnlyList<CountItem> UnreadReasons, IReadOnlyList<CountItem> ReadingFlags,
    IReadOnlyList<ServicePoint> Service);

public sealed partial class AnalyticsService
{
    private static readonly (string Label, decimal UpTo)[] Bands =
        [("None", 0m), ("Up to 10 m³", 10m), ("10–20 m³", 20m), ("20–30 m³", 30m), ("30–50 m³", 50m), ("Over 50 m³", decimal.MaxValue)];

    private static decimal? Percent(int part, int whole) => whole == 0 ? null : Math.Round(100m * part / whole, 1);

    public async Task<AnalyticsDetailsDto> DetailsAsync(DateOnly? from, DateOnly? to, CancellationToken token)
    {
        var today = LocalClock.Today(clock);
        var (start, end) = Range(from, to, today);
        var months = new List<DateOnly>();
        for (var m = start; m <= end; m = m.AddMonths(1)) months.Add(m);
        static bool In(DateOnly date, DateOnly month) => date.Year == month.Year && date.Month == month.Month;

        var bills = await db.Bills.AsNoTracking().Where(b => b.BillState != BillStatus.Draft && b.BillDate >= start && b.BillDate <= end)
            .Select(b => new { b.ConsumerId, b.CurrentCharges, b.Consumption, Metered = b.ReadingId != null }).ToListAsync(token);
        var lines = await db.BillLines.AsNoTracking().Where(l => l.Kind != BillLineKind.PreviousBalance && l.Bill.BillState != BillStatus.Draft && l.Bill.BillDate >= start && l.Bill.BillDate <= end)
            .GroupBy(l => l.Kind).Select(g => new { g.Key, Amount = g.Sum(l => l.Amount) }).ToListAsync(token);
        decimal Line(BillLineKind kind) => lines.Where(l => l.Key == kind).Sum(l => l.Amount);
        var makeup = new[] { ("Water", BillLineKind.Water), ("Surcharges and E-VAT", BillLineKind.Surcharge), ("Penalties", BillLineKind.Penalty), ("Installments", BillLineKind.ConsumerCharge) }
            .Select(k => new BucketItem(k.Item1, Line(k.Item2))).Where(i => i.Amount != 0).OrderByDescending(i => i.Amount).ToList();

        var paid = await db.Payments.AsNoTracking().Where(p => p.PaymentState == PaymentStatus.Posted && p.TransactionDate >= start && p.TransactionDate <= end)
            .Select(p => new { p.ConsumerId, p.Amount }).ToListAsync(token);
        var owed = (await aging.GetAsync(today, token)).Rows;
        var people = await db.Consumers.AsNoTracking()
            .Select(c => new { c.Id, c.ConsumerState, c.RouteId, Route = c.Route.Name, c.Route.ZoneId, Zone = c.Route.Zone.Name, Barangay = c.Route.Zone.Barangay.Name }).ToListAsync(token);
        var (billedBy, paidBy, owedBy) = (bills.ToLookup(b => b.ConsumerId), paid.ToLookup(p => p.ConsumerId), owed.ToDictionary(r => r.ConsumerId, r => r.Total));

        // By id: two barangays may each have a "Zone 1".
        var zones = people.GroupBy(p => (p.ZoneId, p.Zone, p.Barangay)).Select(g =>
        {
            var (billed, collected) = (g.Sum(p => billedBy[p.Id].Sum(b => b.CurrentCharges)), g.Sum(p => paidBy[p.Id].Sum(x => x.Amount)));
            return new ZoneItem(g.Key.ZoneId, g.Key.Zone, g.Key.Barangay, g.Count(p => p.ConsumerState == ConsumerStatus.Active), billed, collected, Efficiency(billed, collected),
                g.Sum(p => billedBy[p.Id].Sum(b => b.Consumption)), g.Sum(p => owedBy.GetValueOrDefault(p.Id)));
        }).OrderBy(z => z.Barangay).ThenBy(z => z.Zone).ToList();
        var routes = people.GroupBy(p => (p.RouteId, p.Route, p.Zone)).Select(g => (g.Key, Owed: g.Sum(p => owedBy.GetValueOrDefault(p.Id)))).Where(r => r.Owed > 0).OrderByDescending(r => r.Owed).ToList();
        var sameName = routes.GroupBy(r => r.Key.Route).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();

        var metered = bills.Where(b => b.Metered).ToList();
        var bands = Bands.Select((band, i) => new CountItem(band.Label, metered.Count(b => b.Consumption <= band.UpTo && (i == 0 || b.Consumption > Bands[i - 1].UpTo)))).ToList();

        var (firstMonth, lastMonth) = (start.Year * 12 + start.Month, end.Year * 12 + end.Month);
        var readings = (await db.Readings.AsNoTracking().Where(r => r.ReadingState != ReadingStatus.Rejected
                && r.BillingPeriod.Year * 12 + r.BillingPeriod.Month >= firstMonth && r.BillingPeriod.Year * 12 + r.BillingPeriod.Month <= lastMonth)
            .GroupBy(r => new { r.BillingPeriod.Year, r.BillingPeriod.Month, Unread = r.ReadingState == ReadingStatus.Unread, r.Flags, r.UnreadReason })
            .Select(g => new { g.Key.Year, g.Key.Month, g.Key.Unread, g.Key.Flags, g.Key.UnreadReason, N = g.Count() }).ToListAsync(token));
        var readingPoints = months.Select(m =>
        {
            var of = readings.Where(r => r.Year == m.Year && r.Month == m.Month).ToList();
            var (read, unread) = (of.Where(r => !r.Unread).Sum(r => r.N), of.Where(r => r.Unread).Sum(r => r.N));
            return new ReadingPoint(m.ToString("yyyy-MM"), read, unread, Percent(read, read + unread));
        }).ToList();
        int Flagged(ReadingFlags flag) => readings.Where(r => !r.Unread && r.Flags.HasFlag(flag)).Sum(r => r.N);

        // Orders made for consumers cut before Water Works were not cut here.
        var orders = await db.DisconnectionOrders.AsNoTracking().Where(o => (o.DisconnectedOn >= start && o.DisconnectedOn <= end) || (o.ReconnectedOn >= start && o.ReconnectedOn <= end))
            .Select(o => new { o.ReasonKind, o.DisconnectedOn, o.ReconnectedOn }).ToListAsync(token);
        var connected = (await db.ServiceApplications.AsNoTracking().Where(a => a.ApplicationState == ApplicationStatus.Completed && a.CompletedAt != null)
            .Select(a => a.CompletedAt!.Value).ToListAsync(token)).Select(LocalClock.DateOf).Where(d => d >= start && d <= end).ToList();
        var service = months.Select(m => new ServicePoint(m.ToString("yyyy-MM"), connected.Count(d => In(d, m)),
            orders.Count(o => o.ReasonKind != DisconnectionReason.AlreadyDisconnected && o.DisconnectedOn is { } d && d <= end && In(d, m)),
            orders.Count(o => o.ReconnectedOn is { } d && d <= end && In(d, m)))).ToList();

        var due = await PaidOnTimeAsync(start, end, today, token);
        var onTime = months.Select(m =>
        {
            var of = due.Where(d => In(d.Due, m)).ToList();
            return new OnTimePoint(m.ToString("yyyy-MM"), of.Count, of.Count(d => d.Paid), Percent(of.Count(d => d.Paid), of.Count));
        }).ToList();

        return new AnalyticsDetailsDto(onTime, due.Count, due.Count(d => d.Paid), Percent(due.Count(d => d.Paid), due.Count),
            makeup, -Line(BillLineKind.Discount), zones,
            routes.Select(r => new BucketItem(sameName.Contains(r.Key.Route) ? $"{r.Key.Route} ({r.Key.Zone})" : r.Key.Route, r.Owed)).ToList(),
            bands, readingPoints,
            readings.Where(r => r.Unread).GroupBy(r => Text.Clean(r.UnreadReason) ?? "No reason given", StringComparer.OrdinalIgnoreCase).Select(g => new CountItem(g.Key, g.Sum(r => r.N))).OrderByDescending(r => r.Count).ToList(),
            new[] { new CountItem("High use", Flagged(ReadingFlags.HighConsumption)), new CountItem("No use", Flagged(ReadingFlags.Zero)), new CountItem("Below the last one", Flagged(ReadingFlags.BelowPrevious)) }.Where(f => f.Count > 0).ToList(),
            service);
    }

    /// <summary>
    /// Each bill whose due date has passed, and whether it was fully paid by then. It asks the ledger as it stood on the due
    /// date, with the cashier's oldest-first rule, so a payment that only covered older debts does not count for the bill.
    /// </summary>
    private async Task<List<(DateOnly Due, bool Paid)>> PaidOnTimeAsync(DateOnly start, DateOnly end, DateOnly today, CancellationToken token)
    {
        var bills = await db.Bills.AsNoTracking().Where(b => b.BillState != BillStatus.Draft && b.BillNumber != null && b.DueDate >= start && b.DueDate <= end && b.DueDate < today)
            .Select(b => new { b.ConsumerId, b.BillNumber, b.DueDate }).ToListAsync(token);
        if (bills.Count == 0) return [];
        var last = bills.Max(b => b.DueDate);
        var entries = await db.LedgerEntries.AsNoTracking().Where(l => l.EntryDate <= last || l.ReversesEntryId != null)
            .Select(l => new { l.ConsumerId, Row = new LedgerRow(l.Id, l.EntryDate, l.CreatedAt, l.Kind, l.Description, l.Reference, l.Debit, l.Credit, l.ReversesEntryId) }).ToListAsync(token);
        // A payment reversed later never really paid, so both sides go before looking at any date.
        var reversed = entries.Where(e => e.Row.ReversesEntryId != null).Select(e => e.Row.ReversesEntryId!.Value).ToHashSet();
        var ledgers = entries.Where(e => e.Row.ReversesEntryId == null && !reversed.Contains(e.Row.Id)).ToLookup(e => e.ConsumerId, e => e.Row);

        var result = new List<(DateOnly, bool)>(bills.Count);
        foreach (var consumer in bills.GroupBy(b => b.ConsumerId))
        {
            var ledger = ledgers[consumer.Key].ToList();
            foreach (var bill in consumer)
                result.Add((bill.DueDate, Receivables.Compute(consumer.Key, ledger.Where(l => l.EntryDate <= bill.DueDate).ToList())
                    .OpenItems.All(i => i.Reference != bill.BillNumber)));
        }
        return result;
    }
}
