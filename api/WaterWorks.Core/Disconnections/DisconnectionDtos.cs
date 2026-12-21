namespace WaterWorks.Core.Disconnections;

/// <param name="NoticeDays">Days after a bill's disconnection date before the consumer may be listed (the notice period).</param>
/// <param name="NoDisconnectDays">Weekdays (Sat, Sun) and dates (2026-12-25) on which service is not cut, comma separated.</param>
public sealed record DisconnectionRulesDto(decimal MinAmount, decimal ReconnectionFee, int NoticeDays = 0, string? NoDisconnectDays = null);

/// <summary>A consumer past a bill's disconnection date with that bill still unpaid: someone who can be put on the list.</summary>
public sealed record CandidateDto(Guid ConsumerId, string AccountNo, string Name, string? Address, string RouteName, int OverdueBills, decimal AmountDue, DateOnly OldestDisconnectionDate, int DaysPast, decimal Balance);

public sealed record CreateOrdersRequest(IReadOnlyList<Guid>? ConsumerIds, string? Notes);

/// <summary>Status: Pending, Approved, Disconnected, Reconnecting, Reconnected, Rejected, Cancelled. <see cref="Balance"/> is what the consumer owes now.</summary>
public sealed record OrderDto(
    Guid Id, string OrderNumber, Guid ConsumerId, string AccountNo, string ConsumerName, string? Address, string Status, string Reason, decimal AmountDue, int OverdueBills,
    string? Notes, string RequestedBy, DateTime RequestedAt, bool IsMine, string? DecidedBy, DateTime? DecidedAt, string? DecisionReason,
    DateOnly? DisconnectedOn, string? DisconnectedBy, decimal? FinalReading, decimal ReconnectionFee, DateOnly? ReconnectedOn, string? ReconnectedBy, decimal Balance,
    WaterWorks.Core.Approvals.ApprovalInfo? Approval = null);

public sealed record OrderQuery(string? Search = null, string? Status = null, int Page = 1, int PageSize = 25);
public sealed record DecisionRequest(string? Reason);
public sealed record DisconnectRequest(DateOnly? On, decimal? FinalReading);
public sealed record ReconnectRequest(DateOnly? On);
