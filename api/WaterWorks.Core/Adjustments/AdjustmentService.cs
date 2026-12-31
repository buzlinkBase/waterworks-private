using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Approvals;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Core.Numbering;
using WaterWorks.Core.Readings;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Adjustments;

public interface IAdjustmentService
{
    Task<PagedResult<AdjustmentDto>> SearchAsync(AdjustmentQuery query, CancellationToken token);
    Task<AdjustmentDto> GetAsync(Guid id, CancellationToken token);
    Task<IReadOnlyList<BillOption>> GetBillsAsync(Guid consumerId, CancellationToken token);
    Task<AdjustmentDto> RequestAsync(AdjustmentRequest request, CancellationToken token);

    /// <summary>The same checked request, not saved here: a dispute links itself to the memo and saves both together.</summary>
    Task<Adjustment> StartRequestAsync(AdjustmentRequest request, CancellationToken token);

    /// <summary>
    /// A credit memo waiving a new connection's open fees, asked for from the application. Not saved here: the
    /// application service links its fees to the memo and saves both together.
    /// </summary>
    Task<Adjustment> StartConnectionFeeWaiverAsync(Guid consumerId, decimal amount, string reason, CancellationToken token);

    Task<AdjustmentDto> ApproveAsync(Guid id, CancellationToken token, string? note = null);
    Task<AdjustmentDto> RejectAsync(Guid id, AdjustmentDecision request, CancellationToken token);
    Task<AdjustmentDto> CancelAsync(Guid id, CancellationToken token);
}

/// <summary>
/// Credit and debit memos. A request needs a reason; full approval (see the approval engine) takes the next memo
/// number and writes the ledger entry. The bill itself is never touched. A connection fee waiver is a credit memo
/// too, but it is asked for from its application, and approved only while the fees it waives are still open.
/// </summary>
public sealed class AdjustmentService(IUnitOfWorkService uow, INumberSeriesService numbers, ICurrentUser user, TimeProvider clock, IApprovalEngine approvals, IReceivablesService receivables) : IAdjustmentService
{
    private readonly WaterWorksContext db = uow.Context;

    private const int MaxPageSize = 100;
    private const decimal MaxAmount = 100_000_000m;
    private DateOnly Today => LocalClock.Today(clock);

    public async Task<PagedResult<AdjustmentDto>> SearchAsync(AdjustmentQuery query, CancellationToken token)
    {
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 1, MaxPageSize);
        var q = db.Adjustments.AsNoTracking().Include(a => a.Consumer).Include(a => a.Bill).AsQueryable();
        if (query.ConsumerId is { } c) q = q.Where(a => a.ConsumerId == c);
        if (query.Status is { } s) q = q.Where(a => a.AdjustmentState == s);
        if (query.Kind is { } k) q = q.Where(a => a.Kind == k);
        if (Text.Clean(query.Search) is { } search)
            q = q.Where(a => a.Consumer.Name.Contains(search) || a.Consumer.AccountNo.Contains(search) || (a.MemoNumber != null && a.MemoNumber.Contains(search)));

