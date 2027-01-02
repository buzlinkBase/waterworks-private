using Microsoft.EntityFrameworkCore;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Billing;

/// <summary>
/// What the statement tells the consumer about the next bill: what is added to it when this one is paid late, and what
/// comes off it when this one is paid early. Neither is part of this bill's total.
/// </summary>
/// <param name="LateAfter">The last day to pay before the late charge. Null: there is no late charge.</param>
/// <param name="EarlyUntil">The last day to pay and still earn the discount. Null: there is none.</param>
/// <param name="EarlyCredited">What was credited since the last bill was posted, for bills paid early. This bill's opening balance already counts it.</param>
/// <param name="EarlyCreditedFor">The months of the bills that earned it.</param>
public sealed record BillRemarks(decimal LateCharge, DateOnly? LateAfter, decimal EarlyDiscount, DateOnly? EarlyUntil, decimal EarlyCredited = 0m, string? EarlyCreditedFor = null)
{
    public static readonly BillRemarks None = new(0m, null, 0m, null);
}

/// <summary>Works out the remarks of bills from the location's penalties and early payment incentives, with the same prices the next bill run uses.</summary>
public sealed class BillRemarksBook
{
    private sealed record Payer(Guid ClassificationId, bool PenaltyExempt);
    private sealed record Credit(DateTime SavedAt, decimal Amount, string? Month);
    private sealed record Posting(DateTime SavedAt, string? BillNumber);

    private readonly IReadOnlyList<PenaltyRule> _penalties;
    private readonly IReadOnlyList<EarlyPaymentRule> _incentives;
    private readonly Dictionary<Guid, Payer> _payers;
    private readonly ILookup<Guid, Credit> _credits;
    private readonly ILookup<Guid, Posting> _postings;

    private BillRemarksBook(IReadOnlyList<PenaltyRule> penalties, IReadOnlyList<EarlyPaymentRule> incentives, Dictionary<Guid, Payer> payers, ILookup<Guid, Credit> credits, ILookup<Guid, Posting> postings)
    {
        _penalties = penalties; _incentives = incentives; _payers = payers; _credits = credits; _postings = postings;
    }

    public static async Task<BillRemarksBook> LoadAsync(WaterWorksContext db, IReadOnlyCollection<Guid> consumerIds, CancellationToken token)
    {
        var standing = db.LedgerEntries.AsNoTracking().Where(l => consumerIds.Contains(l.ConsumerId) && !db.LedgerEntries.Any(r => r.ReversesEntryId == l.Id));
        var credits = await standing.Where(l => l.Kind == LedgerEntryKind.EarlyPayment).OrderBy(l => l.CreatedAt).Select(l => new { l.ConsumerId, l.CreatedAt, l.Credit, l.Reference }).ToListAsync(token);
        // Only a credit needs them: most consumers have none.
        var rewarded = credits.Select(c => c.ConsumerId).Distinct().ToList();
        var postings = await standing.Where(l => rewarded.Contains(l.ConsumerId) && (l.Kind == LedgerEntryKind.Bill || l.Kind == LedgerEntryKind.Penalty))
            .Select(l => new { l.ConsumerId, l.CreatedAt, l.Reference }).ToListAsync(token);
        var numbers = credits.Where(c => c.Reference != null).Select(c => c.Reference!).Distinct().ToList();
        var months = (await db.Bills.AsNoTracking().Where(b => rewarded.Contains(b.ConsumerId) && b.BillNumber != null && numbers.Contains(b.BillNumber))
            .Select(b => new { Number = b.BillNumber!, b.BillingPeriod.Name }).ToListAsync(token)).ToDictionary(b => b.Number, b => b.Name);

        return new BillRemarksBook(
            await db.PenaltyRules.AsNoTracking().Where(r => r.IsEnabled).ToListAsync(token),
            await db.EarlyPaymentRules.AsNoTracking().Where(r => r.IsEnabled).ToListAsync(token),
            await db.Consumers.AsNoTracking().Where(c => consumerIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => new Payer(c.ClassificationId, c.PenaltyExempt), token),
            credits.ToLookup(c => c.ConsumerId, c => new Credit(c.CreatedAt, c.Credit, c.Reference is { } n ? months.GetValueOrDefault(n) : null)),
            postings.ToLookup(p => p.ConsumerId, p => new Posting(p.CreatedAt, p.Reference)));
    }

