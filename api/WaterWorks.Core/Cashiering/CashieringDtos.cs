using WaterWorks.Core.Billing;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Cashiering;

public sealed record ChannelDto(Guid Id, string Code, string Name, bool IsCash, bool IsBiller);

public sealed record ChannelTotal(Guid ChannelId, string Name, bool IsCash, int Count, decimal Amount);

/// <summary>A cashier's session with what it holds so far. <see cref="ExpectedCash"/> is what should be in the drawer now.</summary>
public sealed record SessionDto(
    Guid Id, Guid CashierUserId, string CashierName, DateOnly BusinessDate, DateTime OpenedAt, DateTime? ClosedAt, string Status,
    decimal OpeningFloat, int Payments, decimal CashCollected, decimal CashReversed, decimal ExpectedCash,
    decimal? CountedCash, decimal? Variance, string? Notes, IReadOnlyList<ChannelTotal> Channels);

public sealed record OpenSessionRequest(decimal OpeningFloat);
public sealed record CloseSessionRequest(decimal CountedCash, string? Notes);

public sealed record ConsumerHit(Guid Id, string AccountNo, string Name, string? Address, string State, string? MeterNo, decimal Balance);

/// <summary>An unpaid item. BillId is the bill it came from (its charge or its penalties); null for anything else, such as an opening balance.</summary>
/// <param name="EarlyDiscount">What its bill earns when all of it is paid by <paramref name="EarlyUntil"/>. 0 when it can't be earned any more.</param>
public sealed record OpenItemDto(Guid LedgerEntryId, DateOnly Date, string Description, string? Reference, decimal Charged, decimal Open, Guid? BillId,
    bool IsPenalty = false, decimal EarlyDiscount = 0m, DateOnly? EarlyUntil = null);

/// <summary>What a consumer owes at the counter: unpaid items oldest first, credit held in advance, and the balance.</summary>
public sealed record DueDto(Guid ConsumerId, string AccountNo, string Name, string? Address, string State, decimal Balance, decimal AdvanceCredit, IReadOnlyList<OpenItemDto> OpenItems);

public sealed record ReceivePaymentRequest(
    Guid ConsumerId, Guid ChannelId, decimal Amount, DateOnly? TransactionDate, string? Reference, string? PayorName,
    /// <summary>One per attempt, chosen by the screen. Sending it again returns the same payment instead of taking the money twice.</summary>
    string? IdempotencyKey);

public sealed record AllocationDto(string Description, decimal Amount);

/// <summary><see cref="BalanceAfter"/> is filled when the payment is shown on its own; <see cref="Repeated"/> says a retry returned the first answer.</summary>
public sealed record PaymentDto(
    Guid Id, string ReceiptNumber, Guid ConsumerId, string AccountNo, string ConsumerName, string ChannelName, bool IsCash,
    DateOnly TransactionDate, decimal Amount, decimal AdvanceAmount, string? Reference, string? PayorName, string Status, string ReceivedBy,
    DateTime ReceivedAt, IReadOnlyList<AllocationDto> Allocations, decimal? BalanceAfter, DateTime? ReversedAt, string? ReversalReason, bool Repeated,
    /// <summary>Made through a payment app: its number is not an official receipt's.</summary>
    bool IsBiller = false,
    /// <summary>The early payment discount this payment earned, credited for the next bill. Filled when the payment is shown on its own.</summary>
    decimal EarlyPaymentCredit = 0m);

public sealed record ReversePaymentRequest(string? Reason);

public sealed record UndoReversalRequest(string? Reason);

public sealed record PaymentQuery(
    DateOnly? From = null, DateOnly? To = null, Guid? SessionId = null, Guid? ChannelId = null, string? Search = null,
    PaymentStatus? State = null, int Page = 1, int PageSize = 25);

/// <summary>Collections of one day through one channel, by one cashier.</summary>
public sealed record CollectionRow(DateOnly Date, string ChannelName, string CashierName, int Count, decimal Amount);

public sealed record CollectionReport(DateOnly From, DateOnly To, int Count, decimal Total, IReadOnlyList<ChannelTotalLite> ByChannel, IReadOnlyList<CollectionRow> Rows);
public sealed record ChannelTotalLite(string ChannelName, int Count, decimal Amount);
