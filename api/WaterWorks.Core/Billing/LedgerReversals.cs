using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Billing;

/// <summary>
/// Which ledger entries were reversed. A reversal made by mistake is undone by an entry that reverses the reversal:
/// then neither of the two counts, and the entry first reversed stands again, with its own date.
/// </summary>
public static class LedgerReversals
{
    /// <summary>The entries that were reversed and stay so, and the reversals that were undone. An entry that reverses another never counts itself: check its <see cref="LedgerEntry.ReversesEntryId"/>.</summary>
    public static HashSet<Guid> Undone(IEnumerable<LedgerRow> ledger) => Undone(ledger.Select(l => (l.Id, l.ReversesEntryId)));

    public static HashSet<Guid> Undone(IEnumerable<LedgerEntry> ledger) => Undone(ledger.Select(l => (l.Id, l.ReversesEntryId)));

    private static HashSet<Guid> Undone(IEnumerable<(Guid Id, Guid? Reverses)> ledger)
    {
        var reversals = ledger.Where(l => l.Reverses is not null).ToList();
        var targets = reversals.Select(r => r.Reverses!.Value).ToHashSet();
        return reversals.Where(r => !targets.Contains(r.Id)).Select(r => r.Reverses!.Value).ToHashSet();
    }

    /// <summary>The same rule in the database: leaves out the entries that were reversed, unless that reversal was undone.</summary>
    public static IQueryable<LedgerEntry> NotReversed(this IQueryable<LedgerEntry> entries, WaterWorksContext db) =>
        entries.Where(l => !db.LedgerEntries.Any(r => r.ReversesEntryId == l.Id && !db.LedgerEntries.Any(u => u.ReversesEntryId == r.Id)));
}
