using Microsoft.EntityFrameworkCore;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Approvals;

/// <summary>Turns each kind of request into what the engine works with.</summary>
public static class ApprovalSubjects
{
    public static ApprovalSubject From(Adjustment a) => new(
        ApprovalType.Memo, a.Id, $"{a.Kind} memo · {a.Consumer.Name}", a.Reason, a.Amount, a.RequestedByUserId, a.RequestedBy, a.CreatedAt,
        a.AdjustmentState == AdjustmentStatus.PartlyApproved && a.FirstApprovedByUserId is { } first ? (first, a.FirstApprovedBy ?? "Unknown") : null);

    public static ApprovalSubject From(DiscountEnrollment e) => new(
        ApprovalType.Discount, e.Id, $"{e.DiscountType.Name} · {e.Consumer.Name}", (e.Notes ?? "Discount application") + (e.VatExempt ?? e.DiscountType.ExemptsVat ? " · No E-VAT" : ""), null, e.RequestedByUserId, e.RequestedBy, e.CreatedAt);

    public static ApprovalSubject From(ServiceApplication a) => new(
        ApprovalType.Connection, a.Id, $"{a.ApplicationNumber} · {a.ApplicantName}", (a.Address ?? "New connection") + (a.VatExempt ? " · VAT exempt" : ""), a.Fees.Sum(f => f.Amount), a.RequestedByUserId, a.RequestedBy, a.CreatedAt);

    public static ApprovalSubject From(DisconnectionOrder o) => new(
        ApprovalType.Disconnection, o.Id, $"{o.OrderNumber} · {o.Consumer.Name}", ReasonOf(o), o.AmountDue, o.RequestedByUserId, o.RequestedBy, o.CreatedAt);

    public static ApprovalSubject From(ConnectionTransfer t) => new(
        ApprovalType.Transfer, t.Id, $"{t.TransferNumber} · {t.Consumer.Name}", DetailOf(t), t.Charges.Sum(c => c.Amount), t.RequestedByUserId, t.RequestedBy, t.CreatedAt);

    public static ApprovalSubject From(JobOrder j) => new(
        ApprovalType.JobOrder, j.Id, $"{j.JobNumber} · {j.ProblemType.Name}", j.Description, j.EstimatedCost, j.RequestedByUserId, j.RequestedBy, j.RequestedAt);

    /// <summary>Where to, and the exception the approver is asked to allow.</summary>
    private static string DetailOf(ConnectionTransfer t)
    {
        var place = t.Kind == TransferKind.Relocation ? "Within the same property" : $"To {t.ToAddress}, {t.ToRoute.Name}";
        return t.UnpaidException is { } why ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{place}. Asks to move with {t.OwedWhenRequested:N2} unpaid: {why}") : place;
    }

    /// <summary>The reason, with the first day the service may be cut when the consumer chose one.</summary>
    public static string ReasonOf(DisconnectionOrder o) =>
        o.WantedOn is { } day ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{o.Reason}, not before {day:MMM d, yyyy}") : o.Reason;

    /// <summary>Everything waiting for a decision in this location.</summary>
    public static async Task<List<ApprovalSubject>> PendingAsync(WaterWorksContext db, CancellationToken token)
    {
        var memos = await db.Adjustments.AsNoTracking().Include(a => a.Consumer)
            .Where(a => a.AdjustmentState == AdjustmentStatus.Pending || a.AdjustmentState == AdjustmentStatus.PartlyApproved).ToListAsync(token);
        var discounts = await db.DiscountEnrollments.AsNoTracking().Include(e => e.Consumer).Include(e => e.DiscountType)
            .Where(e => e.EnrollmentState == EnrollmentStatus.Pending).ToListAsync(token);
        var connections = await db.ServiceApplications.AsNoTracking().Include(a => a.Fees)
            .Where(a => a.ApplicationState == ApplicationStatus.Inspected).ToListAsync(token);
        var orders = await db.DisconnectionOrders.AsNoTracking().Include(o => o.Consumer)
            .Where(o => o.OrderState == DisconnectionStatus.Pending).ToListAsync(token);
        var transfers = await db.ConnectionTransfers.AsNoTracking().Include(t => t.Consumer).Include(t => t.ToRoute).Include(t => t.Charges)
            .Where(t => t.TransferState == TransferStatus.ForApproval).ToListAsync(token);
        var jobs = await db.JobOrders.AsNoTracking().Include(j => j.ProblemType).Where(j => j.JobState == JobOrderStatus.ForApproval).ToListAsync(token);
        return [.. memos.Select(From), .. discounts.Select(From), .. connections.Select(From), .. orders.Select(From), .. transfers.Select(From), .. jobs.Select(From)];
    }
}
