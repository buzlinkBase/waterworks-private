namespace WaterWorks.Domain.Entities;

public enum LedgerEntryKind
{
    Opening = 0,
    Bill = 1,
    Payment = 2,
    Penalty = 3,
    Adjustment = 4,
    Reversal = 5,

    /// <summary>A connection fee or a deposit charged to a new connection.</summary>
    Fee = 6,

    /// <summary>The discount for a bill paid early, credited with the payment. <see cref="LedgerEntry.Reference"/> is the bill that earned it.</summary>
    EarlyPayment = 7,
}

/// <summary>
/// One line of a consumer's ledger. Append-only: an entry is never edited or deleted, a mistake is
/// corrected by another entry (a reversal or an adjustment). A consumer's balance is the sum of
/// debits minus credits. Opening balances load as <see cref="LedgerEntryKind.Opening"/> entries dated
/// at the cut-over, so aging works from the first day.
/// </summary>
public class LedgerEntry : BaseEntity
{
    public Guid ConsumerId { get; set; }
    public virtual Consumer Consumer { get; set; } = null!;
    public DateOnly EntryDate { get; set; }
    public LedgerEntryKind Kind { get; set; }
    public string Description { get; set; } = string.Empty;
    public string? Reference { get; set; }

    /// <summary>What the consumer owes more (a bill, a penalty).</summary>
    public decimal Debit { get; set; }

    /// <summary>What the consumer paid or was credited.</summary>
    public decimal Credit { get; set; }

    /// <summary>When this entry undoes another (a reversed payment), the entry it undoes. Both then drop out of what is owed and what was paid. Reversing a reversal makes the first entry count again.</summary>
    public Guid? ReversesEntryId { get; set; }

    /// <summary>The import that loaded it, when it came from one.</summary>
    public Guid? ImportBatchId { get; set; }
}
