using Microsoft.EntityFrameworkCore;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Reports;

/// <summary>Reports that compare the water produced with the water billed, and the monthly figures a regulator asks for.</summary>
public sealed partial class ReportService
{
    private static decimal? Percent(decimal part, decimal whole) => whole <= 0 ? null : Math.Round(100m * part / whole, 1);

    // ── Water balance ──────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Water in, water billed and the difference, by zone. Only zones with their own meter or source can be measured by themselves; the
    /// others share one line, with what is left of the production. So the lines always add up to what the sources produced.
    /// The water the crews estimate leaks lost is part of what was not billed: it explains some of the loss and adds nothing to it. A leak
    /// counts in the month its repair was finished, which is when the estimate is given.
    /// </summary>
    private async Task<ReportResult> WaterBalanceAsync(ReportQuery q, CancellationToken token)
    {
        var period = await PeriodAsync(q, token);
        var logs = await db.ProductionLogs.AsNoTracking().Where(l => l.BillingPeriodId == period.Id)
            .Select(l => new { l.WaterSourceId, l.Volume, l.WaterSource.Kind, l.WaterSource.ZoneId }).ToListAsync(token);
        var recorded = logs.Select(l => l.WaterSourceId).ToHashSet();
        var missing = (await db.WaterSources.AsNoTracking().Where(s => s.IsActive).Select(s => new { s.Id, s.Name }).ToListAsync(token)).Where(s => !recorded.Contains(s.Id)).Select(s => s.Name).Order().ToList();
        var zones = await db.Zones.AsNoTracking().Select(z => new { z.Id, z.Name, Barangay = z.Barangay.Name, z.SortOrder }).ToListAsync(token);
        var bills = await db.Bills.AsNoTracking().Where(b => b.BillingPeriodId == period.Id && b.BillState != BillStatus.Draft)
            .Select(b => new { b.BarangayName, b.ZoneName, Now = b.Consumer.Route.ZoneId, b.Consumption, Metered = b.MeterNo != null }).ToListAsync(token);

        // A bill keeps the names it was made with. Where the zone was renamed since, the consumer's zone now is the best there is.
        var byName = zones.GroupBy(z => (z.Barangay, z.Name)).ToDictionary(g => g.Key, g => g.First().Id);
        var billed = bills.ToLookup(b => byName.TryGetValue((b.BarangayName, b.ZoneName), out var id) ? id : b.Now);
        var into = logs.Where(l => l.ZoneId != null).GroupBy(l => l.ZoneId!.Value).ToDictionary(g => g.Key, g => g.Sum(l => l.Volume));
        var produced = logs.Where(l => l.Kind == WaterSourceKind.Source).Sum(l => l.Volume);

        var first = new DateOnly(period.Year, period.Month, 1);
        var last = first.AddMonths(1).AddDays(-1);
        var (start, end) = Utc(first, last);
        var leaks = await db.JobOrders.AsNoTracking().Where(j => j.ProblemType.IsLeak && j.DoneAt >= start && j.DoneAt < end).Select(j => new { j.ZoneId, j.WaterLost }).ToListAsync(token);
        var lost = leaks.Where(j => j.ZoneId != null).GroupBy(j => j.ZoneId!.Value).ToDictionary(g => g.Key, g => g.Sum(j => j.WaterLost ?? 0m));
        var allLost = leaks.Sum(j => j.WaterLost ?? 0m);

        var rows = new List<IReadOnlyList<object?>>();
        var links = new List<IReadOnlyDictionary<int, ReportLink>>();
        void Link(ReportQuery? query, ReportQuery? repairs)
        {
            var to = query is null ? null : ToReport("proof-list", query);
            links.Add(Opens((3, to), (6, repairs is null ? null : ToReport("job-register", repairs with { From = first, To = last, ProblemType = AnyLeak, Status = Finished })), (8, to)));
        }
        // With nothing recorded there is nothing to compare: a blank, not a loss.
        decimal? In(decimal water) => logs.Count == 0 ? null : water;
        void Add(string barangay, string zone, decimal water, decimal leaked, IReadOnlyList<(decimal Used, bool Metered)> of)
        {
            var used = of.Sum(b => b.Used);
            rows.Add([barangay, zone, In(water), used, In(water) - used, Percent(water - used, water), leaked, In(water) - used - leaked, of.Count, of.Count(b => !b.Metered)]);
        }
        foreach (var z in zones.Where(z => into.ContainsKey(z.Id)).OrderBy(z => z.Barangay).ThenBy(z => z.SortOrder).ThenBy(z => z.Name))
        {
            Add(z.Barangay, z.Name, into[z.Id], lost.GetValueOrDefault(z.Id), billed[z.Id].Select(b => (b.Consumption, b.Metered)).ToList());
            // Bills from before the zone was renamed carry the old name, and the proof list would leave them out.
            var sameName = billed[z.Id].All(b => b.BarangayName == z.Barangay && b.ZoneName == z.Name);
            Link(sameName ? new ReportQuery(period.Id, Barangay: z.Barangay, Zone: z.Name, Status: PostedBills) : null, new ReportQuery(Barangay: z.Barangay, Zone: z.Name));
        }
        var rest = billed.Where(g => !into.ContainsKey(g.Key)).SelectMany(g => g).Select(b => (b.Consumption, b.Metered)).ToList();
        var left = produced - into.Values.Sum();
        var restLost = allLost - lost.Where(l => into.ContainsKey(l.Key)).Sum(l => l.Value);
        if (rest.Count > 0 || left != 0 || restLost != 0 || rows.Count == 0)
        {
            Add("", into.Count == 0 ? "All zones" : "Zones without a meter, and the mains", left, restLost, rest);
            Link(into.Count == 0 ? new ReportQuery(period.Id, Status: PostedBills) : null, into.Count == 0 ? new ReportQuery() : null);
        }

        var note = logs.Count == 0 ? " · no water produced is recorded for this month yet" : missing.Count == 0 ? "" : $" · not recorded yet: {string.Join(", ", missing)}";
        var guesses = leaks.Count(j => j.WaterLost is null);
        var unknown = guesses == 0 ? "" : $" · {Counted(guesses, "leak")} repaired without an estimate of the water lost";
        var total = bills.Sum(b => b.Consumption);
        return new ReportResult("water-balance", "Water balance", $"{period.Name} · posted and released bills{unknown}{note}",
            ["Barangay", "Zone", "Water in (m³)", "Billed (m³)", "Not billed (m³)", "Not billed %", "Lost in repaired leaks (m³)", "Not explained (m³)", "Bills", "Bills without a meter"], rows,
            ["Total", "", In(produced), total, In(produced) - total, Percent(produced - total, produced), allLost, In(produced) - total - allLost, bills.Count, bills.Count(b => !b.Metered)]) { Links = links };
    }

