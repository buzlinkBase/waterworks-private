using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Core.Documents;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Deposits;

/// <summary>
/// The deposit of one connection, or one held from before Water Works (no application number). <see cref="Status"/>: NotPaid (still owed, all or part), Held, Waived (never paid,
/// so nothing is held) or Returned (the account was closed: used for what it owed, the rest given back).
/// </summary>
/// <param name="Id">Of the application, or of the deposit brought in.</param>
/// <param name="ChargedOn">When it was charged; when it was received, for one brought in.</param>
public sealed record DepositRow(Guid Id, Guid ConsumerId, string AccountNo, string ConsumerName, string RouteName, string? ApplicationNumber, string? ReceiptNo, string Description,
    DateOnly? ChargedOn, decimal Amount, decimal Waived, decimal Held, decimal Applied, decimal Refunded, DateOnly? ReturnedOn, string Status);

/// <summary>
/// What one consumer's ledger holds in advance now: paid or credited beyond every charge. It is not a deposit: the next
/// bills use it by themselves. <see cref="LastPaidOn"/> and <see cref="LastReceiptNo"/> are of the last payment that
/// left some over; empty when it all came from a credit memo or an opening balance.
/// </summary>
public sealed record AdvanceRow(Guid ConsumerId, string AccountNo, string ConsumerName, string RouteName, decimal Held, DateOnly? LastPaidOn, string? LastReceiptNo);

public sealed record DepositReport(decimal TotalHeld, decimal TotalNotPaid, IReadOnlyList<DepositRow> Rows, decimal TotalAdvance, IReadOnlyList<AdvanceRow> Advances);

public interface IDepositService
{
    Task<DepositReport> GetAsync(CancellationToken token);
    Task<byte[]> ExportAsync(CancellationToken token);
    Task<byte[]> ExportAdvancesAsync(CancellationToken token);
    Task RemoveAsync(Guid id, CancellationToken token);
}

public sealed class DepositService(IUnitOfWorkService uow, TimeProvider clock) : IDepositService
{
    private readonly WaterWorksContext db = uow.Context;

    public async Task<DepositReport> GetAsync(CancellationToken token)
    {
        var rows = await ReadAsync(db, null, token);
        var advances = await AdvancesAsync(token);
        return new DepositReport(rows.Sum(r => r.Held), rows.Where(r => r.Status == "NotPaid").Sum(r => r.Amount - r.Waived - r.Held), rows, advances.Sum(a => a.Held), advances);
    }

    private async Task<IReadOnlyList<AdvanceRow>> AdvancesAsync(CancellationToken token)
    {
        var held = await db.LedgerEntries.AsNoTracking().GroupBy(l => l.ConsumerId)
            .Select(g => new { ConsumerId = g.Key, Held = g.Sum(l => l.Credit) - g.Sum(l => l.Debit) }).Where(x => x.Held > 0).ToDictionaryAsync(x => x.ConsumerId, x => x.Held, token);
        if (held.Count == 0) return [];

        var ids = held.Keys.ToList();
        var consumers = await db.Consumers.AsNoTracking().Where(c => ids.Contains(c.Id)).Select(c => new { c.Id, c.AccountNo, c.Name, Route = c.Route.Name }).ToListAsync(token);
        var last = (await db.Payments.AsNoTracking().Where(p => ids.Contains(p.ConsumerId) && p.PaymentState == PaymentStatus.Posted && p.AdvanceAmount > 0)
                .Select(p => new { p.ConsumerId, p.TransactionDate, p.CreatedAt, p.ReceiptNumber }).ToListAsync(token))
            .GroupBy(p => p.ConsumerId).ToDictionary(g => g.Key, g => g.OrderByDescending(p => p.TransactionDate).ThenByDescending(p => p.CreatedAt).First());
        return consumers.Select(c => new AdvanceRow(c.Id, c.AccountNo, c.Name, c.Route, held[c.Id], last.GetValueOrDefault(c.Id)?.TransactionDate, last.GetValueOrDefault(c.Id)?.ReceiptNumber))
            .OrderBy(a => a.ConsumerName).ThenBy(a => a.AccountNo).ToList();
    }

