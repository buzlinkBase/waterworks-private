using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Registry;

public sealed record ActivityPayment(Guid Id, DateOnly Date, string ReceiptNumber, decimal Amount, string Status);
public sealed record ActivityMemo(Guid Id, string? MemoNumber, string Kind, decimal Amount, string Reason, string Status, DateTime CreatedAt);
public sealed record ActivityDiscount(Guid Id, string Name, string Status, DateOnly? ValidFrom, DateOnly? ValidTo);
public sealed record ActivityApplication(Guid Id, string ApplicationNumber, string Status, DateTime CreatedAt);
public sealed record ActivityTransfer(Guid Id, string TransferNumber, string Status, string? FromAddress, string? ToAddress, DateOnly? MovedOn, DateTime CreatedAt);
public sealed record ActivityOrder(Guid Id, string OrderNumber, string Status, decimal AmountDue, DateTime CreatedAt);

/// <summary>
/// What else belongs to a consumer, one list per kind. A list is null when the caller may not see that kind,
/// so the page shows only what the person is allowed to.
/// </summary>
public sealed record ConsumerActivity(
    IReadOnlyList<ActivityPayment>? Payments, IReadOnlyList<ActivityMemo>? Memos, IReadOnlyList<ActivityDiscount>? Discounts,
    IReadOnlyList<ActivityApplication>? Applications, IReadOnlyList<ActivityOrder>? Orders, IReadOnlyList<ActivityTransfer>? Transfers);

public sealed record ActivityAccess(bool Payments, bool Memos, bool Discounts, bool Applications, bool Orders);

public interface IConsumerActivityService
{
    Task<ConsumerActivity> GetAsync(Guid consumerId, ActivityAccess access, CancellationToken token);
}

public sealed class ConsumerActivityService(IUnitOfWorkService uow) : IConsumerActivityService
{
    private readonly WaterWorksContext db = uow.Context;

    private const int Limit = 20;

    public async Task<ConsumerActivity> GetAsync(Guid consumerId, ActivityAccess access, CancellationToken token)
    {
        if (!await db.Consumers.AsNoTracking().AnyAsync(c => c.Id == consumerId, token)) throw new NotFoundException("The consumer");

        var payments = access.Payments ? await db.Payments.AsNoTracking().Where(p => p.ConsumerId == consumerId)
            .OrderByDescending(p => p.TransactionDate).ThenByDescending(p => p.CreatedAt).Take(Limit)
            .Select(p => new ActivityPayment(p.Id, p.TransactionDate, p.ReceiptNumber, p.Amount, p.PaymentState.ToString())).ToListAsync(token) : null;
        var memos = access.Memos ? await db.Adjustments.AsNoTracking().Where(a => a.ConsumerId == consumerId)
            .OrderByDescending(a => a.CreatedAt).Take(Limit)
            .Select(a => new ActivityMemo(a.Id, a.MemoNumber, a.Kind.ToString(), a.Amount, a.Reason, a.AdjustmentState.ToString(), a.CreatedAt)).ToListAsync(token) : null;
        var discounts = access.Discounts ? await db.DiscountEnrollments.AsNoTracking().Where(e => e.ConsumerId == consumerId)
            .OrderByDescending(e => e.CreatedAt).Take(Limit)
            .Select(e => new ActivityDiscount(e.Id, e.DiscountType.Name, e.EnrollmentState.ToString(), e.ValidFrom, e.ValidTo)).ToListAsync(token) : null;
        var apps = access.Applications ? await db.ServiceApplications.AsNoTracking().Where(a => a.ConsumerId == consumerId)
            .OrderByDescending(a => a.CreatedAt).Take(Limit)
            .Select(a => new ActivityApplication(a.Id, a.ApplicationNumber, a.ApplicationState.ToString(), a.CreatedAt)).ToListAsync(token) : null;
        var orders = access.Orders ? await db.DisconnectionOrders.AsNoTracking().Where(o => o.ConsumerId == consumerId)
            .OrderByDescending(o => o.CreatedAt).Take(Limit)
            .Select(o => new ActivityOrder(o.Id, o.OrderNumber, o.OrderState.ToString(), o.AmountDue, o.CreatedAt)).ToListAsync(token) : null;
        // A transfer is a service application too, so it follows the same permission.
        var transfers = access.Applications ? await db.ConnectionTransfers.AsNoTracking().Where(t => t.ConsumerId == consumerId)
            .OrderByDescending(t => t.CreatedAt).Take(Limit)
            .Select(t => new ActivityTransfer(t.Id, t.TransferNumber, t.TransferState.ToString(), t.FromAddress, t.ToAddress, t.MovedOn, t.CreatedAt)).ToListAsync(token) : null;
        return new ConsumerActivity(payments, memos, discounts, apps, orders, transfers);
    }
}
