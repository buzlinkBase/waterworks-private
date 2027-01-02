using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Deposits;
using WaterWorks.Core.Disconnections;
using WaterWorks.Core.Readings;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Registry;

/// <param name="Balance">Owed now, before the last usage.</param>
/// <param name="Meter">The usage since the last bill, which closing charges. Null without a meter.</param>
public sealed record ClosurePreview(Guid ConsumerId, string AccountNo, string Name, string State, decimal Balance, decimal DepositHeld,
    decimal DepositApplied, decimal DepositRefund, decimal StillOwed, int DraftBills, bool HasMeter, bool CanClose, string? Blocker, TakeOffPreview? Meter = null);

public sealed record CloseAccountRequest(string? Reason, DateOnly? ClosedOn, decimal? FinalReading, bool Defective, string? UnreadableReason = null);

public sealed record ClosureDto(Guid Id, Guid ConsumerId, DateOnly ClosedOn, string Reason, decimal BalanceBefore, decimal DepositHeld,
    decimal DepositApplied, decimal DepositRefunded, decimal? FinalReading, string ClosedBy);

public interface IAccountClosureService
{
    /// <summary>With a reading, the last usage up to it counts towards what the deposit has to cover.</summary>
    Task<ClosurePreview> PreviewAsync(Guid consumerId, CancellationToken token, DateOnly? on = null, decimal? reading = null);
    Task<ClosureDto> CloseAsync(Guid consumerId, CloseAccountRequest request, CancellationToken token);
    Task<ClosureDto?> GetAsync(Guid consumerId, CancellationToken token);
}

public sealed class AccountClosureService(IUnitOfWorkService uow, ICurrentUser user, TimeProvider clock) : IAccountClosureService
{
    private readonly WaterWorksContext db = uow.Context;

