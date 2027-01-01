using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Adjustments;
using WaterWorks.Core.Common;
using WaterWorks.Core.Readings;
using WaterWorks.Domain.Entities;
using WaterWorks.Domain.Setup;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Disputes;

/// <summary>The memo asked for to settle a dispute. No number until it is approved.</summary>
public sealed record DisputeMemo(Guid Id, string Kind, decimal Amount, string Status, string? MemoNumber, string? DecisionReason);
/// <param name="CorrectedCharges">The bill's own charges (no previous balance) with its approved memos counted: what a correction starts from.</param>
public sealed record DisputeDto(Guid Id, Guid BillId, string BillNumber, Guid ConsumerId, string AccountNo, string ConsumerName, decimal BillAmount, string Reason,
    string Status, string RaisedBy, DateTime RaisedAt, string? ClosedBy, DateTime? ClosedAt, string? Outcome,
    decimal CorrectedCharges, DisputeMemo? Memo);
public sealed record RaiseDisputeRequest(Guid BillId, string? Reason);
/// <summary>A posted bill to choose from when recording a dispute.</summary>
public sealed record DisputableBill(Guid Id, string BillNumber, string AccountNo, string ConsumerName, string PeriodName, decimal TotalDue, bool Disputed);
public sealed record CloseDisputeRequest(string? Outcome, bool Withdrawn);
/// <param name="Kind">Credit when the consumer was billed too much, debit when too little. Must agree with the amount.</param>
/// <param name="CorrectAmount">What the bill's own charges should have been. The memo is the difference.</param>
public sealed record CorrectDisputeRequest(MemoKind Kind, decimal CorrectAmount, string? Reason);
public sealed record DisputeRulesDto(bool HoldPenalty, bool HoldDisconnection);

public interface IDisputeService
{
    Task<DisputeRulesDto> GetRulesAsync(CancellationToken token);
    Task<DisputeRulesDto> SaveRulesAsync(DisputeRulesDto request, CancellationToken token);
    Task<IReadOnlyList<DisputeDto>> ListAsync(bool openOnly, CancellationToken token);
    /// <summary>Posted bills matching part of a bill number, account number or name, newest first.</summary>
    Task<IReadOnlyList<DisputableBill>> SearchBillsAsync(string? search, CancellationToken token);
    Task<DisputeDto> RaiseAsync(RaiseDisputeRequest request, CancellationToken token);
    /// <summary>Closes it without a correction: the bill is right, or the consumer withdrew.</summary>
    Task<DisputeDto> CloseAsync(Guid id, CloseDisputeRequest request, CancellationToken token);
    /// <summary>Asks for the memo that corrects the bill. The dispute closes when the memo is approved.</summary>
    Task<DisputeDto> CorrectAsync(Guid id, CorrectDisputeRequest request, CancellationToken token);
}

public sealed class DisputeService(IUnitOfWorkService uow, ICurrentUser user, TimeProvider clock, IAdjustmentService adjustments) : IDisputeService
{
    private const string RequestMemo = "waterworks:Adjustment:Request";
    private readonly WaterWorksContext db = uow.Context;

    /// <summary>The rules as settings; when a location never set them both hold, which is the usual practice.</summary>
    public static async Task<DisputeRulesDto> ReadRulesAsync(WaterWorksContext db, CancellationToken token)
    {
        var values = await db.LocationSettings.AsNoTracking()
            .Where(s => s.Key == SettingKeys.DisputeHoldPenalty || s.Key == SettingKeys.DisputeHoldDisconnection).ToDictionaryAsync(s => s.Key, s => s.Value, token);
        bool Read(string key) => !values.TryGetValue(key, out var v) || !string.Equals(v, "false", StringComparison.OrdinalIgnoreCase);
        return new DisputeRulesDto(Read(SettingKeys.DisputeHoldPenalty), Read(SettingKeys.DisputeHoldDisconnection));
    }

    public Task<DisputeRulesDto> GetRulesAsync(CancellationToken token) => ReadRulesAsync(db, token);

