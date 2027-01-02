using Microsoft.EntityFrameworkCore;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Billing;

/// <summary>A penalty already worked out for one overdue bill, ready to be a line of the new bill.</summary>
public sealed record PenaltyInput(Guid SourceLedgerEntryId, string Description, decimal Amount, Guid? PenaltyRuleId = null);

/// <summary>Adds the penalties on overdue earlier bills as lines of this bill.</summary>
public sealed class PenaltyStep : IBillStep
{
    public void Apply(BillContext context)
    {
        foreach (var p in context.Input.Penalties ?? [])
            context.Lines.Add(new ComputedLine(BillLineKind.Penalty, p.Description, 1, p.Amount, p.Amount, p.SourceLedgerEntryId, p.PenaltyRuleId));
    }
}

/// <summary>
/// Works out the penalties of a set of consumers for their next bill, one penalty type at a time. An earlier bill
/// is overdue for a type when the new bill date is past its penalty date plus that type's grace days. The first bill
/// after that day charges what was unpaid at the end of it, also when it was paid since: paying late is charged like
/// not paying. Any other charge is on what is still unpaid (from the ledger, the same oldest-first rule the cashier uses). Under a once-only type a bill
/// is penalised once; under a repeating one again at each run. A type's cap limits all its penalties on one bill
/// together. A type applies only inside its dates and to its classification. Only posted bills count, so making
/// the bills again never doubles a penalty.
/// </summary>
public sealed class PenaltyBook
{
    private readonly IReadOnlyList<PenaltyRule> _rules;
    private readonly Dictionary<Guid, List<Overdue>> _overdue;
    private readonly Dictionary<Guid, ConsumerDue> _dues;
    private readonly Dictionary<Guid, List<LedgerRow>> _ledgers;
    private readonly ILookup<Guid, DateOnly> _billDates;
    private readonly Dictionary<(Guid Rule, Guid Source), decimal> _assessed;

    /// <param name="Disputed">It was disputed while disputes hold penalties: time spent on the dispute doesn't make its payment late.</param>
    private sealed record Overdue(string BillNumber, DateOnly PenaltyDate, bool Disputed);

    private PenaltyBook(IReadOnlyList<PenaltyRule> rules, Dictionary<Guid, List<Overdue>> overdue, Dictionary<Guid, ConsumerDue> dues, Dictionary<Guid, List<LedgerRow>> ledgers, ILookup<Guid, DateOnly> billDates, Dictionary<(Guid, Guid), decimal> assessed)
    {
        _rules = rules; _overdue = overdue; _dues = dues; _ledgers = ledgers; _billDates = billDates; _assessed = assessed;
    }

    private static readonly ILookup<Guid, DateOnly> NoDates = Array.Empty<(Guid Consumer, DateOnly Date)>().ToLookup(x => x.Consumer, x => x.Date);

    public static PenaltyBook None => new([], [], [], [], NoDates, []);

