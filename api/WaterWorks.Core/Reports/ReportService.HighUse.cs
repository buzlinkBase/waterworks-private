using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Readings;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Reports;

public sealed partial class ReportService
{
    /// <summary>This many high readings in a row look like a leak, not a busy month.</summary>
    private const int LeakAfter = 2;
    /// <summary>How far back usual use is looked for. Someone high for longer than this simply uses more now.</summary>
    private const int UsualWithin = 24;

    /// <summary>
    /// Who used far more than usual in a month, and for how many readings in a row. The flag on a reading compares with the last
    /// readings whatever they were, so a leak raises its own average and the second month passes; here the high ones are left out
    /// of the usual use. A reading after missed months is spread over the months it covers.
    /// </summary>
    private async Task<ReportResult> HighUseAsync(ReportQuery q, CancellationToken token)
    {
        var period = await PeriodAsync(q, token);
        var (wanted, place) = await InPlaceAsync(q, token);
        var factor = await ReadingSettings.ReadAsync(db, ReadingSettings.HighFactor, ReadingSettings.HighFactorDefault, token);
        var least = await ReadingSettings.ReadAsync(db, ReadingSettings.HighMinVolume, ReadingSettings.HighMinVolumeDefault, token);
        var month = period.Year * 12 + period.Month;

        var counted = db.Readings.AsNoTracking().Where(r => r.ReadingState == ReadingStatus.Entered || r.ReadingState == ReadingStatus.Approved);
        var current = counted.Where(r => r.BillingPeriodId == period.Id && r.Consumption != null && (r.Consumption >= least || (r.Flags & ReadingFlags.HighConsumption) != 0)
            && wanted.Any(c => c.Id == r.ConsumerId));
        var people = await current.Select(r => new
        {
            Id = r.ConsumerId, r.Consumer.AccountNo, r.Consumer.Name, r.Consumer.Address, r.Consumer.ContactNo, Zone = r.Consumer.Route.Zone.Name, Route = r.Consumer.Route.Name,
            MeterNo = r.MeterAssignment == null ? null : r.MeterAssignment.Meter.MeterNo, r.ReadingState,
        }).ToListAsync(token);
        var history = (await counted.Where(r => current.Any(n => n.ConsumerId == r.ConsumerId)
                && r.BillingPeriod.Year * 12 + r.BillingPeriod.Month <= month && r.BillingPeriod.Year * 12 + r.BillingPeriod.Month >= month - UsualWithin)
            .Select(r => new { r.ConsumerId, Order = r.BillingPeriod.Year * 12 + r.BillingPeriod.Month, r.Consumption, r.Flags }).ToListAsync(token)).ToLookup(r => r.ConsumerId);
        var cuts = (await db.DisconnectionOrders.AsNoTracking().Where(o => o.DisconnectedOn != null && current.Any(n => n.ConsumerId == o.ConsumerId))
            .Select(o => new { o.ConsumerId, From = o.DisconnectedOn!.Value, To = o.ReconnectedOn }).ToListAsync(token)).ToLookup(o => o.ConsumerId);

        var rows = new List<(int InARow, decimal Extra, Guid Id, IReadOnlyList<object?> Row)>();
        foreach (var p in people)
        {
            // A month without water adds nothing to the next reading, so it is not one of the months that reading covers.
            bool Off(int m) => cuts[p.Id].Any(c => c.From.Year * 12 + c.From.Month <= m && (c.To is not { } to || to.Year * 12 + to.Month >= m));
            var normal = new List<decimal>();
            int inARow = 0, covers = 1;
            int? last = null;
            decimal? usual = null;
            decimal use = 0m, each = 0m;
            foreach (var r in history[p.Id].OrderBy(r => r.Order))
            {
                covers = last is { } l ? 1 + Enumerable.Range(l + 1, r.Order - l - 1).Count(m => !Off(m)) : 1;
                last = r.Order;
                if (r.Consumption is not { } volume) continue;
                (use, each) = (volume, volume / covers);
                usual = normal.Count == 0 ? null : normal.TakeLast(ReadingSettings.AverageOf).Average();
                // What the readings page flagged is listed here too, unless the months it covers explain it.
                var high = (usual is > 0 && each >= least && each > usual * factor) || (covers == 1 && r.Flags.HasFlag(ReadingFlags.HighConsumption));
                if (high) inARow++;
                else { inARow = 0; normal.Add(each); }
            }
            if (inARow == 0) continue;
            rows.Add((inARow, each - (usual ?? 0m), p.Id, [p.AccountNo, p.Name, p.Address ?? "", p.ContactNo ?? "", p.Zone, p.Route, p.MeterNo ?? "", p.ReadingState.ToString(),
                usual is { } u ? Math.Round(u, 1) : null, use, covers, usual is > 0 ? Math.Round((each / usual.Value - 1) * 100m) : null, inARow, inARow >= LeakAfter ? "Possible leak" : "High use"]));
        }
        rows = rows.OrderByDescending(r => r.InARow).ThenByDescending(r => r.Extra).ToList();
        var leaks = rows.Count(r => r.InARow >= LeakAfter);
        return new ReportResult("high-use", "High use and possible leaks", $"{period.Name} · {rows.Count} consumer{(rows.Count == 1 ? "" : "s")}, {leaks} possible leak{(leaks == 1 ? "" : "s")}{place}",
            ["Account no.", "Consumer", "Address", "Contact no.", "Zone", "Route", "Meter no.", "Reading", "Usual use (m³)", "Use (m³)", "Months covered", "Increase (%)", "High in a row", "Check"], rows.Select(r => r.Row).ToList(), null)
        { Links = rows.Select(r => Opens((0, ToConsumer(r.Id)), (1, ToConsumer(r.Id)))).ToList() };
    }
}
