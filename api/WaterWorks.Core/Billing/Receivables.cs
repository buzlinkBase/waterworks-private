using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Billing;

/// <summary>One line of a consumer's ledger, as the receivables rule reads it.</summary>
public sealed record LedgerRow(Guid Id, DateOnly EntryDate, DateTime CreatedAt, LedgerEntryKind Kind, string Description, string? Reference, decimal Debit, decimal Credit, Guid? ReversesEntryId);

/// <summary>A charge that is not fully paid yet: how much was charged and how much is still open.</summary>
public sealed record OpenItem(Guid LedgerEntryId, DateOnly Date, string Description, string? Reference, decimal Charged, decimal Open);

/// <summary>What a consumer owes: the unpaid charges oldest first, the credit held in advance, and the balance.</summary>
public sealed record ConsumerDue(Guid ConsumerId, decimal Balance, decimal AdvanceCredit, IReadOnlyList<OpenItem> OpenItems);

/// <summary>
/// Works out which charges are still unpaid, from the ledger alone. Everything paid (payments, opening credits) is
/// set against the oldest charges first; what is left of a charge is still open, and what is left of the credits is
/// held in advance. An entry that was reversed drops out together with the entry that reversed it, so reversing a
/// payment makes the charges it had paid open again, with their original dates.
/// </summary>
public static class Receivables
{
    public static ConsumerDue Compute(Guid consumerId, IReadOnlyList<LedgerRow> ledger)
    {
        var reversed = ledger.Where(l => l.ReversesEntryId is not null).Select(l => l.ReversesEntryId!.Value).ToHashSet();
        bool Counts(LedgerRow l) => l.ReversesEntryId is null && !reversed.Contains(l.Id);

        var charges = ledger.Where(l => Counts(l) && l.Debit > 0).OrderBy(l => l.EntryDate).ThenBy(l => l.CreatedAt).ThenBy(l => l.Id).ToList();
        var credit = ledger.Where(l => Counts(l) && l.Credit > 0).Sum(l => l.Credit);

        var open = new List<OpenItem>();
        foreach (var charge in charges)
        {
            var paid = Math.Min(charge.Debit, credit);
            credit -= paid;
            if (charge.Debit - paid > 0) open.Add(new OpenItem(charge.Id, charge.EntryDate, charge.Description, charge.Reference, charge.Debit, charge.Debit - paid));
        }
        return new ConsumerDue(consumerId, ledger.Sum(l => l.Debit) - ledger.Sum(l => l.Credit), credit, open);
    }

    /// <summary>Sets a payment against the oldest open items; what is left over is the advance.</summary>
    public static (IReadOnlyList<(OpenItem Item, decimal Amount)> Applied, decimal Advance) Apply(IReadOnlyList<OpenItem> openItems, decimal amount)
    {
        var applied = new List<(OpenItem, decimal)>();
        var remaining = amount;
        foreach (var item in openItems)
        {
            if (remaining <= 0) break;
            var part = Math.Min(item.Open, remaining);
            applied.Add((item, part));
            remaining -= part;
        }
        return (applied, remaining);
    }
}

public interface IReceivablesService
{
    Task<ConsumerDue> GetDueAsync(Guid consumerId, CancellationToken token);
}

public sealed class ReceivablesService(IUnitOfWorkService uow) : IReceivablesService
{
    private readonly WaterWorksContext db = uow.Context;

    public async Task<ConsumerDue> GetDueAsync(Guid consumerId, CancellationToken token)
    {
        if (!await db.Consumers.AnyAsync(c => c.Id == consumerId, token)) throw new NotFoundException("The consumer");
        var ledger = await db.LedgerEntries.AsNoTracking().Where(l => l.ConsumerId == consumerId)
            .Select(l => new LedgerRow(l.Id, l.EntryDate, l.CreatedAt, l.Kind, l.Description, l.Reference, l.Debit, l.Credit, l.ReversesEntryId)).ToListAsync(token);
        return Receivables.Compute(consumerId, ledger);
    }
}