    public async Task<DisputeRulesDto> SaveRulesAsync(DisputeRulesDto request, CancellationToken token)
    {
        await SetAsync(SettingKeys.DisputeHoldPenalty, request.HoldPenalty, "No late-payment penalty is charged on a bill while it is disputed.", token);
        await SetAsync(SettingKeys.DisputeHoldDisconnection, request.HoldDisconnection, "A consumer is not listed for disconnection over a bill while it is disputed.", token);
        await uow.CommitChangesAsync("", token);
        return await ReadRulesAsync(db, token);
    }

    private async Task SetAsync(string key, bool value, string description, CancellationToken token)
    {
        var setting = await db.LocationSettings.FirstOrDefaultAsync(s => s.Key == key, token);
        var text = value ? "true" : "false";
        if (setting is null) db.LocationSettings.Add(new LocationSetting { Key = key, Value = text, Description = description });
        else setting.Value = text;
    }

    public async Task<IReadOnlyList<DisputeDto>> ListAsync(bool openOnly, CancellationToken token)
    {
        var q = db.BillDisputes.AsNoTracking().AsQueryable();
        if (openOnly) q = q.Where(d => d.DisputeState == DisputeStatus.Open);
        var rows = await q.Include(d => d.Bill).Include(d => d.Consumer).Include(d => d.Adjustment).OrderByDescending(d => d.CreatedAt).Take(500).ToListAsync(token);
        var corrections = await CorrectionsAsync(rows.Select(d => d.BillId).Distinct().ToList(), token);
        return rows.Select(d => new DisputeDto(d.Id, d.BillId, d.Bill.BillNumber ?? "", d.ConsumerId, d.Consumer.AccountNo, d.Consumer.Name,
            Math.Max(0, d.Bill.TotalDue), d.Reason, d.DisputeState.ToString(), d.RaisedBy, d.CreatedAt, d.ClosedBy, d.ClosedAt, d.Outcome,
            d.Bill.CurrentCharges + corrections.GetValueOrDefault(d.BillId),
            d.Adjustment is { } a ? new DisputeMemo(a.Id, a.Kind.ToString(), a.Amount, a.AdjustmentState.ToString(), a.MemoNumber, a.DecisionReason) : null)).ToList();
    }

    /// <summary>What the approved memos add to (debit) or take from (credit) each bill.</summary>
    private async Task<Dictionary<Guid, decimal>> CorrectionsAsync(List<Guid> billIds, CancellationToken token) =>
        (await db.Adjustments.AsNoTracking().Where(a => a.BillId != null && billIds.Contains(a.BillId.Value) && a.AdjustmentState == AdjustmentStatus.Approved)
            .Select(a => new { BillId = a.BillId!.Value, a.Kind, a.Amount }).ToListAsync(token))
        .GroupBy(a => a.BillId).ToDictionary(g => g.Key, g => g.Sum(a => a.Kind == MemoKind.Debit ? a.Amount : -a.Amount));

    public async Task<IReadOnlyList<DisputableBill>> SearchBillsAsync(string? search, CancellationToken token)
    {
        var q = db.Bills.AsNoTracking().Where(b => b.BillState != BillStatus.Draft);
        var term = search?.Trim();
        if (!string.IsNullOrEmpty(term))
            q = q.Where(b => (b.BillNumber != null && b.BillNumber.Contains(term)) || b.Consumer.AccountNo.Contains(term) || b.Consumer.Name.Contains(term));
        return await q.OrderByDescending(b => b.BillDate).ThenByDescending(b => b.BillNumber).Take(20)
            .Select(b => new DisputableBill(b.Id, b.BillNumber ?? "", b.Consumer.AccountNo, b.Consumer.Name, b.BillingPeriod.Name, b.TotalDue > 0 ? b.TotalDue : 0m,
                db.BillDisputes.Any(d => d.BillId == b.Id && d.DisputeState == DisputeStatus.Open))).ToListAsync(token);
    }

