using Microsoft.EntityFrameworkCore;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Billing;

/// <summary>
/// The early payment incentives given on the ledger: credited with the payment that settles a bill in time, and taken
/// back when that payment is reversed, and given back when that reversal is undone. The caller saves the entries together with the payment or the reversal.
/// </summary>
public static class EarlyPaymentCredits
{
    /// <summary>The incentive credits of a ledger that still stand.</summary>
    public static IEnumerable<LedgerRow> Given(IReadOnlyList<LedgerRow> ledger)
    {
        var reversed = LedgerReversals.Undone(ledger);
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

    /// <summary>
    /// The entries that give back the credits a reversal took, now that the reversal is undone. A credit returns when its
    /// bill is settled by the credit's day again, and the bill earned no other incentive since.
    /// </summary>
    public static async Task<List<LedgerEntry>> RestoredByAsync(WaterWorksContext db, LedgerEntry undo, CancellationToken token)
    {
        var rows = await db.LedgerEntries.AsNoTracking().Where(l => l.ConsumerId == undo.ConsumerId)
            .Select(l => new LedgerRow(l.Id, l.EntryDate, l.CreatedAt, l.Kind, l.Description, l.Reference, l.Debit, l.Credit, l.ReversesEntryId)).ToListAsync(token);
        var reversed = LedgerReversals.Undone(rows);
        var credits = rows.Where(r => r.Kind == LedgerEntryKind.EarlyPayment).OrderBy(c => c.EntryDate).ThenBy(c => c.CreatedAt).ThenBy(c => c.Id).ToList();
        if (!credits.Any(c => reversed.Contains(c.Id))) return [];

        // Credited already, or taken off a later bill instead.
        var rewarded = credits.Where(c => !reversed.Contains(c.Id)).Select(c => c.Reference).ToHashSet();
        var onBills = (await db.BillLines.AsNoTracking()
            .Where(l => l.Kind == BillLineKind.EarlyPayment && l.SourceLedgerEntryId != null && l.Bill.ConsumerId == undo.ConsumerId && l.Bill.BillState != BillStatus.Draft)
            .Select(l => l.SourceLedgerEntryId!.Value).ToListAsync(token)).ToHashSet();

        static LedgerRow RowOf(LedgerEntry e) => new(e.Id, e.EntryDate, DateTime.MaxValue, e.Kind, e.Description, e.Reference, e.Debit, e.Credit, e.ReversesEntryId);
        var kept = rows.Where(r => r.Kind != LedgerEntryKind.EarlyPayment).Append(RowOf(undo)).ToList();
        var restored = new List<LedgerEntry>();
        foreach (var credit in credits)
        {
            if (!reversed.Contains(credit.Id)) { kept.Add(credit); continue; }
            var bill = rows.Where(r => r.Reference == credit.Reference && r.Kind is (LedgerEntryKind.Bill or LedgerEntryKind.Penalty)).ToList();
            if (rewarded.Contains(credit.Reference) || bill.Count == 0 || bill.Any(e => onBills.Contains(e.Id))) continue;
            var settled = EarlyPaymentBook.Settlements(kept);
            if (!bill.All(e => settled.TryGetValue(e.Id, out var s) && s.On <= credit.EntryDate)) continue;

            var taken = rows.Where(r => r.ReversesEntryId == credit.Id && !reversed.Contains(r.Id)).Single();
            var entry = new LedgerEntry
            {
                Id = Guid.CreateVersion7(), ConsumerId = undo.ConsumerId, EntryDate = undo.EntryDate, Kind = LedgerEntryKind.Reversal, Credit = credit.Credit,
                Description = $"{credit.Description} given back: the reversal was undone", Reference = credit.Reference, ReversesEntryId = taken.Id,
            };
            restored.Add(entry);
            rewarded.Add(credit.Reference);
            kept.Add(credit);
            kept.Add(RowOf(entry));
        }
        return restored;
    }
}
