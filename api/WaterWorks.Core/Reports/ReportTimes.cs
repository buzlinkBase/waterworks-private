using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Reports;

/// <summary>When a scheduled report is sent, and which days it is about. All times here are local.</summary>
public static class ReportTimes
{
    private static bool On(ReportSchedule s, DateOnly day) => s.Frequency switch
    {
        ReportFrequency.Weekly => day.DayOfWeek == s.DayOfWeek,
        ReportFrequency.Monthly => day.Day == s.DayOfMonth,
        _ => true,
    };

    /// <summary>The first time after this one.</summary>
    public static DateTime Next(ReportSchedule s, DateTime after) => Find(s, DateOnly.FromDateTime(after), 1, at => at > after);

    /// <summary>The last time up to this one.</summary>
    public static DateTime Latest(ReportSchedule s, DateTime until) => Find(s, DateOnly.FromDateTime(until), -1, at => at <= until);

    private static DateTime Find(ReportSchedule s, DateOnly start, int step, Func<DateTime, bool> fits)
    {
        // A month and a day is the longest wait there is.
        for (var i = 0; i <= 32; i++)
        {
            var day = start.AddDays(i * step);
            var at = day.ToDateTime(new TimeOnly(s.Hour, 0));
            if (On(s, day) && fits(at)) return at;
        }
        throw new InvalidOperationException("This schedule has no day to run on.");
    }

    /// <summary>The whole days, week or month that ended before the day it is sent.</summary>
    public static (DateOnly From, DateOnly To) Covers(ReportFrequency frequency, DateOnly sentOn) => frequency switch
    {
        ReportFrequency.Weekly => (sentOn.AddDays(-7), sentOn.AddDays(-1)),
        ReportFrequency.Monthly => (new DateOnly(sentOn.Year, sentOn.Month, 1).AddMonths(-1), new DateOnly(sentOn.Year, sentOn.Month, 1).AddDays(-1)),
        _ => (sentOn.AddDays(-1), sentOn.AddDays(-1)),
    };
}
