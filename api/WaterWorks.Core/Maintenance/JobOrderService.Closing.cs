using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.ConsumerCharges;
using WaterWorks.Core.Disconnections;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Maintenance;

/// <summary>The check of the work, and charging the consumer who caused it.</summary>
public sealed partial class JobOrderService
{
    public async Task<JobOrderDetail> VerifyAsync(Guid id, VerifyRequest r, CancellationToken token)
    {
        var job = await LoadAsync(id, token);
        if (job.JobState != JobOrderStatus.Done) throw new RuleException("Only finished work can be checked.");
        if (job.DoneByUserId == user.UserId && (await MaintenanceRules.ReadAsync(db, token)).SeparateVerifier) throw new RuleException("You recorded this work as done, so someone else has to check it.");
        var now = Now;
        if (!r.Passed)
        {
            var why = Text.Required(r.Note, "What is still wrong", 500);
            (job.JobState, job.DoneAt, job.DoneBy, job.DoneByUserId, job.VerificationNote) = (JobOrderStatus.InProgress, null, null, null, why);
            job.ReworkCount++;
            Log(job, "Sent back", JobOrderStatus.Done, why, now);
        }
        else
        {
            (job.JobState, job.VerifiedAt, job.VerifiedBy, job.VerificationNote) = (JobOrderStatus.Closed, now, Me, Text.Optional(r.Note, "The note", 500));
            foreach (var request in job.Requests)
                (request.RequestState, request.ResolvedAt, request.ResolvedBy, request.Resolution) = (ServiceRequestStatus.Resolved, now, Me, Cut($"{job.JobNumber}: {job.ActionTaken}", 500));
            if (job.Plan is { FromCompletion: true } plan && job.DoneAt is { } done) plan.NextDueOn = MaintenancePlanService.Next(LocalClock.DateOf(done), plan.Every, plan.Unit);
            Log(job, "Checked and closed", JobOrderStatus.Done, job.VerificationNote, now);
        }
        await SaveAsync(token);
        return await GetAsync(id, token);
    }

    private static string Cut(string text, int length) => text.Length > length ? text[..length] : text;

    // ── Charging the consumer ──────────────────────────────────────────────────────────────────────

