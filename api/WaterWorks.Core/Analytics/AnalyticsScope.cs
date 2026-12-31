using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Analytics;

/// <summary>A consumer as they are now. Every page groups and filters by this, so its figures always add up, also after someone moves to another zone.</summary>
internal sealed record Person(Guid Id, string AccountNo, string Name, ConsumerStatus State, Guid RouteId, string Route, Guid ZoneId, string Zone, string Barangay, Guid ClassificationId, string Classification)
{
    public (string, string) ByZone => (ZoneId.ToString(), $"{Zone}, {Barangay}");
    public (string, string) ByRoute => (RouteId.ToString(), $"{Route} · {Zone}, {Barangay}");
    public (string, string) ByClassification => (ClassificationId.ToString(), Classification);
    public (string, string) ByConsumer => (Id.ToString(), $"{Name} · {AccountNo}");

    /// <summary>The key of the row they are in, for the breakdowns every page shares. Null for any other breakdown.</summary>
    public string? KeyIn(string? breakdown) => breakdown switch
    {
        "zone" => ByZone.Item1,
        "route" => ByRoute.Item1,
        "classification" => ByClassification.Item1,
        "consumer" => ByConsumer.Item1,
        _ => null,
    };
}

/// <summary>Who a page is about: everyone, or the consumers of the zone and classification chosen.</summary>
internal sealed class AnalyticsScope
{
    private readonly Dictionary<Guid, Person> people;
    private readonly AnalyticsQuery query;

    private AnalyticsScope(Dictionary<Guid, Person> people, AnalyticsQuery query) => (this.people, this.query) = (people, query);

    public static async Task<AnalyticsScope> LoadAsync(WaterWorksContext db, AnalyticsQuery query, CancellationToken token)
    {
        var consumers = db.Consumers.AsNoTracking();
        if (query.ZoneId is { } zone) consumers = consumers.Where(c => c.Route.ZoneId == zone);
        if (query.ClassificationId is { } kind) consumers = consumers.Where(c => c.ClassificationId == kind);
        return new AnalyticsScope(await consumers.Select(c => new Person(c.Id, c.AccountNo, c.Name, c.ConsumerState, c.RouteId, c.Route.Name, c.Route.ZoneId, c.Route.Zone.Name, c.Route.Zone.Barangay.Name,
            c.ClassificationId, c.Classification.Name)).ToDictionaryAsync(p => p.Id, token), query);
    }

    public bool IsEveryone => query.ZoneId is null && query.ClassificationId is null;
    public IReadOnlyCollection<Person> People => people.Values;

    /// <summary>Someone no longer listed still counts when no filter is on.</summary>
    public bool Has(Guid consumer) => IsEveryone || people.ContainsKey(consumer);
    public bool Has(Guid zone, Guid classification) => (query.ZoneId is null || query.ZoneId == zone) && (query.ClassificationId is null || query.ClassificationId == classification);

    public Person Of(Guid consumer) => people.GetValueOrDefault(consumer) ?? new(consumer, "", "No longer listed", ConsumerStatus.Closed, Guid.Empty, "No longer listed", Guid.Empty, "No longer listed", "", Guid.Empty, "No longer listed");

    public AnalyticsRecord Record(string kind, Guid id, Guid consumer, string number, DateOnly? date, string? state, decimal? amount, string? note = null)
    {
        var p = Of(consumer);
        return new AnalyticsRecord(kind, id, consumer, number, date, $"{p.Name} · {p.AccountNo}", state, amount, note ?? $"{p.Route}, {p.Zone}");
    }
}

/// <summary>One bill and what became of it.</summary>
/// <param name="Open">What is still unpaid today.</param>
/// <param name="PaidOn">The day it was fully paid or credited. Null while something is open.</param>
internal sealed record BillFate(Guid Id, Guid ConsumerId, string? Number, DateOnly BillDate, DateOnly DueDate, decimal Charges, decimal Open, DateOnly? PaidOn)
{
    public bool OnTime => PaidOn is { } day && day <= DueDate;
}

/// <summary>
/// Follows each bill through its consumer's ledger, with the cashier's oldest-first rule (<see cref="Receivables"/>): a charge is paid on
/// the day the credits so far cover it and everything older. A payment that only covered older debts pays nothing of a later bill.
/// </summary>
public static class BillFates
{
    internal static async Task<List<BillFate>> LoadAsync(WaterWorksContext db, IQueryable<Bill> bills, AnalyticsScope scope, CancellationToken token)
    {
        var posted = bills.Where(b => b.BillState != BillStatus.Draft);
        var chosen = (await posted.AsNoTracking().Select(b => new { b.Id, b.ConsumerId, b.BillNumber, b.BillDate, b.DueDate, b.CurrentCharges }).ToListAsync(token)).Where(b => scope.Has(b.ConsumerId)).ToList();
        if (chosen.Count == 0) return [];
        var ledgers = (await db.LedgerEntries.AsNoTracking().Where(l => posted.Any(b => b.ConsumerId == l.ConsumerId))
            .Select(l => new { l.ConsumerId, Row = new LedgerRow(l.Id, l.EntryDate, l.CreatedAt, l.Kind, l.Description, l.Reference, l.Debit, l.Credit, l.ReversesEntryId) }).ToListAsync(token))
            .ToLookup(l => l.ConsumerId, l => l.Row);

        var fates = new List<BillFate>(chosen.Count);
        foreach (var consumer in chosen.GroupBy(b => b.ConsumerId))
        {
            // A bill is an entry for its charges and one for its penalties. An order's final bill may carry the same number, so the date has to match too.
            var charges = Follow(ledgers[consumer.Key]).Where(c => c.Row.Reference is not null && c.Row.Kind is LedgerEntryKind.Bill or LedgerEntryKind.Penalty).ToLookup(c => (c.Row.Reference, c.Row.EntryDate));
            foreach (var b in consumer)
            {
                var own = charges[(b.BillNumber, b.BillDate)].ToList();
                fates.Add(new BillFate(b.Id, b.ConsumerId, b.BillNumber, b.BillDate, b.DueDate, b.CurrentCharges, own.Sum(c => c.Open),
                    own.Count == 0 ? b.BillDate : own.Any(c => c.PaidOn is null) ? null : own.Max(c => c.PaidOn)));
            }
        }
        return fates;
    }

    /// <summary>Every charge that stands, what is open of it, and the day it was fully paid.</summary>
    public static IEnumerable<(LedgerRow Row, decimal Open, DateOnly? PaidOn)> Follow(IEnumerable<LedgerRow> ledger)
    {
        var all = ledger.ToList();
        // A payment reversed later never really paid, so both sides go before looking at any date.
        var reversed = all.Where(l => l.ReversesEntryId is not null).Select(l => l.ReversesEntryId!.Value).ToHashSet();
        var standing = all.Where(l => l.ReversesEntryId is null && !reversed.Contains(l.Id)).ToList();
        var credits = standing.Where(l => l.Credit > 0).OrderBy(l => l.EntryDate).ToList();
        var (next, credited, day, charged) = (0, 0m, DateOnly.MinValue, 0m);
        foreach (var charge in standing.Where(l => l.Debit > 0).OrderBy(l => l.EntryDate).ThenBy(l => l.CreatedAt).ThenBy(l => l.Id))
        {
            charged += charge.Debit;
            while (credited < charged && next < credits.Count) { credited += credits[next].Credit; day = credits[next].EntryDate; next++; }
            var open = Math.Min(charge.Debit, Math.Max(0, charged - credited));
            yield return (charge, open, open > 0 ? null : day > charge.EntryDate ? day : charge.EntryDate);
        }
    }
}