    // ── Regulator figures ──────────────────────────────────────────────────────────────────────────

    /// <summary>The figures of one span of months. Bills count by their billing month, everything else by the day it happened.</summary>
    private sealed record Operations(int New, int Disconnected, int Reconnected, int Closed, decimal? Produced, decimal Billed, int Bills,
        decimal Water, decimal Surcharges, decimal Discounts, decimal Penalties, decimal Others, decimal Charges, decimal Collected, decimal Owed, decimal Advance, IReadOnlyDictionary<string, int> Classes);

    private async Task<Operations> OperationsAsync(int year, int fromMonth, int toMonth, CancellationToken token)
    {
        var (from, to) = (new DateOnly(year, fromMonth, 1), new DateOnly(year, toMonth, 1).AddMonths(1).AddDays(-1));
        var bills = db.Bills.AsNoTracking().Where(b => b.BillState != BillStatus.Draft && b.BillingPeriod.Year == year && b.BillingPeriod.Month >= fromMonth && b.BillingPeriod.Month <= toMonth);
        var heads = await bills.Select(b => new { b.Classification, b.Consumption, b.CurrentCharges }).ToListAsync(token);
        var lines = await db.BillLines.AsNoTracking().Where(l => bills.Any(b => b.Id == l.BillId)).GroupBy(l => l.Kind).Select(g => new { g.Key, Amount = g.Sum(l => l.Amount) }).ToDictionaryAsync(g => g.Key, g => g.Amount, token);
        decimal Of(BillLineKind k) => lines.GetValueOrDefault(k);
        var produced = await db.ProductionLogs.AsNoTracking().Where(l => l.WaterSource.Kind == WaterSourceKind.Source && l.BillingPeriod.Year == year && l.BillingPeriod.Month >= fromMonth && l.BillingPeriod.Month <= toMonth)
            .Select(l => l.Volume).ToListAsync(token);
        var balances = await db.LedgerEntries.AsNoTracking().Where(l => l.EntryDate <= to).GroupBy(l => l.ConsumerId).Select(g => g.Sum(l => l.Debit) - g.Sum(l => l.Credit)).ToListAsync(token);
        return new Operations(
            await db.ServiceApplications.CountAsync(a => a.CompletedAt != null && a.InstalledOn >= from && a.InstalledOn <= to, token),
            await db.DisconnectionOrders.CountAsync(o => o.DisconnectedOn >= from && o.DisconnectedOn <= to, token),
            await db.DisconnectionOrders.CountAsync(o => o.ReconnectedOn >= from && o.ReconnectedOn <= to, token),
            await db.AccountClosures.CountAsync(c => c.ClosedOn >= from && c.ClosedOn <= to, token),
            produced.Count == 0 ? null : produced.Sum(), heads.Sum(b => b.Consumption), heads.Count,
            Of(BillLineKind.Water), Of(BillLineKind.Surcharge), -Of(BillLineKind.Discount) - Of(BillLineKind.EarlyPayment), Of(BillLineKind.Penalty), Of(BillLineKind.ConsumerCharge), heads.Sum(b => b.CurrentCharges),
            (await db.Payments.AsNoTracking().Where(p => p.PaymentState == PaymentStatus.Posted && p.TransactionDate >= from && p.TransactionDate <= to).Select(p => p.Amount).ToListAsync(token)).Sum(),
            balances.Where(b => b > 0).Sum(), -balances.Where(b => b < 0).Sum(), heads.GroupBy(b => b.Classification).ToDictionary(g => g.Key, g => g.Count()));
    }