    public async Task<DisputeDto> RaiseAsync(RaiseDisputeRequest request, CancellationToken token)
    {
        var reason = Text.Required(request.Reason, "The reason", 500);
        var bill = await db.Bills.FirstOrDefaultAsync(b => b.Id == request.BillId, token) ?? throw new RuleException("Choose the bill.");
        if (bill.BillState == BillStatus.Draft) throw new RuleException("A draft bill can still be made again. Dispute it after it is posted.");
        if (await db.BillDisputes.AnyAsync(d => d.BillId == bill.Id && d.DisputeState == DisputeStatus.Open, token))
            throw new RuleException("This bill already has an open dispute.");
        var dispute = new BillDispute { Id = Guid.CreateVersion7(), BillId = bill.Id, ConsumerId = bill.ConsumerId, Reason = reason, RaisedBy = user.Name ?? "Unknown" };
        db.BillDisputes.Add(dispute);
        await uow.CommitChangesAsync("", token);
        return (await ListAsync(false, token)).First(d => d.Id == dispute.Id);
    }

    public async Task<DisputeDto> CloseAsync(Guid id, CloseDisputeRequest request, CancellationToken token)
    {
        var d = await LoadOpenAsync(id, token);
        d.Outcome = Text.Required(request.Outcome, "The outcome", 500);
        d.DisputeState = request.Withdrawn ? DisputeStatus.Withdrawn : DisputeStatus.Resolved;
        d.ClosedBy = user.Name ?? "Unknown"; d.ClosedAt = clock.GetUtcNow().UtcDateTime;
        await uow.CommitChangesAsync("", token);
        return (await ListAsync(false, token)).First(x => x.Id == id);
    }

    public async Task<DisputeDto> CorrectAsync(Guid id, CorrectDisputeRequest request, CancellationToken token)
    {
        if (!user.Can(RequestMemo)) throw new RuleException("You can't ask for a credit or debit memo. Ask someone who can to correct this bill.");
        var d = await LoadOpenAsync(id, token);
        if (request.CorrectAmount < 0) throw new RuleException("The correct amount can't be below zero.");
        // A memo made on the Adjustments page and still waiting would change what this one is worked out from.
        if (await db.Adjustments.AnyAsync(a => a.BillId == d.BillId && (a.AdjustmentState == AdjustmentStatus.Pending || a.AdjustmentState == AdjustmentStatus.PartlyApproved), token))
            throw new RuleException("Another memo on this bill is waiting for approval. Decide or cancel it first, in Adjustments.");

        var charges = d.Bill.CurrentCharges + (await CorrectionsAsync([d.BillId], token)).GetValueOrDefault(d.BillId);
        var change = request.CorrectAmount - charges;
        if (change == 0) throw new RuleException($"The bill's charges are already {charges:N2}. If that is right, close the dispute as correct.");
        if (change > 0 != (request.Kind == MemoKind.Debit))
            throw new RuleException($"The bill's charges are {charges:N2}, so the correct amount must be {(request.Kind == MemoKind.Credit ? "lower" : "higher")}.");

        d.Adjustment = await adjustments.StartRequestAsync(new AdjustmentRequest(d.ConsumerId, d.BillId, request.Kind, AdjustmentCategory.Dispute, Math.Abs(change), request.Reason), token);
        await uow.CommitChangesAsync("", token);
        return (await ListAsync(false, token)).First(x => x.Id == id);
    }

    /// <summary>An open dispute with nothing waiting on it, ready to be settled.</summary>
    private async Task<BillDispute> LoadOpenAsync(Guid id, CancellationToken token)
    {
        var d = await db.BillDisputes.Include(x => x.Bill).Include(x => x.Adjustment).FirstOrDefaultAsync(x => x.Id == id, token) ?? throw new NotFoundException("The dispute");
        if (d.DisputeState != DisputeStatus.Open) throw new RuleException("This dispute is already closed.");
        if (d.Adjustment?.AdjustmentState is AdjustmentStatus.Pending or AdjustmentStatus.PartlyApproved)
            throw new RuleException("Its memo is waiting for approval. The dispute closes when the memo is approved; to settle it another way, reject or cancel the memo first.");
        return d;
    }
}