        var total = await q.CountAsync(token);
        var rows = await q.OrderByDescending(a => a.CreatedAt).Skip((page - 1) * size).Take(size).ToListAsync(token);
        var infos = await approvals.DescribeAsync(rows.Where(IsWaiting).Select(ApprovalSubjects.From).ToList(), token);
        return new PagedResult<AdjustmentDto>(rows.Select(a => ToDto(a) with { Approval = infos.GetValueOrDefault(a.Id) }).ToList(), total, page, size);
    }

    public async Task<AdjustmentDto> GetAsync(Guid id, CancellationToken token)
    {
        var a = await LoadAsync(id, false, token);
        var infos = IsWaiting(a) ? await approvals.DescribeAsync([ApprovalSubjects.From(a)], token) : null;
        return ToDto(a) with { Approval = infos?.GetValueOrDefault(a.Id) };
    }

    private static bool IsWaiting(Adjustment a) => a.AdjustmentState is AdjustmentStatus.Pending or AdjustmentStatus.PartlyApproved;

    public async Task<IReadOnlyList<BillOption>> GetBillsAsync(Guid consumerId, CancellationToken token)
    {
        var bills = await db.Bills.AsNoTracking().Include(b => b.BillingPeriod)
            .Where(b => b.ConsumerId == consumerId && b.BillState != BillStatus.Draft).OrderByDescending(b => b.BillDate).Take(24).ToListAsync(token);
        var ids = bills.Select(b => b.Id).ToList();
        var credited = await CreditedAsync(ids, includePending: true, token);
        return bills.Select(b => new BillOption(b.Id, b.BillNumber ?? "", b.BillingPeriod.Name, b.CurrentCharges, b.TotalDue, Math.Max(0, b.CurrentCharges - credited.GetValueOrDefault(b.Id)))).ToList();
    }

    public async Task<AdjustmentDto> RequestAsync(AdjustmentRequest request, CancellationToken token)
    {
        var adjustment = await StartRequestAsync(request, token);
        await uow.CommitChangesAsync("", token);
        return await GetAsync(adjustment.Id, token);
    }

    public async Task<Adjustment> StartRequestAsync(AdjustmentRequest request, CancellationToken token)
    {
        if (request.Category == AdjustmentCategory.ConnectionFeeWaiver)
            throw new RuleException("A connection fee waiver is asked for from the application, under New connections.");
        var userId = user.UserId ?? throw new RuleException("Sign in to request an adjustment.");
        var consumer = await db.Consumers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == request.ConsumerId, token) ?? throw new RuleException("Choose the consumer.");
        var reason = Text.Required(request.Reason, "The reason", 500);
        CheckAmount(request.Amount);

        if (request.BillId is { } billId)
        {
            var bill = await db.Bills.AsNoTracking().FirstOrDefaultAsync(b => b.Id == billId && b.ConsumerId == consumer.Id, token) ?? throw new RuleException("That bill is not this consumer's.");
            if (bill.BillState == BillStatus.Draft) throw new RuleException("That bill is still a draft. Correct a draft by making the bills again.");
            if (request.Kind == MemoKind.Credit)
            {
                var left = bill.CurrentCharges - (await CreditedAsync([billId], includePending: true, token)).GetValueOrDefault(billId);
                if (request.Amount > left)
                    throw new RuleException($"Bill {bill.BillNumber} has only {left:N2} left to credit (charges {bill.CurrentCharges:N2}, less credits already approved or waiting).");
            }
        }

        return await StartAsync(consumer.Id, request.BillId, request.Kind, request.Category, request.Amount, reason, userId, token);
    }

    public async Task<Adjustment> StartConnectionFeeWaiverAsync(Guid consumerId, decimal amount, string reason, CancellationToken token)
    {
        var userId = user.UserId ?? throw new RuleException("Sign in to ask for a waiver.");
        CheckAmount(amount);
        return await StartAsync(consumerId, null, MemoKind.Credit, AdjustmentCategory.ConnectionFeeWaiver, amount, Text.Required(reason, "The reason", 500), userId, token);
    }

    private async Task<Adjustment> StartAsync(Guid consumerId, Guid? billId, MemoKind kind, AdjustmentCategory category, decimal amount, string reason, Guid userId, CancellationToken token)
    {
        var adjustment = new Adjustment
        {
            Id = Guid.CreateVersion7(), ConsumerId = consumerId, BillId = billId, Kind = kind, Category = category,
            Amount = amount, Reason = reason, RequestedByUserId = userId, RequestedBy = user.Name ?? "Unknown",
        };
        db.Adjustments.Add(adjustment);
        adjustment.CreatedAt = clock.GetUtcNow().UtcDateTime;
        adjustment.Consumer = await db.Consumers.FirstAsync(c => c.Id == consumerId, token);
        await approvals.StartAsync(ApprovalSubjects.From(adjustment), token);
        return adjustment;
    }

    public async Task<AdjustmentDto> ApproveAsync(Guid id, CancellationToken token, string? note = null)
    {
        var a = await LoadAsync(id, true, token);
        var userId = user.UserId ?? throw new RuleException("Sign in to approve an adjustment.");
        if (a.AdjustmentState is not (AdjustmentStatus.Pending or AdjustmentStatus.PartlyApproved)) throw new RuleException("Only a pending request can be approved.");

        var result = await approvals.ApproveAsync(ApprovalSubjects.From(a), note, token);
        if (!result.Final)
        {
            if (result.StepCleared)
            {
                a.RequiresSecondApproval = true;
                a.FirstApprovedByUserId ??= userId; a.FirstApprovedBy ??= user.Name ?? "Unknown"; a.FirstApprovedAt ??= clock.GetUtcNow().UtcDateTime;
                a.AdjustmentState = AdjustmentStatus.PartlyApproved;
            }
            await uow.CommitChangesAsync("", token);
            return await GetAsync(a.Id, token);
        }

        if (a is { Kind: MemoKind.Credit, BillId: { } billId })
        {
            var charges = a.Bill!.CurrentCharges;
            var credited = (await CreditedAsync([billId], includePending: false, token)).GetValueOrDefault(billId);
            if (credited + a.Amount > charges)
                throw new RuleException($"Approving this would credit more than the bill's charges ({charges:N2}); {credited:N2} is already credited.");
        }

        // A waiver only takes away what is still owed: fees paid while it waited would turn it into spare credit.
        if (a.Category == AdjustmentCategory.ConnectionFeeWaiver)
        {
            var open = (await receivables.GetDueAsync(a.ConsumerId, token)).OpenItems.Sum(i => i.Open);
            if (a.Amount > open)
                throw new RuleException($"Only {open:N2} of the fees is still open (some were paid while this waited), so a waiver of {a.Amount:N2} can't be approved. Reject it and ask again from the application for what is open.");
        }

        a.MemoNumber = await numbers.NextAsync(a.Kind == MemoKind.Credit ? NumberSeriesCodes.CreditMemo : NumberSeriesCodes.DebitMemo, token);
        a.AdjustmentState = AdjustmentStatus.Approved;
        a.DecidedByUserId = userId; a.DecidedBy = user.Name ?? "Unknown"; a.DecidedAt = clock.GetUtcNow().UtcDateTime;
        a.EntryDate = Today;

        var entry = new LedgerEntry
        {
            Id = Guid.CreateVersion7(), ConsumerId = a.ConsumerId, EntryDate = Today, Kind = LedgerEntryKind.Adjustment,
            Description = $"{(a.Kind == MemoKind.Credit ? "Credit" : "Debit")} memo · {Describe(a.Category)}", Reference = a.MemoNumber,
            Debit = a.Kind == MemoKind.Debit ? a.Amount : 0m, Credit = a.Kind == MemoKind.Credit ? a.Amount : 0m,
        };
        db.LedgerEntries.Add(entry);
        a.LedgerEntryId = entry.Id;
        await SettleDisputeAsync(a, token);

        try { await uow.CommitChangesAsync("", token); }
        catch (DbUpdateConcurrencyException) { throw new RuleException(NumberSeriesService.ConcurrencyMessage); }
        return ToDto(a);
    }

    public async Task<AdjustmentDto> RejectAsync(Guid id, AdjustmentDecision request, CancellationToken token)
    {
        var a = await LoadAsync(id, true, token);
        var userId = user.UserId ?? throw new RuleException("Sign in to decide an adjustment.");
        if (a.AdjustmentState is not (AdjustmentStatus.Pending or AdjustmentStatus.PartlyApproved)) throw new RuleException("Only a pending request can be rejected.");
        a.DecisionReason = Text.Required(request.Reason, "The reason", 500);
        await approvals.DeclineAsync(ApprovalSubjects.From(a), a.DecisionReason, token);
        a.AdjustmentState = AdjustmentStatus.Rejected;
        a.DecidedByUserId = userId; a.DecidedBy = user.Name ?? "Unknown"; a.DecidedAt = clock.GetUtcNow().UtcDateTime;
        await uow.CommitChangesAsync("", token);
        return ToDto(a);
    }

    public async Task<AdjustmentDto> CancelAsync(Guid id, CancellationToken token)
    {
        var a = await LoadAsync(id, true, token);
        if (a.AdjustmentState is not (AdjustmentStatus.Pending or AdjustmentStatus.PartlyApproved)) throw new RuleException("Only a pending request can be cancelled.");
        if (a.RequestedByUserId != user.UserId) throw new RuleException("Only the person who asked can cancel the request.");
        a.AdjustmentState = AdjustmentStatus.Cancelled;
        await approvals.CancelAsync(ApprovalType.Memo, a.Id, token);
        await uow.CommitChangesAsync("", token);
        return ToDto(a);
    }

    // ── Helpers ────────────────────────────────────────────────────────────────────────────────────

    /// <summary>A memo asked for from a dispute settles it once approved; saved with the memo, so one never happens without the other.</summary>
    private async Task SettleDisputeAsync(Adjustment a, CancellationToken token)
    {
        var dispute = await db.BillDisputes.FirstOrDefaultAsync(d => d.AdjustmentId == a.Id && d.DisputeState == DisputeStatus.Open, token);
        if (dispute is null) return;
        dispute.DisputeState = DisputeStatus.Resolved;
        dispute.Outcome = a.Reason;
        dispute.ClosedBy = a.DecidedBy;
        dispute.ClosedAt = a.DecidedAt;
    }

    private async Task<Dictionary<Guid, decimal>> CreditedAsync(List<Guid> billIds, bool includePending, CancellationToken token) =>
        (await db.Adjustments.AsNoTracking()
            .Where(a => a.BillId != null && billIds.Contains(a.BillId.Value) && a.Kind == MemoKind.Credit
                && (a.AdjustmentState == AdjustmentStatus.Approved || (includePending && (a.AdjustmentState == AdjustmentStatus.Pending || a.AdjustmentState == AdjustmentStatus.PartlyApproved))))
            .Select(a => new { BillId = a.BillId!.Value, a.Amount }).ToListAsync(token))
        .GroupBy(x => x.BillId).ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));

    private static void CheckAmount(decimal amount)
    {
        if (amount <= 0) throw new RuleException("Enter the amount.");
        if (decimal.Round(amount, 2) != amount) throw new RuleException("The amount can have at most two decimals.");
        if (amount >= MaxAmount) throw new RuleException("The amount is too large.");
    }

    private async Task<Adjustment> LoadAsync(Guid id, bool tracking, CancellationToken token)
    {
        var q = db.Adjustments.Include(a => a.Consumer).Include(a => a.Bill).AsQueryable();
        if (!tracking) q = q.AsNoTracking();
        return await q.FirstOrDefaultAsync(a => a.Id == id, token) ?? throw new NotFoundException("The adjustment");
    }

    private static string Describe(AdjustmentCategory c) => c switch
    {
        AdjustmentCategory.BillingError => "billing error",
        AdjustmentCategory.PenaltyWaiver => "penalty waiver",
        AdjustmentCategory.Dispute => "dispute",
        AdjustmentCategory.Goodwill => "goodwill",
        AdjustmentCategory.ConnectionFeeWaiver => "connection fee waiver",
        _ => "other",
    };

    private AdjustmentDto ToDto(Adjustment a) => new(
        a.Id, a.ConsumerId, a.Consumer.AccountNo, a.Consumer.Name, a.BillId, a.Bill?.BillNumber, a.Kind.ToString(), a.Category.ToString(), a.Amount, a.Reason,
        a.AdjustmentState.ToString(), a.MemoNumber, a.RequestedBy, a.CreatedAt, a.DecidedBy, a.DecidedAt, a.DecisionReason, a.EntryDate, a.RequestedByUserId == user.UserId, a.RequiresSecondApproval, a.FirstApprovedBy);
}
