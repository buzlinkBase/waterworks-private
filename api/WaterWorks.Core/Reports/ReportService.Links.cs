using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Reports;

/// <summary>What a figure or a name in a report opens: a record by its id, or the report that lists what the figure counts.</summary>
/// <param name="Kind">"consumer", "bill", "receipt" (the id is the payment's), "job", "request", "asset" or "report".</param>
public sealed record ReportLink(string Kind, Guid? Id = null, string? Report = null, ReportQuery? Query = null);

/// <summary>Where the cells of a report lead. A figure links to the report that shows what it is made of.</summary>
public sealed partial class ReportService
{
    /// <summary>Posted and released bills together, as the reports count them.</summary>
    private const string PostedBills = "Posted", DraftBills = "Draft";
    private const string Charged = "Charged", ExemptBills = "Exempt", NoCashier = "Not recorded";

    private static ReportLink ToConsumer(Guid id) => new("consumer", id);
    private static ReportLink ToBill(Guid id) => new("bill", id);
    private static ReportLink ToReceipt(Guid paymentId) => new("receipt", paymentId);
    private static ReportLink ToReport(string key, ReportQuery query) => new("report", Report: key, Query: query);

    /// <summary>The links of one row, by the position of the column.</summary>
    private static IReadOnlyDictionary<int, ReportLink> Opens(params (int Column, ReportLink? Link)[] cells) =>
        cells.Where(c => c.Link is not null).ToDictionary(c => c.Column, c => c.Link!);

    /// <summary>The ending of a subtitle that says what the report was narrowed to, so a printed copy says it too.</summary>
    private static string Only(params string?[] filters) => string.Concat(filters.Where(f => !string.IsNullOrEmpty(f)).Select(f => $" · {f}"));

    /// <summary>The consumers of the zone and route asked for, and the ending of the subtitle that names them.</summary>
    private async Task<(IQueryable<Consumer> Consumers, string Named)> InPlaceAsync(ReportQuery q, CancellationToken token)
    {
        var zone = q.ZoneId is { } zoneId ? await db.Zones.AsNoTracking().Where(z => z.Id == zoneId).Select(z => z.Name).FirstOrDefaultAsync(token) ?? throw new NotFoundException("The zone") : null;
        var route = q.RouteId is { } routeId ? await db.Routes.AsNoTracking().Where(r => r.Id == routeId).Select(r => r.Name).FirstOrDefaultAsync(token) ?? throw new NotFoundException("The route") : null;
        return (db.Consumers.AsNoTracking().Where(c => (q.ZoneId == null || c.Route.ZoneId == q.ZoneId) && (q.RouteId == null || c.RouteId == q.RouteId)), Only(zone, route));
    }

    private static string ReadingWord(ReadingStatus? state) => state switch
    {
        null => "Not read yet",
        ReadingStatus.Unread => "Could not read",
        _ => state.Value.ToString(),
    };
}
