using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Approvals;

/// <summary>What the engine needs to know about each kind of request.</summary>
public sealed record ApprovalTypeInfo(ApprovalType Type, string Label, string Feature, string Path, bool HasAmount, bool RequesterMayDecline, string SelfApproval)
{
    public string Permission(string action) => $"waterworks:{Feature}:{action}";
    public string ApprovePermission => Permission(ApprovalTypes.Approve);
}

public static class ApprovalTypes
{
    public const string Approve = "Approve";
    public const string ApproveLarge = "ApproveLarge";

    public static readonly IReadOnlyList<ApprovalTypeInfo> All =
    [
        new(ApprovalType.Memo, "Credit or debit memo", "Adjustment", "/adjustments", true, false, "You can't approve your own request. Ask someone else."),
        new(ApprovalType.Discount, "Discount", "Discount", "/discounts", false, true, "You can't approve an enrollment you made. Ask someone else."),
        new(ApprovalType.Connection, "New connection", "Service Application", "/applications", true, true, "You can't approve an application you took. Ask someone else."),
        new(ApprovalType.Disconnection, "Disconnection", "Disconnection", "/disconnections", true, true, "You can't approve an order you listed yourself. Ask someone else."),
        new(ApprovalType.Transfer, "Connection transfer", "Service Application", "/transfers", true, true, "You can't approve a transfer you took. Ask someone else."),
        new(ApprovalType.JobOrder, "Job order", "Job Order", "/job-orders", true, true, "You can't approve a job order you planned. Ask someone else."),
    ];

    public static ApprovalTypeInfo Of(ApprovalType type) => All.First(t => t.Type == type);
}

/// <summary>A request as the engine sees it. <see cref="FirstApproval"/> carries an approval given before workflows existed.</summary>
public sealed record ApprovalSubject(
    ApprovalType Type, Guid RequestId, string Title, string Detail, decimal? Amount, Guid? RequestedByUserId, string RequestedBy, DateTime RequestedAt,
    (Guid UserId, string Name)? FirstApproval = null);

/// <summary>Where a waiting request stands, for the caller looking at it.</summary>
public sealed record ApprovalInfo(
    int Step, int Steps, string StepLabel, IReadOnlyList<string> WaitingFor, bool CanDecide, bool CanDecline, bool IsOverride, bool NoteRequired, DateTime WaitingSince);

public sealed record ApprovalNote(string? Note);

/// <summary>The outcome of an approval: the request is done when <see cref="Final"/>.</summary>
public sealed record ApprovalResult(bool Final, bool StepCleared);

/// <summary>A member of the location, as Tenant Service knows them.</summary>
public sealed record Member(Guid UserId, string Name, string Email, IReadOnlyList<string> Roles, IReadOnlyList<string> Permissions)
{
    // The Owner holds every permission of every product.
    public bool Can(string permission) => Roles.Contains("Owner") || Permissions.Contains(permission);
}

/// <summary>Who belongs to the current location. Empty when it can't be asked: approving must still work.</summary>
public interface IMemberDirectory
{
    Task<IReadOnlyList<Member>> GetAsync(CancellationToken token);
}

public sealed record ApprovalNotice(
    Guid RecipientUserId, string RecipientEmail, string RecipientName, ApprovalType Type, Guid RequestId, Guid InstanceId,
    string RequesterName, string Status, int? Step, int? Steps, string? Note);

/// <summary>Notices collected during a request and sent once its changes are saved.</summary>
public interface IApprovalOutbox
{
    void Add(ApprovalNotice notice);
}
