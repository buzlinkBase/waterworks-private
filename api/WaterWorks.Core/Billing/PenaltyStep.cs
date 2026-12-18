using Microsoft.EntityFrameworkCore;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Billing;

/// <summary>A penalty already worked out for one overdue bill, ready to be a line of the new bill.</summary>
public sealed record PenaltyInput(Guid SourceLedgerEntryId, string Description, decimal Amount);

/// <summary>Adds the penalties on overdue earlier bills as lines of this bill.</summary>
public sealed class PenaltyStep : IBillStep
{
    public void Apply(BillContext context)
    {
        foreach (var p in context.Input.Penalties ?? [])
            context.Lines.Add(new ComputedLine(BillLineKind.Penalty, p.Description, 1, p.Amount, p.Amount, p.SourceLedgerEntryId));
    }
}

/// <summary>
/// Works out the penalties of a set of consumers for their next bill. An earlier bill is overdue when the new
/// bill date is past its penalty date plus the grace days and some of it is still unpaid (from the ledger, the
/// same oldest-first rule the cashier uses). Under a once-only rule a bill is penalised once; under a repeating
/// rule again at each run. The cap limits all penalties on one bill together. Only posted bills count, so
/// making the bills again never doubles a penalty.
/// </summary>
public sealed class PenaltyBook
{
    private readonly PenaltyRule? _rule;
    private readonly Dictionary<Guid, List<Overdue>> _overdue;
    private readonly Dictionary<Guid, ConsumerDue> _dues;
    private readonly Dictionary<Guid, LedgerRow> _entries;
    private readonly Dictionary<Guid, decimal> _assessed;

    private sealed record Overdue(string BillNumber, DateOnly PenaltyDate);

    private PenaltyBook(PenaltyRule? rule, Dictionary<Guid, List<Overdue>> overdue, Dictionary<Guid, ConsumerDue> dues, Dictionary<Guid, LedgerRow> entries, Dictionary<Guid, decimal> assessed)
    {
        _rule = rule; _overdue = overdue; _dues = dues; _entries = entries; _assessed = assessed;
    }

    public static PenaltyBook None => new(null, [], [], [], []);

    public static async Task<PenaltyBook> LoadAsync(WaterWorksContext db, IReadOnlyCollection<Guid> consumerIds, DateOnly latestBillDate, CancellationToken token)
    {
        var rule = await db.PenaltyRules.AsNoTracking().FirstOrDefaultAsync(token);
        if (rule is not { IsEnabled: true }) return None;

        // Bills that could be overdue by the latest bill date; the exact test is made per consumer, by their own bill date.
        var cutoff = latestBillDate.AddDays(-rule.GraceDays);
        var holdDisputed = (await WaterWorks.Core.Disputes.DisputeService.ReadRulesAsync(db, token)).HoldPenalty;
        var bills = await db.Bills.AsNoTracking()
            .Where(b => consumerIds.Contains(b.ConsumerId) && b.BillState != BillStatus.Draft && b.BillNumber != null && b.PenaltyDate < cutoff)
            .Where(b => !holdDisputed || !db.BillDisputes.Any(d => d.BillId == b.Id && d.DisputeState == DisputeStatus.Open))
            .Select(b => new { b.ConsumerId, BillNumber = b.BillNumber!, b.PenaltyDate }).ToListAsync(token);
        var overdue = bills.GroupBy(b => b.ConsumerId).ToDictionary(g => g.Key, g => g.Select(b => new Overdue(b.BillNumber, b.PenaltyDate)).ToList());
        var candidates = overdue.Keys.ToList();
        if (candidates.Count == 0) return new PenaltyBook(rule, overdue, [], [], []);

        var rows = await db.LedgerEntries.AsNoTracking().Where(l => candidates.Contains(l.ConsumerId))
            .Select(l => new { l.ConsumerId, Row = new LedgerRow(l.Id, l.EntryDate, l.CreatedAt, l.Kind, l.Description, l.Reference, l.Debit, l.Credit, l.ReversesEntryId) }).ToListAsync(token);
        var dues = rows.GroupBy(r => r.ConsumerId).ToDictionary(g => g.Key, g => Receivables.Compute(g.Key, g.Select(r => r.Row).ToList()));
        var entries = rows.ToDictionary(r => r.Row.Id, r => r.Row);

        var assessed = (await db.BillLines.AsNoTracking()
            .Where(l => l.Kind == BillLineKind.Penalty && l.SourceLedgerEntryId != null && candidates.Contains(l.Bill.ConsumerId) && l.Bill.BillState != BillStatus.Draft)
            .Select(l => new { Source = l.SourceLedgerEntryId!.Value, l.Amount }).ToListAsync(token))
            .GroupBy(x => x.Source).ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));
        return new PenaltyBook(rule, overdue, dues, entries, assessed);
    }

    public IReadOnlyList<PenaltyInput> For(Guid consumerId, DateOnly billDate)
    {
        if (_rule is null || !_overdue.TryGetValue(consumerId, out var late) || !_dues.TryGetValue(consumerId, out var due)) return [];

        var result = new List<PenaltyInput>();
        foreach (var item in due.OpenItems)
        {
            if (!_entries.TryGetValue(item.LedgerEntryId, out var entry) || entry.Kind != LedgerEntryKind.Bill) continue;
            var bill = late.FirstOrDefault(b => b.BillNumber == entry.Reference);
            if (bill is null || billDate <= bill.PenaltyDate.AddDays(_rule.GraceDays)) continue;

            var before = _assessed.GetValueOrDefault(item.LedgerEntryId);
            if (_rule.Recurrence == PenaltyRecurrence.Once && before > 0) continue;

            var amount = _rule.Method == PenaltyMethod.Percent
                ? Math.Round(item.Open * _rule.Value / 100m, 2, MidpointRounding.AwayFromZero)
                : _rule.Value;
            if (_rule.CapPercent is { } cap) amount = Math.Min(amount, Math.Round(item.Charged * cap / 100m, 2, MidpointRounding.AwayFromZero) - before);
            if (amount <= 0) continue;

            var basis = _rule.Method == PenaltyMethod.Percent ? $"{_rule.Value:0.##}% of {item.Open:N2} unpaid" : "late payment";
            result.Add(new PenaltyInput(item.LedgerEntryId, $"Penalty on bill {bill.BillNumber} ({basis})", amount));
        }
        return result;
    }
}