    public BillRemarks For(Bill bill)
    {
        if (!_payers.TryGetValue(bill.ConsumerId, out var payer)) return BillRemarks.None;

        // Penalties are their own entry in the ledger: neither rule is worked out from them.
        var charges = bill.CurrentCharges - bill.Lines.Where(l => l.Kind == BillLineKind.Penalty).Sum(l => l.Amount);
        var (late, after) = payer.PenaltyExempt ? (0m, null) : Late(bill, payer, charges);
        var (early, until) = Early(bill, payer, charges);
        var credited = CountedBy(bill);
        var months = credited.Where(c => c.Month is not null).Select(c => c.Month!).Distinct().ToList();
        return new BillRemarks(late, after, early, until, credited.Sum(c => c.Amount), months.Count == 0 ? null : string.Join(", ", months));
    }

    /// <summary>
    /// The credits in this bill's opening balance that no earlier bill had: those saved after the last posting and before this
    /// bill's balance was read. By when they were saved, not by their dates: a bill made ahead is dated after the day it is paid.
    /// </summary>
    private List<Credit> CountedBy(Bill bill)
    {
        if (!_credits.Contains(bill.ConsumerId)) return [];
        var postings = _postings[bill.ConsumerId].ToList();
        var own = postings.Where(p => bill.BillNumber is not null && p.BillNumber == bill.BillNumber).Select(p => (DateTime?)p.SavedAt).Min();
        // A draft's balance was read when its lines were made.
        var readAt = own ?? bill.Lines.Select(l => (DateTime?)l.CreatedAt).Max() ?? DateTime.MaxValue;
        var last = postings.Where(p => p.SavedAt < readAt && (bill.BillNumber is null || p.BillNumber != bill.BillNumber)).Select(p => p.SavedAt).DefaultIfEmpty(DateTime.MinValue).Max();
        return _credits[bill.ConsumerId].Where(c => c.SavedAt > last && c.SavedAt < readAt).ToList();
    }

    private (decimal Amount, DateOnly? After) Late(Bill bill, Payer payer, decimal charges)
    {
        var open = Math.Min(charges, BillTotal.ToPay(bill.TotalDue));
        if (open <= 0) return (0m, null);

        // A penalty is judged on the date of the bill that carries it: the next one, a month on.
        var nextBill = bill.BillDate.AddMonths(1);
        var total = 0m;
        DateOnly? after = null;
        foreach (var rule in _penalties)
        {
            if (rule.EffectiveFrom > nextBill || rule.EffectiveTo < nextBill) continue;
            if (rule.ClassificationId is { } only && only != payer.ClassificationId) continue;
            if (PenaltyBook.Price(rule, open, charges, 0m, bill.BillNumber ?? string.Empty) is not { } priced) continue;
            total += priced.Amount;
            var last = bill.PenaltyDate.AddDays(rule.GraceDays);
            if (after is null || last < after) after = last;
        }
        return (total, after);
    }

    private (decimal Amount, DateOnly? Until) Early(Bill bill, Payer payer, decimal charges)
    {
        var water = bill.Lines.Where(l => l.Kind is BillLineKind.Water or BillLineKind.Discount).Sum(l => l.Amount);
        // Months ahead: its last day is before the bill is dated, so paying this statement can't earn it.
        var best = _incentives.Where(r => r.ClassificationId is null || r.ClassificationId == payer.ClassificationId)
            .Where(r => r.EffectiveFrom <= bill.BillDate && (r.EffectiveTo is null || r.EffectiveTo >= bill.BillDate))
            .Select(r => (Until: EarlyPaymentBook.Deadline(r, bill.BillDate, bill.DueDate), Amount: EarlyPaymentBook.Price(r, water, charges)))
            .Where(x => x.Amount > 0 && x.Until >= bill.BillDate)
            .OrderByDescending(x => x.Amount).ThenByDescending(x => x.Until).FirstOrDefault();
        return best.Amount > 0 ? (best.Amount, best.Until) : (0m, null);
    }
}
