using System.Text.Json.Serialization;

namespace WaterWorks.Core.Analytics;

public enum AnalyticsArea
{
    Billing = 0,
    Collections = 1,
    Receivables = 2,
    Water = 3,
    Service = 4,
    Corrections = 5,
    Approvals = 6,
    Classifications = 7,
    Maintenance = 8,
}

/// <summary>How a figure is read and written.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<AnalyticsUnit>))]
public enum AnalyticsUnit
{
    Count = 0,
    Percent = 1,
    Days = 2,
    Currency = 3,

    /// <summary>Cubic metres of water.</summary>
    Volume = 4,
    Hours = 5,
}

/// <summary>What every page filters by. Both dates are included. Without them: the last 12 months, through today.</summary>
public sealed record AnalyticsQuery(DateOnly? From = null, DateOnly? To = null, Guid? ZoneId = null, Guid? ClassificationId = null);

/// <summary>Which figure to open: a headline or series key, or a breakdown's key with the key of one of its rows. <see cref="Month"/> (yyyy-MM) narrows it.</summary>
public sealed record AnalyticsDrill(string? Figure, string? Key = null, string? Month = null);

/// <param name="Value">Null when there is nothing to work it out from, such as a rate of no bills.</param>
/// <param name="Previous">The same figure for the equally long period just before. Null when there is none.</param>
/// <param name="IsNow">It is how things stand today, whatever period was chosen.</param>
public sealed record AnalyticsKpi(string Key, string Label, decimal? Value, decimal? Previous, AnalyticsUnit Unit, bool IsNow = false);

public sealed record AnalyticsColumn(string Key, string Label, AnalyticsUnit Unit);

/// <param name="Period">The month, as yyyy-MM.</param>
/// <param name="Values">Per series key. A key is left out where there is nothing to work it out from.</param>
public sealed record AnalyticsPoint(string Period, IReadOnlyDictionary<string, decimal> Values);

public sealed record AnalyticsRow(string Key, string Label, IReadOnlyDictionary<string, decimal> Values);

public sealed record AnalyticsBreakdown(string Key, string Title, IReadOnlyList<AnalyticsColumn> Columns, IReadOnlyList<AnalyticsRow> Rows);

public sealed record AnalyticsResult(DateOnly From, DateOnly To, IReadOnlyList<AnalyticsKpi> Kpis, IReadOnlyList<AnalyticsColumn> SeriesDefinitions,
    IReadOnlyList<AnalyticsPoint> Series, IReadOnlyList<AnalyticsBreakdown> Breakdowns);

/// <summary>One bill, payment, order or consumer behind a figure.</summary>
/// <param name="ConsumerId">Whose page it opens. Null when it is about no consumer yet.</param>
/// <param name="Amount">What it adds to the figure. Null when the figure is not a sum.</param>
public sealed record AnalyticsRecord(string Kind, Guid Id, Guid? ConsumerId, string Number, DateOnly? Date, string Description, string? State, decimal? Amount, string? Note);

/// <param name="Records">At most <see cref="Max"/> of them. <paramref name="Total"/> and <paramref name="TotalAmount"/> count them all.</param>
/// <param name="Unit">What the amounts are.</param>
public sealed record AnalyticsRecords(IReadOnlyList<AnalyticsRecord> Records, int Total, decimal? TotalAmount, AnalyticsUnit Unit)
{
    public const int Max = 500;

    /// <summary>The newest first, and the largest first among undated ones.</summary>
    public static AnalyticsRecords Of(IEnumerable<AnalyticsRecord> records, AnalyticsUnit unit = AnalyticsUnit.Currency)
    {
        var all = records.OrderByDescending(r => r.Date).ThenByDescending(r => r.Amount).ThenBy(r => r.Number, StringComparer.Ordinal).ToList();
        return new AnalyticsRecords(all.Take(Max).ToList(), all.Count, all.Any(r => r.Amount is not null) ? all.Sum(r => r.Amount ?? 0) : null, unit);
    }
}
