using WaterWorks.Core.Billing;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Cashiering;

/// <summary>What a payment writes: the payment itself, its credit on the ledger, and what it paid.</summary>
internal sealed record PostedPayment(Payment Payment, LedgerEntry Entry, IReadOnlyList<PaymentAllocation> Allocations)
{
    public IEnumerable<object> Rows => [Payment, Entry, .. Allocations];
}

/// <summary>The one way a payment is posted, at the counter or from a payment app's file.</summary>
internal static class PaymentPosting
{
    /// <summary>
    /// Sets the payment against the oldest unpaid items; whatever is left is held as credit for the next bills.
    /// The caller has filled in who paid, how, when and how much.
    /// </summary>
    public static PostedPayment Post(Payment payment, IReadOnlyList<OpenItem> openItems, string description)
    {
        var (applied, advance) = Receivables.Apply(openItems, payment.Amount);
        payment.Id = Guid.CreateVersion7();
        payment.LedgerEntryId = Guid.CreateVersion7();
        payment.AdvanceAmount = advance;
        var entry = new LedgerEntry
        {
            Id = payment.LedgerEntryId, ConsumerId = payment.ConsumerId, EntryDate = payment.TransactionDate, Kind = LedgerEntryKind.Payment,
            Credit = payment.Amount, Description = description, Reference = payment.ReceiptNumber,
        };
        return new PostedPayment(payment, entry, applied.Select(a => new PaymentAllocation
        {
            Id = Guid.CreateVersion7(), PaymentId = payment.Id, LedgerEntryId = a.Item.LedgerEntryId, Amount = a.Amount,
            Description = a.Item.Reference is { } r ? $"{a.Item.Description} ({r})" : a.Item.Description,
        }).ToList());
    }
}