    public async Task<byte[]> ExportAdvancesAsync(CancellationToken token)
    {
        var rows = (await AdvancesAsync(token)).Select(a => (IReadOnlyList<object?>)[a.AccountNo, a.ConsumerName, a.RouteName, a.LastPaidOn, a.LastReceiptNo, a.Held]);
        return ListWorkbook.Create("Advance payments", $"Held in advance as of {LocalClock.Today(clock):yyyy-MM-dd}",
            ["Account no.", "Consumer", "Route", "Last advance payment", "Receipt no.", "Held in advance"], rows);
    }

    public async Task<byte[]> ExportAsync(CancellationToken token)
    {
        var rows = (await GetAsync(token)).Rows.Select(r => (IReadOnlyList<object?>)[r.AccountNo, r.ConsumerName, r.RouteName, r.Description, r.ApplicationNumber ?? "Before Water Works", r.ReceiptNo, r.ChargedOn,
            r.Amount, r.Waived, r.Held, r.Applied, r.Refunded, r.ReturnedOn, r.Status == "NotPaid" ? "Not paid" : r.Status]);
        return ListWorkbook.Create("Deposits", $"Deposits as of {LocalClock.Today(clock):yyyy-MM-dd}",
            ["Account no.", "Consumer", "Route", "Deposit", "Application", "Old receipt no.", "Charged or received on", "Amount", "Waived", "Held now", "Used for unpaid bills", "Given back", "Returned on", "Status"], rows);
    }

    /// <summary>Only one that was brought in by a file: the others follow their application.</summary>
    public async Task RemoveAsync(Guid id, CancellationToken token)
    {
        var deposit = await db.ConsumerDeposits.FirstOrDefaultAsync(d => d.Id == id, token) ?? throw new NotFoundException("The deposit");
        if (await db.AccountClosures.AnyAsync(c => c.ConsumerId == deposit.ConsumerId, token)) throw new RuleException("The account is closed and this deposit was already returned.");
        db.ConsumerDeposits.Remove(deposit);
        await uow.CommitChangesAsync("", token);
    }

    /// <summary>What is held for one consumer. Closing an account uses this, so it gives back what the list says.</summary>
    internal static async Task<decimal> HeldAsync(WaterWorksContext db, Guid consumerId, CancellationToken token) =>
        (await ReadAsync(db, consumerId, token)).Sum(r => r.Held);

