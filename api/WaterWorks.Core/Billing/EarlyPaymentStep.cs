using Microsoft.EntityFrameworkCore;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Billing;

/// <summary>An incentive already worked out for one earlier bill that was paid early. The amount is positive; the bill takes it off.</summary>
public sealed record EarlyPaymentInput(Guid SourceLedgerEntryId, string Description, decimal Amount);

/// <summary>Takes the early payment incentives off the bill, after every charge, so no discount or tax is worked out from them.</summary>
public sealed class EarlyPaymentStep : IBillStep
{
    public void Apply(BillContext context)
    {
        // Penalties are never reduced: they are their own entry in the ledger.
        var charges = context.Lines.Where(l => l.Kind is not (BillLineKind.PreviousBalance or BillLineKind.Penalty)).Sum(l => l.Amount);
        foreach (var i in Fit(context.Input.EarlyPayments ?? [], charges))
            context.Lines.Add(new ComputedLine(BillLineKind.EarlyPayment, i.Description, 1, i.Amount, -i.Amount, i.SourceLedgerEntryId));
    }

    /// <summary>The incentives, never more in all than the charges they come off.</summary>
    public static IReadOnlyList<EarlyPaymentInput> Fit(IReadOnlyList<EarlyPaymentInput> incentives, decimal charges)
    {
        var fitted = new List<EarlyPaymentInput>();
        foreach (var i in incentives)
        {
            var amount = Math.Min(i.Amount, charges);
            if (amount <= 0) break;
            charges -= amount;
            fitted.Add(i with { Amount = amount });
        }
        return fitted;
    }
}

/// <summary>An incentive one paid bill earned.</summary>
public sealed record EarnedIncentive(Guid LedgerEntryId, string BillNumber, DateOnly BillDate, DateOnly PaidOn, string Description, decimal Amount);

/// <summary>When a charge was fully paid, and how much of it was paid with money (not credited by a memo).</summary>
public sealed record Settlement(DateOnly On, decimal Paid);

/// <summary>
/// The incentives a set of consumers earned and were not given yet. A posted bill is paid on the day the consumer's
/// credits first cover it and everything older (the oldest-first rule the cashier uses), so arrears have to be paid
/// too. A bill is rewarded once: by a credit made with the payment (<see cref="EarlyPaymentCredits"/>), or else
/// as a line of the next bill. Only posted bills count as rewarded, so making drafts again is safe.
/// </summary>
public sealed class EarlyPaymentBook
{
    private sealed record PaidBill(Guid LedgerEntryId, string Number, DateOnly BillDate, DateOnly DueDate, decimal Water, Settlement Settled);

    private readonly IReadOnlyList<EarlyPaymentRule> _rules;
    private readonly ILookup<Guid, PaidBill> _paid;

    private EarlyPaymentBook(IReadOnlyList<EarlyPaymentRule> rules, ILookup<Guid, PaidBill> paid) { _rules = rules; _paid = paid; }

    /// <param name="payments">Payments about to be saved: only the bills they settle are then in the book.</param>
    public static async Task<EarlyPaymentBook> LoadAsync(WaterWorksContext db, IReadOnlyCollection<Guid> consumerIds, CancellationToken token, IReadOnlyList<LedgerEntry>? payments = null)
    {
        var none = Array.Empty<(Guid Consumer, PaidBill Bill)>();
        var rules = await db.EarlyPaymentRules.AsNoTracking().Where(r => r.IsEnabled).OrderBy(r => r.Name).ToListAsync(token);
        if (rules.Count == 0) return new EarlyPaymentBook(rules, none.ToLookup(x => x.Consumer, x => x.Bill));

        var from = rules.Min(r => r.EffectiveFrom);
        var bills = await db.Bills.AsNoTracking()
            .Where(b => consumerIds.Contains(b.ConsumerId) && b.BillState != BillStatus.Draft && b.BillNumber != null && b.BillDate >= from)
            .Select(b => new
            {
                b.ConsumerId, Number = b.BillNumber!, b.BillDate, b.DueDate,
                Water = b.Lines.Where(l => l.Kind == BillLineKind.Water || l.Kind == BillLineKind.Discount).Select(l => l.Amount).ToList(),
            }).ToListAsync(token);
        var candidates = bills.Select(b => b.ConsumerId).Distinct().ToList();
        if (candidates.Count == 0) return new EarlyPaymentBook(rules, none.ToLookup(x => x.Consumer, x => x.Bill));

        var ledger = (await db.LedgerEntries.AsNoTracking().Where(l => candidates.Contains(l.ConsumerId))
            .Select(l => new { l.ConsumerId, Row = new LedgerRow(l.Id, l.EntryDate, l.CreatedAt, l.Kind, l.Description, l.Reference, l.Debit, l.Credit, l.ReversesEntryId) }).ToListAsync(token))
            .GroupBy(l => l.ConsumerId).ToDictionary(g => g.Key, g => g.Select(l => l.Row).ToList());
        var rewarded = (await db.BillLines.AsNoTracking()
            .Where(l => l.Kind == BillLineKind.EarlyPayment && l.SourceLedgerEntryId != null && candidates.Contains(l.Bill.ConsumerId) && l.Bill.BillState != BillStatus.Draft)
            .Select(l => l.SourceLedgerEntryId!.Value).ToListAsync(token)).ToHashSet();
        var before = payments is null ? null : ledger.ToDictionary(l => l.Key, l => Settlements(l.Value));
        foreach (var p in payments ?? [])
            if (ledger.TryGetValue(p.ConsumerId, out var own)) own.Add(new LedgerRow(p.Id, p.EntryDate, DateTime.MaxValue, p.Kind, p.Description, p.Reference, p.Debit, p.Credit, p.ReversesEntryId));
        var settled = ledger.ToDictionary(l => l.Key, l => Settlements(l.Value));

        var paid = new List<(Guid Consumer, PaidBill Bill)>();
        foreach (var b in bills)
        {
            if (!ledger.TryGetValue(b.ConsumerId, out var rows)) continue;
            // A bill can be two entries, its charges and its penalties: both have to be paid.
            var entries = rows.Where(r => r.Reference == b.Number && r.Kind is (LedgerEntryKind.Bill or LedgerEntryKind.Penalty)).ToList();
            var main = entries.FirstOrDefault(r => r.Kind == LedgerEntryKind.Bill);
            if (main is null || rewarded.Contains(main.Id) || !entries.All(e => settled[b.ConsumerId].ContainsKey(e.Id))) continue;
            if (before is not null && entries.All(e => before[b.ConsumerId].ContainsKey(e.Id))) continue;
            if (EarlyPaymentCredits.Given(rows).Any(r => r.Reference == b.Number)) continue;
            var on = entries.Max(e => settled[b.ConsumerId][e.Id].On);
            paid.Add((b.ConsumerId, new PaidBill(main.Id, b.Number, b.BillDate, b.DueDate, b.Water.Sum(), new Settlement(on, settled[b.ConsumerId][main.Id].Paid))));
        }
        return new EarlyPaymentBook(rules, paid.ToLookup(x => x.Consumer, x => x.Bill));
    }