    /// <summary>
    /// The monthly figures water regulators commonly ask for, beside the year so far, to copy into the regulator's own form. It is not
    /// an official form: none has been confirmed for this product.
    /// </summary>
    private async Task<ReportResult> RegulatorFiguresAsync(ReportQuery q, CancellationToken token)
    {
        var period = await PeriodAsync(q, token);
        var month = await OperationsAsync(period.Year, period.Month, period.Month, token);
        var year = period.Month == 1 ? month : await OperationsAsync(period.Year, 1, period.Month, token);

        var rows = new List<IReadOnlyList<object?>>();
        var links = new List<IReadOnlyDictionary<int, ReportLink>>();
        void Add(string section, string figure, string unit, Func<Operations, object?> of, bool monthOnly = false, ReportLink? source = null, ReportLink? yearSource = null)
        {
            rows.Add([section, figure, unit, of(month), monthOnly ? null : of(year)]);
            links.Add(Opens((3, source), (4, yearSource)));
        }
        var (first, last) = (new DateOnly(period.Year, period.Month, 1), new DateOnly(period.Year, period.Month, 1).AddMonths(1).AddDays(-1));
        ReportLink Bills(string? classification = null) => ToReport("proof-list", new ReportQuery(period.Id, Classification: classification, Status: PostedBills));
        ReportLink Payments(DateOnly from) => ToReport("payments", new ReportQuery(From: from, To: last, Status: nameof(PaymentStatus.Posted)));
        var byClass = ToReport("revenue-by-class", new ReportQuery(period.Id));
        var balance = ToReport("water-balance", new ReportQuery(period.Id));
        var endings = ToReport("ending-balances", new ReportQuery(From: first, To: last));
        Add("Connections", "Connections billed", "count", o => o.Bills, monthOnly: true, source: Bills());
        foreach (var name in month.Classes.Keys.Order()) Add("Connections", $"Connections billed: {name}", "count", o => o.Classes.GetValueOrDefault(name), monthOnly: true, source: Bills(name));
        Add("Connections", "New connections", "count", o => o.New);
        Add("Connections", "Disconnections", "count", o => o.Disconnected);
        Add("Connections", "Reconnections", "count", o => o.Reconnected);
        Add("Connections", "Accounts closed", "count", o => o.Closed);
        Add("Water", "Water produced", "m³", o => o.Produced, source: balance);
        Add("Water", "Water billed", "m³", o => o.Billed, source: byClass);
        Add("Water", "Non-revenue water", "m³", o => o.Produced - o.Billed, source: balance);
        Add("Water", "Non-revenue water", "% of produced", o => o.Produced is { } p ? Percent(p - o.Billed, p) : null, source: balance);
        Add("Water", "Average use per bill", "m³", o => o.Bills == 0 ? null : Math.Round(o.Billed / o.Bills, 2));
        Add("Billing", "Water charges", "PHP", o => o.Water, source: byClass);
        Add("Billing", "Surcharges and taxes", "PHP", o => o.Surcharges, source: byClass);
        Add("Billing", "Add-on charges", "PHP", o => o.Others, source: Bills());
        Add("Billing", "Penalties", "PHP", o => o.Penalties, source: byClass);
        Add("Billing", "Discounts and incentives on bills", "PHP", o => o.Discounts, source: byClass);
        Add("Billing", "Total billed", "PHP", o => o.Charges, source: byClass);
        Add("Billing", "Average water charge", "PHP per m³", o => o.Billed <= 0 ? null : Math.Round(o.Water / o.Billed, 2));
        Add("Collections", "Total collected", "PHP", o => o.Collected, source: Payments(first), yearSource: Payments(new DateOnly(period.Year, 1, 1)));
        Add("Collections", "Collected against billed", "%", o => Percent(o.Collected, o.Charges));
        Add("Receivables", "Owed by consumers at the end of the month", "PHP", o => o.Owed, monthOnly: true, source: endings);
        Add("Receivables", "Held in advance at the end of the month", "PHP", o => o.Advance, monthOnly: true, source: endings);
        return new ReportResult("regulator-figures", "Figures for regulators", $"{period.Name} · not an official form",
            ["Section", "Figure", "Unit", "This month", "Year to date"], rows, null) { Links = links };
    }
}
