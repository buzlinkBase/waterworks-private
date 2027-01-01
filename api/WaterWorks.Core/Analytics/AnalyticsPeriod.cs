using System.Globalization;
using WaterWorks.Core.Common;

namespace WaterWorks.Core.Analytics;

/// <summary>The days a page covers, both ends included.</summary>
public sealed record AnalyticsPeriod(DateOnly From, DateOnly To)
{
    /// <summary>A longer range is cut to its most recent months.</summary>
    public const int MaxMonths = 24;

    public static AnalyticsPeriod Of(AnalyticsQuery query, DateOnly today)
    {
        var to = query.To ?? today;
        var from = query.From ?? FirstOf(to).AddMonths(-11);
        if (from.Year < 2000 || to.Year > 2100) throw new RuleException("Choose dates from 2000 to 2100.");
        if (to < from) throw new RuleException("The end date can't be before the start date.");
        var earliest = FirstOf(to).AddMonths(1 - MaxMonths);
        return new AnalyticsPeriod(from < earliest ? earliest : from, to);
    }

    public IReadOnlyList<DateOnly> Months
    {
        get
        {
            var months = new List<DateOnly>();
            for (var month = FirstOf(From); month <= To; month = month.AddMonths(1)) months.Add(month);
            return months;
        }
    }

    /// <summary>
    /// The period just before. Whole months are compared with as many whole months, and months up to today with the same days of
    /// the earlier ones, because bills come once a month: counting back days would catch one bill run too many or too few.
    /// </summary>
    public AnalyticsPeriod Before(DateOnly today)
    {
        if (From.Day != 1) return new(From.AddDays(From.DayNumber - To.DayNumber - 1), From.AddDays(-1));
        var until = To > today && From <= today ? today : To;
        return new(From.AddMonths(-Months.Count), Back(until, Months.Count));
    }

    /// <summary>The same day so many months earlier. The last day of a month goes with the last day of the earlier one, whatever their lengths.</summary>
    public static DateOnly Back(DateOnly date, int months) =>
        date.AddDays(1).Day == 1 ? date.AddDays(1).AddMonths(-months).AddDays(-1) : date.AddMonths(-months);

    /// <summary>The same, stretched to whole months: a meter is read for a month, not for a day.</summary>
    public AnalyticsPeriod WholeMonths => new(FirstOf(From), FirstOf(To).AddMonths(1).AddDays(-1));

    public bool Covers(DateOnly date) => date >= From && date <= To;
    public bool Covers(DateOnly? date) => date is { } d && Covers(d);

    /// <summary>The part of it in one month (yyyy-MM), or all of it without one.</summary>
    public AnalyticsPeriod In(string? month)
    {
        if (string.IsNullOrEmpty(month)) return this;
        if (!DateOnly.TryParseExact(month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var first))
            throw new RuleException("Give the month as yyyy-MM.");
        return Of(first);
    }

    /// <summary>The part of it in the month that starts on <paramref name="first"/>.</summary>
    public AnalyticsPeriod Of(DateOnly first)
    {
        var last = first.AddMonths(1).AddDays(-1);
        return new AnalyticsPeriod(first > From ? first : From, last < To ? last : To);
    }

    /// <summary>Its days as stored times, a day wider each way: times are in UTC, so cut to the local day after loading.</summary>
    public (DateTime After, DateTime Before) Times => (From.AddDays(-1).ToDateTime(TimeOnly.MinValue), To.AddDays(2).ToDateTime(TimeOnly.MinValue));

    public static DateOnly FirstOf(DateOnly date) => new(date.Year, date.Month, 1);
    public static string Label(DateOnly date) => $"{date.Year:0000}-{date.Month:00}";
}

/// <summary>Small sums every area needs.</summary>
internal static class Figures
{
    /// <summary>One color each on a chart; the rest are "Others".</summary>
    public const int Charted = 5;
    public const int Listed = 100;
    public const string Other = "other";

    /// <summary>Part of a whole in percent, to one decimal. Null when there is no whole.</summary>
    public static decimal? Percent(decimal part, decimal whole) => whole <= 0 ? null : decimal.Round(part / whole * 100, 1);

    public static decimal? Average(IEnumerable<decimal> values, int decimals = 1)
    {
        var all = values.ToList();
        return all.Count == 0 ? null : decimal.Round(all.Average(), decimals);
    }