    internal static async Task<IReadOnlyList<DepositRow>> ReadAsync(WaterWorksContext db, Guid? consumerId, CancellationToken token)
    {
        // Charged when the application is approved, which is also when the account exists.
        var apps = await db.ServiceApplications.AsNoTracking().Include(a => a.Fees).Include(a => a.Consumer!).ThenInclude(c => c.Route)
            .Where(a => a.ConsumerId != null && (consumerId == null || a.ConsumerId == consumerId) && a.Fees.Any(f => f.IsDeposit && f.Amount > 0)
                && (a.ApplicationState == ApplicationStatus.Approved || a.ApplicationState == ApplicationStatus.Installed || a.ApplicationState == ApplicationStatus.Completed))
            .ToListAsync(token);
        var broughtIn = await db.ConsumerDeposits.AsNoTracking().Include(d => d.Consumer).ThenInclude(c => c.Route).Where(d => consumerId == null || d.ConsumerId == consumerId).ToListAsync(token);
        if (apps.Count == 0 && broughtIn.Count == 0) return [];

        var consumers = apps.Select(a => a.ConsumerId!.Value).Concat(broughtIn.Select(d => d.ConsumerId)).Distinct().ToList();
        var memoIds = apps.SelectMany(a => a.Fees).Where(f => f.WaiverAdjustmentId != null).Select(f => f.WaiverAdjustmentId!.Value).Distinct().ToList();
        var memos = await db.Adjustments.AsNoTracking().Where(x => memoIds.Contains(x.Id) && x.AdjustmentState == AdjustmentStatus.Approved).ToDictionaryAsync(x => x.Id, x => x.Amount, token);
        var closures = (await db.AccountClosures.AsNoTracking().Where(x => consumers.Contains(x.ConsumerId)).ToListAsync(token)).GroupBy(x => x.ConsumerId).ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.CreatedAt).First());
        var charges = apps.SelectMany(a => a.Fees).Where(f => f.IsDeposit && f.LedgerEntryId != null).Select(f => f.LedgerEntryId!.Value).ToList();
        var chargedOn = await db.LedgerEntries.AsNoTracking().Where(l => charges.Contains(l.Id)).ToDictionaryAsync(l => l.Id, l => l.EntryDate, token);

        // The meter goes in only once the fees are settled, so only an approved application can still owe some.
        var unsettled = apps.Where(a => a.ApplicationState == ApplicationStatus.Approved).Select(a => a.ConsumerId!.Value).ToList();
        var ledgers = (await db.LedgerEntries.AsNoTracking().Where(l => unsettled.Contains(l.ConsumerId))
            .Select(l => new { l.ConsumerId, Row = new LedgerRow(l.Id, l.EntryDate, l.CreatedAt, l.Kind, l.Description, l.Reference, l.Debit, l.Credit, l.ReversesEntryId) }).ToListAsync(token)).ToLookup(l => l.ConsumerId, l => l.Row);

        var rows = new List<DepositRow>();
        foreach (var a in apps)
        {
            var id = a.ConsumerId!.Value;
            var deposits = a.Fees.Where(f => f.IsDeposit && f.Amount > 0).ToList();
            var amount = deposits.Sum(f => f.Amount);
            var waived = WaivedDeposit(a.Fees, memos);
            var open = 0m;
            if (a.ApplicationState == ApplicationStatus.Approved)
            {
                // The fees and the deposit are charged together: a part payment counts for the fees first, the deposit last.
                var ids = a.Fees.Select(f => f.LedgerEntryId).ToHashSet();
                open = Math.Min(amount - waived, Receivables.Compute(id, ledgers[id].ToList()).OpenItems.Where(i => ids.Contains(i.LedgerEntryId)).Sum(i => i.Open));
            }
            var paid = Math.Max(0, amount - waived - open);
            var status = open > 0 ? "NotPaid" : paid > 0 ? "Held" : "Waived";
            rows.Add(new DepositRow(a.Id, id, a.Consumer!.AccountNo, a.Consumer.Name, a.Consumer.Route.Name, a.ApplicationNumber, null, string.Join(", ", deposits.Select(f => f.Description)),
                deposits.Select(f => f.LedgerEntryId is { } l && chargedOn.TryGetValue(l, out var on) ? on : (DateOnly?)null).Max(),
                amount, waived, paid, 0, 0, null, status));
        }
        rows.AddRange(broughtIn.Select(d => new DepositRow(d.Id, d.ConsumerId, d.Consumer.AccountNo, d.Consumer.Name, d.Consumer.Route.Name, null, d.ReceiptNo, d.Description,
            d.ReceivedOn, d.Amount, 0, d.Amount, 0, 0, null, "Held")));
        return rows.GroupBy(r => r.ConsumerId).SelectMany(g => closures.TryGetValue(g.Key, out var closure) ? Returned(g.ToList(), closure) : g).OrderBy(r => r.ConsumerName).ThenBy(r => r.AccountNo).ToList();
    }

    /// <summary>An account closes once for all its deposits: what it used and gave back is spread over them, in order.</summary>
    private static IEnumerable<DepositRow> Returned(List<DepositRow> rows, AccountClosure closure)
    {
        var (applied, refunded) = (closure.DepositApplied, closure.DepositRefunded);
        for (var i = 0; i < rows.Count; i++)
        {
            // The last one takes what is left, so the rows always add up to the closing.
            var last = i == rows.Count - 1;
            var used = last ? applied : Math.Min(applied, rows[i].Held);
            var back = last ? refunded : Math.Min(refunded, rows[i].Held - used);
            (applied, refunded) = (applied - used, refunded - back);
            yield return rows[i] with { Held = 0, Applied = used, Refunded = back, ReturnedOn = closure.ClosedOn, Status = "Returned" };
        }
    }

    /// <summary>
    /// The part of approved waivers that took away deposits. A memo may cover fees and deposits together, for less than
    /// their total when some was paid: it counts against the fees first, so what the consumer did pay stays their deposit.
    /// </summary>
    private static decimal WaivedDeposit(IEnumerable<ServiceApplicationFee> fees, Dictionary<Guid, decimal> memos) =>
        fees.Where(f => f.WaiverAdjustmentId is { } id && memos.ContainsKey(id)).GroupBy(f => f.WaiverAdjustmentId!.Value)
            .Sum(g => Math.Clamp(memos[g.Key] - g.Where(f => !f.IsDeposit).Sum(f => f.Amount), 0, g.Where(f => f.IsDeposit).Sum(f => f.Amount)));
}