    /// <summary>The fully paid charges of one ledger: the day each was covered, setting the credits in date order against the oldest charges.</summary>
    public static IReadOnlyDictionary<Guid, Settlement> Settlements(IReadOnlyList<LedgerRow> ledger)
    {
        var reversed = ledger.Where(l => l.ReversesEntryId is not null).Select(l => l.ReversesEntryId!.Value).ToHashSet();
        var counted = ledger.Where(l => l.ReversesEntryId is null && !reversed.Contains(l.Id)).OrderBy(l => l.EntryDate).ThenBy(l => l.CreatedAt).ThenBy(l => l.Id).ToList();
        var credits = new Queue<LedgerRow>(counted.Where(l => l.Credit > 0));

        var result = new Dictionary<Guid, Settlement>();
        var left = 0m;
        LedgerRow? credit = null;
        foreach (var charge in counted.Where(l => l.Debit > 0))
        {
            var due = charge.Debit;
            var paid = 0m;
            while (due > 0)
            {
                if (left == 0)
                {
                    if (!credits.TryDequeue(out credit)) return result;
                    left = credit.Credit;
                }
                var part = Math.Min(due, left);
                due -= part; left -= part;
                if (credit!.Kind is LedgerEntryKind.Payment or LedgerEntryKind.Opening) paid += part;
            }
            result[charge.Id] = new Settlement(credit!.EntryDate, paid);
        }
        return result;
    }

    /// <summary>What the next bill, dated <paramref name="billDate"/>, takes off.</summary>
    public IReadOnlyList<EarlyPaymentInput> For(Guid consumerId, DateOnly billDate, Guid classificationId) =>
        Earned(consumerId, classificationId).Where(e => e.BillDate < billDate).Select(e => new EarlyPaymentInput(e.LedgerEntryId, e.Description, e.Amount)).ToList();

    public IReadOnlyList<EarnedIncentive> Earned(Guid consumerId, Guid classificationId)
    {
        var result = new List<EarnedIncentive>();
        foreach (var bill in _paid[consumerId].OrderBy(b => b.BillDate))
        {
            var best = _rules.Where(r => r.ClassificationId is null || r.ClassificationId == classificationId)
                .Where(r => r.EffectiveFrom <= bill.BillDate && (r.EffectiveTo is null || r.EffectiveTo >= bill.BillDate) && bill.Settled.On <= Deadline(r, bill.BillDate, bill.DueDate))
                .Select(r => (Rule: r, Amount: Price(r, bill.Water, bill.Settled.Paid))).Where(x => x.Amount > 0)
                .OrderByDescending(x => x.Amount).FirstOrDefault();
            if (best.Rule is not null)
                result.Add(new EarnedIncentive(bill.LedgerEntryId, bill.Number, bill.BillDate, bill.Settled.On, $"{best.Rule.Name} for bill {bill.Number}", best.Amount));
        }
        return result;
    }

    /// <summary>
    /// The last day a bill can be paid and still earn the incentive. A bill made later than that, because its due date is
    /// close, can still be paid early on the day it is dated. Months ahead is for money paid in advance, so it has no such day.
    /// </summary>
    public static DateOnly Deadline(EarlyPaymentRule rule, DateOnly billDate, DateOnly dueDate)
    {
        if (rule.Timing == EarlyPaymentTiming.MonthsAhead) return dueDate.AddMonths(-rule.Lead);
        var last = dueDate.AddDays(-rule.Lead);
        return last < billDate ? billDate : last;
    }

    /// <summary>What a rule gives for one paid bill: never more than its ceiling, nor than what was paid.</summary>
    public static decimal Price(EarlyPaymentRule rule, decimal water, decimal paid)
    {
        var amount = rule.Method == EarlyPaymentMethod.Percent ? Math.Round(water * rule.Value / 100m, 2, MidpointRounding.AwayFromZero) : rule.Value;
        return Math.Min(Math.Min(amount, rule.MaxAmount ?? amount), paid);
    }
}
