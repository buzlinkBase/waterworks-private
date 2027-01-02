namespace WaterWorks.Domain.Entities;

public enum NotificationKind
{
    Approval = 0,
    Job = 1,
    Interruption = 2,
}

/// <summary>Something a member of the location should know, kept until they have seen it: the bell in the header.</summary>
public class UserNotification : BaseEntity
{
    public Guid UserId { get; set; }
    public NotificationKind Kind { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Body { get; set; }

    /// <summary>The page it is about.</summary>
    public string Path { get; set; } = string.Empty;

    /// <summary>How many of the same came at once, such as orders listed together. They show as one.</summary>
    public int Count { get; set; } = 1;
    public DateTime SentAt { get; set; }
    public DateTime? ReadAt { get; set; }
}
