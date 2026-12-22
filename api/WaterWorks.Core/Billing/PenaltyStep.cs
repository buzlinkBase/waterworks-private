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
/// is overdue for a type when the new bill date is past its penalty date plus that type's grace days and some of
/// it is still unpaid (from the ledger, the same oldest-first rule the cashier uses). Under a once-only type a bill
/// is penalised once; under a repeating one again at each run. A type's cap limits all its penalties on one bill
/// together. A type applies only inside its dates and to its classification. Only posted bills count, so making
/// the bills again never doubles a penalty.
/// </summary>
public sealed class PenaltyBook
{
    private readonly IReadOnlyList<PenaltyRule> _rules;
    private readonly Dictionary<Guid, List<Overdue>> _overdue;
    private readonly Dictionary<Guid, ConsumerDue> _dues;
    private readonly Dictionary<Guid, LedgerRow> _entries;
    private readonly Dictionary<(Guid Rule, Guid Source), decimal> _assessed;

    private sealed record Overdue(string BillNumber, DateOnly PenaltyDate);

    private PenaltyBook(IReadOnlyList<PenaltyRule> rules, Dictionary<Guid, List<Overdue>> overdue, Dictionary<Guid, ConsumerDue> dues, Dictionary<Guid, LedgerRow> entries, Dictionary<(Guid, Guid), decimal> assessed)
    {
        _rules = rules; _overdue = overdue; _dues = dues; _entries = entries; _assessed = assessed;
    }

    public static PenaltyBook None => new([], [], [], [], []);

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
            .Select(b => new { b.ConsumerId, BillNumber = b.BillNumber!, b.PenaltyDate }).ToListAsync(token);
        var overdue = bills.GroupBy(b => b.ConsumerId).ToDictionary(g => g.Key, g => g.Select(b => new Overdue(b.BillNumber, b.PenaltyDate)).ToList());
        var candidates = overdue.Keys.ToList();
        if (candidates.Count == 0) return new PenaltyBook(rules, overdue, [], [], []);

        var rows = await db.LedgerEntries.AsNoTracking().Where(l => candidates.Contains(l.ConsumerId))
            .Select(l => new { l.ConsumerId, Row = new LedgerRow(l.Id, l.EntryDate, l.CreatedAt, l.Kind, l.Description, l.Reference, l.Debit, l.Credit, l.ReversesEntryId) }).ToListAsync(token);
        var dues = rows.GroupBy(r => r.ConsumerId).ToDictionary(g => g.Key, g => Receivables.Compute(g.Key, g.Select(r => r.Row).ToList()));
        var entries = rows.ToDictionary(r => r.Row.Id, r => r.Row);

        var firstRule = rules[0].Id;
        var assessed = (await db.BillLines.AsNoTracking()
            .Where(l => l.Kind == BillLineKind.Penalty && l.SourceLedgerEntryId != null && candidates.Contains(l.Bill.ConsumerId) && l.Bill.BillState != BillStatus.Draft)
            .Select(l => new { l.PenaltyRuleId, Source = l.SourceLedgerEntryId!.Value, l.Amount }).ToListAsync(token))
            .GroupBy(x => (x.PenaltyRuleId ?? firstRule, x.Source)).ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));
        return new PenaltyBook(rules, overdue, dues, entries, assessed);
    }

    public IReadOnlyList<PenaltyInput> For(Guid consumerId, DateOnly billDate, Guid? classificationId = null)
    {
        if (_rules.Count == 0 || !_overdue.TryGetValue(consumerId, out var late) || !_dues.TryGetValue(consumerId, out var due)) return [];

        var result = new List<PenaltyInput>();
        foreach (var rule in _rules)
        {
            if (rule.EffectiveFrom > billDate || rule.EffectiveTo < billDate) continue;
            if (rule.ClassificationId is { } only && only != classificationId) continue;

            foreach (var item in due.OpenItems)
            {
                if (!_entries.TryGetValue(item.LedgerEntryId, out var entry) || entry.Kind != LedgerEntryKind.Bill) continue;
                var bill = late.FirstOrDefault(b => b.BillNumber == entry.Reference);
                if (bill is null || billDate <= bill.PenaltyDate.AddDays(rule.GraceDays)) continue;

                var before = _assessed.GetValueOrDefault((rule.Id, item.LedgerEntryId));
                if (rule.Recurrence == PenaltyRecurrence.Once && before > 0) continue;

                if (Price(rule, item.Open, item.Charged, before, bill.BillNumber) is { } priced)
                    result.Add(new PenaltyInput(item.LedgerEntryId, priced.Description, priced.Amount, rule.Id));
            }
        }
        return result;
    }

    /// <summary>
    /// What one penalty type charges on one overdue bill, or null when it charges nothing: the amount from the
    /// unpaid part, then the type's floor and ceiling, then the cap (which also counts what earlier bills of this
    /// type already charged on it). Also what the setup page's preview uses, so it can't differ from a real bill.
    /// </summary>
    public static (decimal Amount, string Description)? Price(PenaltyRule rule, decimal open, decimal charged, decimal alreadyCharged, string billNumber)
    {
        var amount = rule.Method == PenaltyMethod.Percent
            ? Math.Round(open * rule.Value / 100m, 2, MidpointRounding.AwayFromZero)
            : rule.Value;
        if (rule.MinAmount is { } floor) amount = Math.Max(amount, floor);
        if (rule.MaxAmount is { } ceiling) amount = Math.Min(amount, ceiling);
        if (rule.CapPercent is { } cap) amount = Math.Min(amount, Math.Round(charged * cap / 100m, 2, MidpointRounding.AwayFromZero) - alreadyCharged);
        if (amount <= 0) return null;

        var basis = rule.Method == PenaltyMethod.Percent ? $"{rule.Value:0.##}% of {open:N2} unpaid" : "late payment";
        var description = LabelTemplate.Apply(rule.LabelTemplate ?? PenaltyRule.DefaultLabel,
            new Dictionary<string, string> { ["name"] = rule.Name, ["bill"] = billNumber, ["basis"] = basis });
        return (amount, description);
    }
}
