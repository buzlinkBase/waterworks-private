namespace WaterWorks.Core.Disconnections;

/// <param name="NoticeDays">Days after a bill's disconnection date before the consumer may be listed (the notice period).</param>
/// <param name="NoDisconnectDays">Weekdays (Sat, Sun) and dates (2026-12-25) on which service is not cut, comma separated.</param>
public sealed record DisconnectionRulesDto(decimal MinAmount, decimal ReconnectionFee, int NoticeDays = 0, string? NoDisconnectDays = null);

/// <summary>A consumer past a bill's disconnection date with that bill still unpaid: someone who can be put on the list.</summary>
public sealed record CandidateDto(Guid ConsumerId, string AccountNo, string Name, string? Address, string RouteName, int OverdueBills, decimal AmountDue, DateOnly OldestDisconnectionDate, int DaysPast, decimal Balance);

/// <summary>An unpaid bill on a disconnection notice.</summary>
public sealed record NoticeBill(string BillNumber, string Period, DateOnly DueDate, decimal Open);

/// <summary>A consumer with a bill past its due date, who can be given a notice. <see cref="CutFrom"/>: the first day the service may be cut.</summary>
public sealed record NoticeDto(Guid ConsumerId, string AccountNo, string Name, string? Address, string RouteName, IReadOnlyList<NoticeBill> Bills, decimal AmountDue, decimal Balance, DateOnly CutFrom);

public sealed record NoticesRequest(IReadOnlyList<Guid>? ConsumerIds);

/// <summary>One stop of the crew. <see cref="Paid"/>: what was overdue has been paid since, so the service stays on.</summary>
public sealed record CrewStop(string OrderNumber, string AccountNo, string Name, string? Address, string? ContactNo, string ZoneName, string RouteName, string? MeterNo, decimal? LastReading, string Reason, decimal? Overdue, bool Paid, string? Notes);

public sealed record CreateOrdersRequest(IReadOnlyList<Guid>? ConsumerIds, string? Notes);

/// <summary>Status: Pending, Approved, Disconnected, Reconnecting, Reconnected, Rejected, Cancelled. <see cref="Balance"/> is what the consumer owes now.</summary>
public sealed record OrderDto(
    Guid Id, string OrderNumber, Guid ConsumerId, string AccountNo, string ConsumerName, string? Address, string Status, string Reason, decimal AmountDue, int OverdueBills,
    string? Notes, string RequestedBy, DateTime RequestedAt, bool IsMine, string? DecidedBy, DateTime? DecidedAt, string? DecisionReason,
    DateOnly? DisconnectedOn, string? DisconnectedBy, decimal? FinalReading, decimal ReconnectionFee, DateOnly? ReconnectedOn, string? ReconnectedBy, decimal Balance,
    WaterWorks.Core.Approvals.ApprovalInfo? Approval = null,
    string ReasonKind = nameof(WaterWorks.Domain.Entities.DisconnectionReason.UnpaidBills), string ConsumerState = "Active",
    /// <summary>What is overdue now, while an order for unpaid bills waits to be carried out; 0 when it was paid. Null otherwise.</summary>
    decimal? OverdueNow = null,
    string? UnreadableReason = null, decimal FinalUsage = 0, decimal FinalCharge = 0, string? FinalChargeDetail = null,
    string? ReconnectionRequestedBy = null, DateTime? ReconnectionRequestedAt = null, IReadOnlyList<VisitDto>? Visits = null);

/// <summary>A visit that did not end in a cut. Result: NobodyHome, NoAccess, Paid, Other.</summary>
public sealed record VisitDto(Guid Id, DateOnly On, string Result, string? Note, string RecordedBy);

public sealed record OrderQuery(string? Search = null, string? Status = null, int Page = 1, int PageSize = 25, Guid? ConsumerId = null);
public sealed record DecisionRequest(string? Reason);

/// <param name="UnreadableReason">Why there is no reading although the consumer has a meter.</param>
public sealed record DisconnectRequest(DateOnly? On, decimal? FinalReading, string? UnreadableReason = null);

/// <summary>An order for one consumer, for any reason: UnpaidBills, ConsumerRequest or Violation.</summary>
public sealed record ConsumerOrderRequest(WaterWorks.Domain.Entities.DisconnectionReason Reason, string? Notes);

public sealed record VisitRequest(DateOnly? On, WaterWorks.Domain.Entities.VisitResult Result, string? Note);

public sealed record FinalChargeLine(string Description, decimal Amount);

/// <summary>What cutting the service would charge. <see cref="LastReading"/>: the reading can't be below it.</summary>
public sealed record FinalChargePreview(bool NeedsReading, string? MeterNo, decimal BilledUpTo, decimal LastReading, decimal Usage, IReadOnlyList<FinalChargeLine> Lines, decimal Amount, decimal BalanceAfter);

public sealed record ReconnectRequest(DateOnly? On);
