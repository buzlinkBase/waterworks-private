using Onepunch.AuditEngine;

namespace WaterWorks.Domain.Entities;

public enum ReportFrequency
{
    /// <summary>Every day, about the day before.</summary>
    Daily = 0,
    /// <summary>Once a week, about the seven days before.</summary>
    Weekly = 1,
    /// <summary>Once a month, about the month before.</summary>
    Monthly = 2,
}

public enum ReportFormat
{
    Pdf = 0,
    Excel = 1,
    Csv = 2,
}

/// <summary>A report emailed by itself to members of the location.</summary>
[Audited]
public class ReportSchedule : BaseEntity
{
    public string ReportKey { get; set; } = string.Empty;
    public ReportFormat Format { get; set; }
    public ReportFrequency Frequency { get; set; }

    /// <summary>The day of a weekly report.</summary>
    public DayOfWeek? DayOfWeek { get; set; }
    /// <summary>The day of a monthly report, 1 to 28, so every month has it.</summary>
    public int? DayOfMonth { get; set; }
    /// <summary>The local hour it is sent, 0 to 23.</summary>
    public int Hour { get; set; }

    /// <summary>The user ids of who receives it, separated by commas. Whether each still may is asked every time it is sent.</summary>
    public string Recipients { get; set; } = string.Empty;

    /// <summary>The location's name as it was when saved: a job has no signed-in user to read it from.</summary>
    public string LocationName { get; set; } = string.Empty;
    public string CreatedBy { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;

    /// <summary>When it is next sent (UTC).</summary>
    [AuditIgnore]
    public DateTime DueAt { get; set; }
    /// <summary>Not before this (UTC): someone is sending it now, or the last try failed.</summary>
    [AuditIgnore]
    public DateTime? TryAfter { get; set; }
    [AuditIgnore]
    public DateTime? LastSentAt { get; set; }
    [AuditIgnore]
    public string? LastError { get; set; }
    /// <summary>Goes up with every save, so two servers never send the same one.</summary>
    [AuditIgnore]
    public int Version { get; set; }
}
