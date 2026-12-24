using WaterWorks.Core.Import;

namespace WaterWorks.Core.Cashiering;

/// <summary>What the file holds for one payment app, to compare with the app's own report.</summary>
public sealed record AppTotal(string Name, int Count, decimal Amount);

/// <summary>A payment that would post, with the consumer it was matched to and what it does to their balance.</summary>
public sealed record BillerPaymentLine(
    int Row, string AppName, string Reference, DateOnly Date, string AccountNo, string ConsumerName, decimal Amount,
    decimal BalanceBefore, decimal BalanceAfter, decimal Advance);

/// <param name="Problems">The rows that can't post, and rows that can but deserve a look (a warning).</param>
public sealed record BillerPaymentPreview(
    int Total, int Valid, int Invalid, int Unchanged, IReadOnlyList<ImportRowProblem> Problems,
    decimal PaymentTotal, IReadOnlyList<AppTotal> ByApp, IReadOnlyList<BillerPaymentLine> Payments);

public sealed record BillerPaymentResult(
    Guid BatchId, bool Repeated, int Total, int Imported, int Skipped, int Unchanged, IReadOnlyList<ImportRowProblem> Problems,
    decimal PaymentTotal, IReadOnlyList<AppTotal> ByApp, string FirstNumber, string LastNumber);
