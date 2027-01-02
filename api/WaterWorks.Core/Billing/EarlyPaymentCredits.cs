using Microsoft.EntityFrameworkCore;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Billing;

/// <summary>
/// The early payment incentives given on the ledger: credited with the payment that settles a bill in time, and taken
/// back when that payment is reversed. The caller saves the entries together with the payment or the reversal.
/// </summary>
public static class EarlyPaymentCredits
{
    /// <summary>The incentive credits of a ledger that still stand.</summary>
    public static IEnumerable<LedgerRow> Given(IReadOnlyList<LedgerRow> ledger)
    {
        var reversed = ledger.Where(l => l.ReversesEntryId is not null).Select(l => l.ReversesEntryId!.Value).ToHashSet();
        return ledger.Where(l => l.Kind == LedgerEntryKind.EarlyPayment && !reversed.Contains(l.Id));
    }

    /// <summary>The credits for the bills these payments settle in time. The payments are not saved yet.</summary>
    public static async Task<List<LedgerEntry>> EarnedByAsync(WaterWorksContext db, IReadOnlyList<LedgerEntry> payments, CancellationToken token)
    {
        var credits = new List<LedgerEntry>();
        foreach (var part in payments.GroupBy(p => p.ConsumerId).Chunk(1000))
        {
            var ids = part.Select(g => g.Key).ToList();
            var book = await EarlyPaymentBook.LoadAsync(db, ids, token, part.SelectMany(g => g).ToList());
            var classes = await db.Consumers.AsNoTracking().Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.ClassificationId, token);
            foreach (var id in ids)
                credits.AddRange(book.Earned(id, classes[id]).Select(e => new LedgerEntry
                {
                    Id = Guid.CreateVersion7(), ConsumerId = id, EntryDate = e.PaidOn, Kind = LedgerEntryKind.EarlyPayment,
                    Credit = e.Amount, Description = e.Description, Reference = e.BillNumber,
                }));
        }
        return credits;
    }

    /// <summary>
    /// The entries that take back the credits a reversed payment had earned. A credit stays when its bill is still
    /// settled by that day without the payment; credits never count toward their own bill.
    /// </summary>
    public static async Task<List<LedgerEntry>> LostByAsync(WaterWorksContext db, LedgerEntry reversal, CancellationToken token)
    {
        var rows = await db.LedgerEntries.AsNoTracking().Where(l => l.ConsumerId == reversal.ConsumerId)
            .Select(l => new LedgerRow(l.Id, l.EntryDate, l.CreatedAt, l.Kind, l.Description, l.Reference, l.Debit, l.Credit, l.ReversesEntryId)).ToListAsync(token);
        var given = Given(rows).OrderBy(c => c.EntryDate).ThenBy(c => c.CreatedAt).ThenBy(c => c.Id).ToList();
        if (given.Count == 0) return [];

        var kept = rows.Where(r => r.Kind != LedgerEntryKind.EarlyPayment).Append(new LedgerRow(reversal.Id, reversal.EntryDate, DateTime.MaxValue, reversal.Kind,
            reversal.Description, reversal.Reference, reversal.Debit, reversal.Credit, reversal.ReversesEntryId)).ToList();
        var undone = new List<LedgerEntry>();
        foreach (var credit in given)
        {
            var settled = EarlyPaymentBook.Settlements(kept);
            var bill = rows.Where(r => r.Reference == credit.Reference && r.Kind is (LedgerEntryKind.Bill or LedgerEntryKind.Penalty));
            if (bill.All(e => settled.TryGetValue(e.Id, out var s) && s.On <= credit.EntryDate)) { kept.Add(credit); continue; }
            undone.Add(new LedgerEntry
            {
                Id = Guid.CreateVersion7(), ConsumerId = reversal.ConsumerId, EntryDate = reversal.EntryDate, Kind = LedgerEntryKind.Reversal, Debit = credit.Credit,
                Description = $"{credit.Description} taken back: the payment was reversed", Reference = credit.Reference, ReversesEntryId = credit.Id,
            });
        }
        return undone;
    }
}