    public static async Task<PenaltyBook> LoadAsync(WaterWorksContext db, IReadOnlyCollection<Guid> consumerIds, DateOnly latestBillDate, CancellationToken token)
    {
        var rules = await db.PenaltyRules.AsNoTracking().Where(r => r.IsEnabled).OrderBy(r => r.SortOrder).ThenBy(r => r.Name).ToListAsync(token);
        if (rules.Count == 0) return None;

        // Bills that could be overdue by the latest bill date for some type; the exact test is made per type and consumer.
        var cutoff = latestBillDate.AddDays(-rules.Min(r => r.GraceDays));
        var holdDisputed = (await WaterWorks.Core.Disputes.DisputeService.ReadRulesAsync(db, token)).HoldPenalty;
        var bills = await db.Bills.AsNoTracking()
            .Where(b => consumerIds.Contains(b.ConsumerId) && b.BillState != BillStatus.Draft && b.BillNumber != null && b.PenaltyDate < cutoff)
            .Where(b => !holdDisputed || !db.BillDisputes.Any(d => d.BillId == b.Id && d.DisputeState == DisputeStatus.Open))
            .Select(b => new { b.ConsumerId, BillNumber = b.BillNumber!, b.PenaltyDate, Disputed = holdDisputed && db.BillDisputes.Any(d => d.BillId == b.Id) }).ToListAsync(token);
        var overdue = bills.GroupBy(b => b.ConsumerId).ToDictionary(g => g.Key, g => g.Select(b => new Overdue(b.BillNumber, b.PenaltyDate, b.Disputed)).ToList());
        var candidates = overdue.Keys.ToList();
        if (candidates.Count == 0) return new PenaltyBook(rules, overdue, [], [], NoDates, []);

        var rows = await db.LedgerEntries.AsNoTracking().Where(l => candidates.Contains(l.ConsumerId))
            .Select(l => new { l.ConsumerId, Row = new LedgerRow(l.Id, l.EntryDate, l.CreatedAt, l.Kind, l.Description, l.Reference, l.Debit, l.Credit, l.ReversesEntryId) }).ToListAsync(token);
        var ledgers = rows.GroupBy(r => r.ConsumerId).ToDictionary(g => g.Key, g => g.Select(r => r.Row).ToList());
        var dues = ledgers.ToDictionary(l => l.Key, l => Receivables.Compute(l.Key, l.Value));
        var billDates = (await db.Bills.AsNoTracking().Where(b => candidates.Contains(b.ConsumerId) && b.BillState != BillStatus.Draft)
            .Select(b => new { b.ConsumerId, b.BillDate }).ToListAsync(token)).ToLookup(b => b.ConsumerId, b => b.BillDate);

        var firstRule = rules[0].Id;
        var assessed = (await db.BillLines.AsNoTracking()
            .Where(l => l.Kind == BillLineKind.Penalty && l.SourceLedgerEntryId != null && candidates.Contains(l.Bill.ConsumerId) && l.Bill.BillState != BillStatus.Draft)
            .Select(l => new { l.PenaltyRuleId, Source = l.SourceLedgerEntryId!.Value, l.Amount }).ToListAsync(token))
            .GroupBy(x => (x.PenaltyRuleId ?? firstRule, x.Source)).ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));
        return new PenaltyBook(rules, overdue, dues, ledgers, billDates, assessed);
    }

    public IReadOnlyList<PenaltyInput> For(Guid consumerId, DateOnly billDate, Guid? classificationId = null)
    {
        if (_rules.Count == 0 || !_overdue.TryGetValue(consumerId, out var late) || !_dues.TryGetValue(consumerId, out var due)) return [];

        var ledger = _ledgers[consumerId];
        var stillOpen = due.OpenItems.ToDictionary(i => i.LedgerEntryId, i => i.Open);
        var entries = ledger.Where(l => l.Kind == LedgerEntryKind.Bill && l.Debit > 0).OrderBy(l => l.EntryDate).ThenBy(l => l.CreatedAt).ThenBy(l => l.Id).ToList();

        var result = new List<PenaltyInput>();
        foreach (var rule in _rules)
        {
            if (rule.EffectiveFrom > billDate || rule.EffectiveTo < billDate) continue;
            if (rule.ClassificationId is { } only && only != classificationId) continue;

            foreach (var entry in entries)
            {
                var bill = late.FirstOrDefault(b => b.BillNumber == entry.Reference);
                var lastDay = bill?.PenaltyDate.AddDays(rule.GraceDays);
                if (bill is null || billDate <= lastDay) continue;

                var before = _assessed.GetValueOrDefault((rule.Id, entry.Id));
                if (rule.Recurrence == PenaltyRecurrence.Once && before > 0) continue;

                var open = stillOpen.GetValueOrDefault(entry.Id);
                // Only the first bill after the last day looks back, so bills paid late long ago are never charged now.
                var first = before == 0 && !_billDates[consumerId].Any(d => d > lastDay && d < billDate);
                var unpaid = first && !bill.Disputed ? UnpaidAfter(consumerId, ledger, entry.Id, lastDay!.Value) : open;

                if (unpaid > 0 && Price(rule, unpaid, entry.Debit, before, bill.BillNumber, paidLate: open == 0) is { } priced)
                    result.Add(new PenaltyInput(entry.Id, priced.Description, priced.Amount, rule.Id));
            }
        }
        return result;
    }

    /// <summary>
    /// What was unpaid of a charge at the end of a day: the ledger without the payments dated later. Everything else stays,
    /// so a bill corrected by a memo or removed later is not charged for the part that was never owed.
    /// </summary>
    private static decimal UnpaidAfter(Guid consumerId, IReadOnlyList<LedgerRow> ledger, Guid entryId, DateOnly day) =>
        Receivables.Compute(consumerId, ledger.Where(l => l.Kind != LedgerEntryKind.Payment || l.EntryDate <= day).ToList())
            .OpenItems.FirstOrDefault(i => i.LedgerEntryId == entryId)?.Open ?? 0m;

    /// <summary>
    /// What one penalty type charges on one overdue bill, or null when it charges nothing: the amount from the
    /// unpaid part, then the type's floor and ceiling, then the cap (which also counts what earlier bills of this
    /// type already charged on it). Also what the setup page's preview uses, so it can't differ from a real bill.
    /// </summary>
    public static (decimal Amount, string Description)? Price(PenaltyRule rule, decimal open, decimal charged, decimal alreadyCharged, string billNumber, bool paidLate = false)
    {
        var amount = rule.Method == PenaltyMethod.Percent
            ? Math.Round(open * rule.Value / 100m, 2, MidpointRounding.AwayFromZero)
            : rule.Value;
        if (rule.MinAmount is { } floor) amount = Math.Max(amount, floor);
        if (rule.MaxAmount is { } ceiling) amount = Math.Min(amount, ceiling);
        if (rule.CapPercent is { } cap) amount = Math.Min(amount, Math.Round(charged * cap / 100m, 2, MidpointRounding.AwayFromZero) - alreadyCharged);
        if (amount <= 0) return null;

        var basis = rule.Method == PenaltyMethod.Percent ? $"{rule.Value:0.##}% of {open:N2} {(paidLate ? "paid late" : "unpaid")}" : "late payment";
        var description = LabelTemplate.Apply(rule.LabelTemplate ?? PenaltyRule.DefaultLabel,
            new Dictionary<string, string> { ["name"] = rule.Name, ["bill"] = billNumber, ["basis"] = basis });
        return (amount, description);
    }
}
