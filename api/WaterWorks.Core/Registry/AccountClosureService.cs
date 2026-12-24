using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Readings;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Registry;

public sealed record ClosurePreview(Guid ConsumerId, string AccountNo, string Name, string State, decimal Balance, decimal DepositHeld,
    decimal DepositApplied, decimal DepositRefund, decimal StillOwed, int DraftBills, bool HasMeter, bool CanClose, string? Blocker);

public sealed record CloseAccountRequest(string? Reason, DateOnly? ClosedOn, decimal? FinalReading, bool Defective);

public sealed record ClosureDto(Guid Id, Guid ConsumerId, DateOnly ClosedOn, string Reason, decimal BalanceBefore, decimal DepositHeld,
    decimal DepositApplied, decimal DepositRefunded, decimal? FinalReading, string ClosedBy);

public interface IAccountClosureService
{
    Task<ClosurePreview> PreviewAsync(Guid consumerId, CancellationToken token);
    Task<ClosureDto> CloseAsync(Guid consumerId, CloseAccountRequest request, CancellationToken token);
    Task<ClosureDto?> GetAsync(Guid consumerId, CancellationToken token);
}

public sealed class AccountClosureService(IUnitOfWorkService uow, ICurrentUser user, TimeProvider clock) : IAccountClosureService
{
    private readonly WaterWorksContext db = uow.Context;

    public async Task<ClosurePreview> PreviewAsync(Guid consumerId, CancellationToken token)
    {
        var c = await db.Consumers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == consumerId, token) ?? throw new NotFoundException("The consumer");
        return await BuildAsync(c, token);
    }

    public async Task<ClosureDto?> GetAsync(Guid consumerId, CancellationToken token) =>
        await db.AccountClosures.AsNoTracking().Where(x => x.ConsumerId == consumerId).OrderByDescending(x => x.CreatedAt)
            .Select(x => new ClosureDto(x.Id, x.ConsumerId, x.ClosedOn, x.Reason, x.BalanceBefore, x.DepositHeld, x.DepositApplied, x.DepositRefunded, x.FinalReading, x.ClosedBy))
            .FirstOrDefaultAsync(token);

    public async Task<ClosureDto> CloseAsync(Guid consumerId, CloseAccountRequest request, CancellationToken token)
    {
        var reason = Text.Required(request.Reason, "The reason for closing", 300);
        var consumer = await db.Consumers.FirstOrDefaultAsync(x => x.Id == consumerId, token) ?? throw new NotFoundException("The consumer");
        var preview = await BuildAsync(consumer, token);
        if (!preview.CanClose) throw new RuleException(preview.Blocker ?? "This account can't be closed.");

        var today = LocalClock.Today(clock);
        var date = request.ClosedOn ?? today;
        if (date > today) throw new RuleException("The closing date can't be in the future.");
        if (await db.BillingPeriods.AnyAsync(p => p.IsLocked && p.Year == date.Year && p.Month == date.Month, token))
            throw new RuleException("That month is locked. Reopen it first, or close the account on a later date.");

        var assignment = await db.MeterAssignments.Include(a => a.Meter).FirstOrDefaultAsync(a => a.ConsumerId == consumerId && a.ToDate == null, token);
        if (assignment is not null)
        {
            if (date < assignment.FromDate) throw new RuleException("The closing date can't be before the meter was installed.");
            if (request.FinalReading is { } f && f < assignment.InitialReading) throw new RuleException("The final reading can't be below the initial reading.");
            assignment.ToDate = date; assignment.FinalReading = request.FinalReading;
            assignment.Meter.MeterState = request.Defective ? MeterStatus.Defective : MeterStatus.Removed;
        }

        if (preview.DepositApplied > 0)
            db.LedgerEntries.Add(new LedgerEntry
            {
                Id = Guid.CreateVersion7(), ConsumerId = consumerId, EntryDate = date, Kind = LedgerEntryKind.Adjustment,
                Description = "Deposit applied on account closing", Credit = preview.DepositApplied,
            });

        var closure = new AccountClosure
        {
            Id = Guid.CreateVersion7(), ConsumerId = consumerId, ClosedOn = date, Reason = reason, BalanceBefore = preview.Balance,
            DepositHeld = preview.DepositHeld, DepositApplied = preview.DepositApplied, DepositRefunded = preview.DepositRefund,
            FinalReading = request.FinalReading, ClosedBy = user.Name ?? "Unknown",
        };
        db.AccountClosures.Add(closure);
        consumer.ConsumerState = ConsumerStatus.Closed;
        await uow.CommitChangesAsync("", token);
        return new ClosureDto(closure.Id, consumerId, date, reason, closure.BalanceBefore, closure.DepositHeld, closure.DepositApplied, closure.DepositRefunded, closure.FinalReading, closure.ClosedBy);
    }

    private async Task<ClosurePreview> BuildAsync(Consumer c, CancellationToken token)
    {
        var balance = await db.LedgerEntries.AsNoTracking().Where(l => l.ConsumerId == c.Id).SumAsync(l => l.Debit - l.Credit, token);
        // A deposit is held once its application is complete (the fees were paid before the meter went in).
        var held = await db.ServiceApplicationFees.AsNoTracking()
            .Where(f => f.IsDeposit && f.Application.ConsumerId == c.Id && f.Application.ApplicationState == ApplicationStatus.Completed)
            .SumAsync(f => f.Amount, token);
        var drafts = await db.Bills.AsNoTracking().CountAsync(b => b.ConsumerId == c.Id && b.BillState == BillStatus.Draft, token);
        var hasMeter = await db.MeterAssignments.AsNoTracking().AnyAsync(a => a.ConsumerId == c.Id && a.ToDate == null, token);

        var applied = Math.Min(held, Math.Max(0, balance));
        var refund = held - applied;
        var owed = Math.Max(0, balance - applied);

        string? blocker = null;
        if (c.ConsumerState == ConsumerStatus.Closed) blocker = "This account is already closed.";
        else if (c.ConsumerState == ConsumerStatus.Applicant) blocker = "This is an applicant. Cancel the application instead.";
        else if (drafts > 0) blocker = $"There {(drafts == 1 ? "is a draft bill" : $"are {drafts} draft bills")} for this account. Post or remake the bills first.";
        else if (owed > 0) blocker = $"The account still owes {owed:N2} after the deposit. Collect it or make a credit memo first.";
        else if (balance < 0 && held == 0) blocker = null; // the consumer is in credit: the credit is refunded outside the system, noted in the reason

        return new ClosurePreview(c.Id, c.AccountNo, c.Name, c.ConsumerState.ToString(), balance, held, applied, refund, owed, drafts, hasMeter, blocker is null, blocker);
    }
}