    public async Task<ClosurePreview> PreviewAsync(Guid consumerId, CancellationToken token, DateOnly? on = null, decimal? reading = null)
    {
        var c = await db.Consumers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == consumerId, token) ?? throw new NotFoundException("The consumer");
        var charge = await FinalCharge.WorkOutAsync(db, c, on ?? LocalClock.Today(clock), reading, token);
        return await BuildAsync(c, charge.Amount, token) with { Meter = charge.Meter is null ? null : MeterService.Describe(charge) };
    }

    public async Task<ClosureDto?> GetAsync(Guid consumerId, CancellationToken token) =>
        await db.AccountClosures.AsNoTracking().Where(x => x.ConsumerId == consumerId).OrderByDescending(x => x.CreatedAt)
            .Select(x => new ClosureDto(x.Id, x.ConsumerId, x.ClosedOn, x.Reason, x.BalanceBefore, x.DepositHeld, x.DepositApplied, x.DepositRefunded, x.FinalReading, x.ClosedBy))
            .FirstOrDefaultAsync(token);

    public async Task<ClosureDto> CloseAsync(Guid consumerId, CloseAccountRequest request, CancellationToken token)
    {
        var reason = Text.Required(request.Reason, "The reason for closing", 300);
        var consumer = await db.Consumers.FirstOrDefaultAsync(x => x.Id == consumerId, token) ?? throw new NotFoundException("The consumer");
        var preview = await BuildAsync(consumer, 0m, token);
        if (!preview.CanClose) throw new RuleException(preview.Blocker ?? "This account can't be closed.");

        var today = LocalClock.Today(clock);
        var date = request.ClosedOn ?? today;
        if (date > today) throw new RuleException("The closing date can't be in the future.");
        if (await db.BillingPeriods.AnyAsync(p => p.IsLocked && p.Year == date.Year && p.Month == date.Month, token))
            throw new RuleException("That month is locked. Reopen it first, or close the account on a later date.");

        var finalReading = request.FinalReading;
        var assignment = await db.MeterAssignments.Include(a => a.Meter).Include(a => a.Consumer).FirstOrDefaultAsync(a => a.ConsumerId == consumerId && a.ToDate == null, token);
        if (assignment is not null)
        {
            if (date < assignment.FromDate) throw new RuleException("The closing date can't be before the meter was installed.");
            if (request.FinalReading is { } f && f < assignment.InitialReading) throw new RuleException("The final reading can't be below the initial reading.");
            assignment.FinalReading = finalReading;
            // Before the deposit is applied, so it pays for the last usage too.
            var lastCharge = await MeterService.SettleUsageAsync(db, user, clock, assignment, date, finalReading, request.UnreadableReason, token);
            preview = await BuildAsync(consumer, lastCharge, token);
            if (!preview.CanClose) throw new RuleException(preview.Blocker ?? "This account can't be closed.");
            finalReading = assignment.FinalReading;
            assignment.ToDate = date;
            MeterService.TakeOff(db, user, clock, assignment, request.Defective);
        }

        if (preview.DepositApplied > 0)
            db.LedgerEntries.Add(new LedgerEntry
            {
                Id = Guid.CreateVersion7(), ConsumerId = consumerId, EntryDate = date, Kind = LedgerEntryKind.Adjustment,
                Description = "Deposit applied on account closing", Credit = preview.DepositApplied,
            });

        var closure = new AccountClosure
        {
            Id = Guid.CreateVersion7(), ConsumerId = consumerId, ClosedOn = date, Reason = reason, BalanceBefore = preview.Balance + (assignment?.LastCharge ?? 0m),
            DepositHeld = preview.DepositHeld, DepositApplied = preview.DepositApplied, DepositRefunded = preview.DepositRefund,
            FinalReading = finalReading, ClosedBy = user.Name ?? "Unknown",
        };
        db.AccountClosures.Add(closure);
        consumer.ConsumerState = ConsumerStatus.Closed;
        try { await uow.CommitChangesAsync("", token); }
        catch (DbUpdateConcurrencyException) { throw new RuleException("Someone else just changed this account or its meter. Reload the page."); }
        return new ClosureDto(closure.Id, consumerId, date, reason, closure.BalanceBefore, closure.DepositHeld, closure.DepositApplied, closure.DepositRefunded, closure.FinalReading, closure.ClosedBy);
    }

    /// <param name="lastCharge">The last usage, which is not in the ledger yet.</param>
    private async Task<ClosurePreview> BuildAsync(Consumer c, decimal lastCharge, CancellationToken token)
    {
        var balance = await db.LedgerEntries.AsNoTracking().Where(l => l.ConsumerId == c.Id).SumAsync(l => l.Debit - l.Credit, token);
        // Only what was paid: a waived deposit has nothing to give back.
        var held = await DepositService.HeldAsync(db, c.Id, token);
        var drafts = await db.Bills.AsNoTracking().CountAsync(b => b.ConsumerId == c.Id && b.BillState == BillStatus.Draft, token);
        var hasMeter = await db.MeterAssignments.AsNoTracking().AnyAsync(a => a.ConsumerId == c.Id && a.ToDate == null, token);

        var due = balance + lastCharge;
        var applied = Math.Min(held, Math.Max(0, due));
        var refund = held - applied;
        var owed = Math.Max(0, due - applied);

        string? blocker = null;
        if (c.ConsumerState == ConsumerStatus.Closed) blocker = "This account is already closed.";
        else if (c.ConsumerState == ConsumerStatus.Applicant) blocker = "This is an applicant. Cancel the application instead.";
        else if (await Transfers.TransferService.OpenNumberAsync(db, c.Id, token) is { } transfer) blocker = $"Transfer {transfer} is in progress. Finish or cancel it first.";
        else if (await Maintenance.JobOrderService.OpenChargeableAsync(db, c.Id, token) is { } job) blocker = $"Job order {job} will be charged to this consumer and is not finished. Finish or cancel it first.";
        else if (drafts > 0) blocker = $"There {(drafts == 1 ? "is a draft bill" : $"are {drafts} draft bills")} for this account. Post or remake the bills first.";
        // It can only be collected once it is on the account, and taking the meter off puts it there.
        else if (owed > 0 && lastCharge > 0) blocker = $"With the last usage ({lastCharge:N2}), the account still owes {owed:N2} after the deposit. Take the meter off first, so the usage is on the account, then collect it.";
        else if (owed > 0) blocker = $"The account still owes {owed:N2} after the deposit. Collect it or make a credit memo first.";
        else if (due < 0 && held == 0) blocker = null; // the consumer is in credit: the credit is refunded outside the system, noted in the reason

        return new ClosurePreview(c.Id, c.AccountNo, c.Name, c.ConsumerState.ToString(), balance, held, applied, refund, owed, drafts, hasMeter, blocker is null, blocker);
    }
}