    /// <summary>The values that exist.</summary>
    public static Dictionary<string, decimal> Values(params (string Key, decimal? Value)[] values) =>
        values.Where(v => v.Value is not null).ToDictionary(v => v.Key, v => v.Value!.Value);

    public static AnalyticsColumn Money(string key, string label) => new(key, label, AnalyticsUnit.Currency);
    public static AnalyticsColumn Number(string key, string label) => new(key, label, AnalyticsUnit.Count);
    public static AnalyticsColumn Rate(string key, string label) => new(key, label, AnalyticsUnit.Percent);
    public static AnalyticsColumn Days(string key, string label) => new(key, label, AnalyticsUnit.Days);
    public static AnalyticsColumn Volume(string key, string label) => new(key, label, AnalyticsUnit.Volume);

    /// <summary>A breakdown: one row for each key, the highest first column first.</summary>
    public static AnalyticsBreakdown By<T>(string key, string title, AnalyticsColumn[] columns, IEnumerable<T> items, Func<T, (string Key, string Label)> of,
        Func<List<T>, (string, decimal?)[]> values, int? max = null)
    {
        var rows = items.GroupBy(i => of(i).Key).Select(g => { var all = g.ToList(); return new AnalyticsRow(g.Key, of(all[0]).Label, Values(values(all))); })
            .OrderByDescending(r => r.Values.GetValueOrDefault(columns[0].Key)).ThenBy(r => r.Label, StringComparer.OrdinalIgnoreCase);
        return new AnalyticsBreakdown(key, title, columns, (max is { } m ? rows.Take(m) : rows).ToList());
    }

    /// <summary>The same with a fixed set of rows, kept in their order even when empty.</summary>
    public static AnalyticsBreakdown Listing<T>(string key, string title, AnalyticsColumn[] columns, IReadOnlyList<(string Key, string Label)> rows, IEnumerable<T> items, Func<T, string> of,
        Func<List<T>, (string, decimal?)[]> values)
    {
        var by = items.ToLookup(of);
        return new AnalyticsBreakdown(key, title, columns, rows.Select(r => new AnalyticsRow(r.Key, r.Label, Values(values(by[r.Key].ToList())))).ToList());
    }

    /// <summary>"UnpaidBills" as "Unpaid bills".</summary>
    public static string Words(Enum value)
    {
        var text = value.ToString();
        return text[0] + string.Concat(text.Skip(1).Select(c => char.IsUpper(c) ? $" {char.ToLowerInvariant(c)}" : c.ToString()));
    }

    public static NotFoundException NoSuchFigure() => new("That figure");
}

/// <summary>A whole split into its largest parts by month, the rest added up as "Others". Its series are "{key}:{part}".</summary>
internal sealed class Parts<T>
{
    private readonly string key;
    private readonly Func<T, (string Key, string Label)> of;
    private readonly Func<T, decimal> amount;
    private readonly List<(string Key, string Label)> top;
    private readonly bool hasOther;

    /// <param name="all">Everything of the chosen period: a month's "Others" are those of the whole chart.</param>
    public Parts(string key, IEnumerable<T> all, Func<T, (string Key, string Label)> of, Func<T, decimal> amount)
    {
        (this.key, this.of, this.amount) = (key, of, amount);
        var ranked = all.GroupBy(i => of(i).Key).OrderByDescending(g => g.Sum(amount)).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => of(g.First())).ToList();
        // One part too many still fits in the place "Others" would take.
        hasOther = ranked.Count > Figures.Charted + 1;
        top = ranked.Take(hasOther ? Figures.Charted : Figures.Charted + 1).ToList();
    }

    public IEnumerable<AnalyticsColumn> Columns(AnalyticsUnit unit) =>
        top.Select(t => new AnalyticsColumn($"{key}:{t.Key}", t.Label, unit)).Concat(hasOther ? [new($"{key}:{Figures.Other}", "Others", unit)] : []);

    public void Fill(Dictionary<string, decimal> values, IReadOnlyCollection<T> month)
    {
        foreach (var t in top) values[$"{key}:{t.Key}"] = month.Where(i => of(i).Key == t.Key).Sum(amount);
        if (hasOther) values[$"{key}:{Figures.Other}"] = month.Where(IsOther).Sum(amount);
    }

    private bool IsOther(T item) => top.All(t => t.Key != of(item).Key);
    public bool Has(T item, string? part) => part == Figures.Other ? IsOther(item) : of(item).Key == part;
}