    public async Task<JobOrderDetail> ChargeAsync(Guid id, ChargeRequest r, CancellationToken token)
    {
        var job = await LoadAsync(id, token);
        if (job.JobState != JobOrderStatus.Closed) throw new RuleException("The consumer is charged once the job is closed.");
        if (!job.IsChargeable || job.ConsumerId is not { } consumerId) throw new RuleException("This job is not marked as the consumer's to pay.");
        if (job.Charges.Any(c => c.CancelledAt is null)) throw new RuleException("The consumer was already charged for this job. Take that charge back first.");
        if (r.Amount <= 0 || decimal.Round(r.Amount, 2) != r.Amount) throw new RuleException("The amount must be more than 0, with at most two decimals.");
        if (await db.Consumers.AnyAsync(c => c.Id == consumerId && c.ConsumerState == ConsumerStatus.Closed, token)) throw new RuleException("This account is closed.");
        var description = Text.Optional(r.Description, "What the charge is for", 80) ?? "Repair";
        var today = LocalClock.Today(clock);
        var charge = new JobOrderCharge { Id = Guid.CreateVersion7(), JobOrderId = job.Id, ConsumerId = consumerId, Description = description, Amount = r.Amount, Bills = r.Bills, ChargedOn = today, ChargedBy = Me };
        if (r.Bills is { } bills)
        {
            if (bills is < 2 or > 120) throw new RuleException("Installments are spread over 2 to 120 bills.");
            var each = Math.Round(r.Amount / bills, 2, MidpointRounding.AwayFromZero);
            var checkedCharge = ConsumerChargeService.Check(new ConsumerChargeRequest(consumerId, $"{description} {job.JobNumber}", each, bills, today, $"Repair charged from job order {job.JobNumber}"));
            var installment = new ConsumerCharge { Id = Guid.CreateVersion7(), ConsumerId = consumerId };
            ConsumerChargeService.Apply(installment, checkedCharge);
            db.ConsumerCharges.Add(installment);
            // Every bill carries the same amount, so the total may differ by a few centavos from what was typed.
            (charge.ConsumerChargeId, charge.Amount) = (installment.Id, each * bills);
        }
        else
        {
            var entry = new LedgerEntry { Id = Guid.CreateVersion7(), ConsumerId = consumerId, EntryDate = today, Kind = LedgerEntryKind.Fee, Description = description, Reference = job.JobNumber, Debit = r.Amount };
            db.LedgerEntries.Add(entry);
            charge.LedgerEntryId = entry.Id;
        }
        db.JobOrderCharges.Add(charge);
        Log(job, "Consumer charged", job.JobState, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{charge.Amount:N2}{(r.Bills is { } n ? $" over {n} bills" : "")}"));
        await SaveAsync(token);
        return await GetAsync(id, token);
    }

    public async Task<JobOrderDetail> CancelChargeAsync(Guid id, DecisionRequest r, CancellationToken token)
    {
        var job = await LoadAsync(id, token);
        var charge = job.Charges.FirstOrDefault(c => c.CancelledAt is null) ?? throw new RuleException("There is no charge to take back.");
        var reason = Text.Required(r.Reason, "The reason", 500);
        if (charge.LedgerEntryId is { } entryId)
        {
            if (await db.PaymentAllocations.AnyAsync(a => a.LedgerEntryId == entryId && a.Payment.PaymentState == PaymentStatus.Posted, token))
                throw new RuleException("Part of it was already paid. Reverse that payment first, or make a credit memo.");
            db.LedgerEntries.Add(new LedgerEntry
            {
                Id = Guid.CreateVersion7(), ConsumerId = charge.ConsumerId, EntryDate = LocalClock.Today(clock), Kind = LedgerEntryKind.Reversal, Description = $"{charge.Description} taken back",
                Reference = job.JobNumber, Credit = charge.Amount, ReversesEntryId = entryId,
            });
        }
        else if (charge.ConsumerChargeId is { } installmentId)
        {
            if ((await ConsumerChargeBook.BilledAsync(db, [installmentId], token)).GetValueOrDefault(installmentId) > 0)
                throw new RuleException("Bills already carry part of it. Stop the charge on the consumer's page, and correct the bills with a credit memo.");
            (await db.ConsumerCharges.FirstAsync(c => c.Id == installmentId, token)).IsActive = false;
        }
        (charge.CancelledAt, charge.CancelledBy, charge.CancelReason) = (Now, Me, reason);
        Log(job, "Charge taken back", job.JobState, reason);
        await SaveAsync(token);
        return await GetAsync(id, token);
    }

    private async Task<List<JobChargeDto>> ChargesAsync(JobOrder job, CancellationToken token)
    {
        if (job.Charges.Count == 0) return [];
        var billed = await ConsumerChargeBook.BilledAsync(db, job.Charges.Where(c => c.ConsumerChargeId is not null).Select(c => c.ConsumerChargeId!.Value).ToList(), token);
        var open = (await receivables.GetDueAsync(job.Charges.First().ConsumerId, token)).OpenItems.ToDictionary(i => i.LedgerEntryId, i => i.Open);
        return job.Charges.OrderByDescending(c => c.CreatedAt).Select(c => new JobChargeDto(c.Id, c.Amount, c.Description, c.Bills, c.ConsumerChargeId is { } i ? billed.GetValueOrDefault(i) : 0,
            c.LedgerEntryId is { } l && c.CancelledAt is null ? open.GetValueOrDefault(l) : null, c.ChargedOn, c.ChargedBy, Times.Utc(c.CancelledAt), c.CancelledBy, c.CancelReason)).ToList();
    }

    /// <summary>The number of an unfinished job this consumer will have to pay for, if any. The account can't close before it is settled.</summary>
    internal static async Task<string?> OpenChargeableAsync(WaterWorksContext db, Guid consumerId, CancellationToken token) =>
        await db.JobOrders.AsNoTracking().Where(j => j.ConsumerId == consumerId && j.IsChargeable && JobTargets.Open.Contains(j.JobState)).Select(j => j.JobNumber).FirstOrDefaultAsync(token);
}
