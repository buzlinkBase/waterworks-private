using System.Globalization;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Readings;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Domain.Setup;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Disconnections;

/// <summary>Status: Waiting, Kept, Broken, Cancelled. <see cref="Paid"/>: received toward it so far. <see cref="Holds"/>: it keeps the consumer off the list now.</summary>
public sealed record PromiseDto(
    Guid Id, Guid ConsumerId, string AccountNo, string ConsumerName, DateOnly PromisedOn, decimal Amount, decimal Paid, string Status, bool Holds,
    string? Note, DateOnly RecordedOn, string RecordedBy, DateTime? CancelledAt, string? CancelledBy);

public sealed record PromiseLimit(int DaysAhead);
public sealed record PromiseRequest(DateOnly? PromisedOn, decimal Amount, string? Note);

public interface IPaymentPromiseService
{
    /// <summary>The latest first: one consumer's, or everyone's of the last 90 days and those still to come.</summary>
    Task<IReadOnlyList<PromiseDto>> GetAsync(Guid? consumerId, CancellationToken token);
    /// <summary>The location's limit, for whoever records a promise: they may not be allowed to see the settings.</summary>
    Task<PromiseLimit> GetLimitAsync(CancellationToken token);
    Task<PromiseDto> RecordAsync(Guid consumerId, PromiseRequest request, CancellationToken token);
    Task<PromiseDto> CancelAsync(Guid id, CancellationToken token);
}

/// <summary>Promises to pay: a consumer who gives a day is not listed for disconnection for unpaid bills until it has passed.</summary>
public sealed class PaymentPromiseService(IUnitOfWorkService uow, ICurrentUser user, TimeProvider clock) : IPaymentPromiseService
{
    /// <summary>How far ahead a promise can be until the location sets its own, and the most it can set, so a promise does not keep someone off the list for good.</summary>
    public const int DefaultDaysAhead = 30;
    public const int MostDaysAhead = 90;
    private const int DaysShown = 90;

    private static readonly DisconnectionStatus[] InProgress =
        [DisconnectionStatus.Pending, DisconnectionStatus.Approved, DisconnectionStatus.Disconnected, DisconnectionStatus.Reconnecting];

    private readonly WaterWorksContext db = uow.Context;
    private DateOnly Today => LocalClock.Today(clock);

    /// <summary>The promises that keep their consumer off the list on a day.</summary>
    internal static Expression<Func<PaymentPromise, bool>> HoldsOn(DateOnly day) => p => p.CancelledAt == null && p.PromisedOn >= day;

    public async Task<IReadOnlyList<PromiseDto>> GetAsync(Guid? consumerId, CancellationToken token)
    {
        var from = Today.AddDays(-DaysShown);
        var q = db.PaymentPromises.AsNoTracking();
        return await ReadAsync(db, consumerId is { } id ? q.Where(p => p.ConsumerId == id) : q.Where(p => p.PromisedOn >= from), Today, token);
    }

    public async Task<PromiseLimit> GetLimitAsync(CancellationToken token) => new(await ReadDaysAheadAsync(db, token));

    internal static async Task<int> ReadDaysAheadAsync(WaterWorksContext db, CancellationToken token)
    {
        var text = await db.LocationSettings.AsNoTracking().Where(s => s.Key == SettingKeys.DisconnectionPromiseDays).Select(s => s.Value).FirstOrDefaultAsync(token);
        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var days) ? Math.Clamp(days, 1, MostDaysAhead) : DefaultDaysAhead;
    }

    public async Task<PromiseDto> RecordAsync(Guid consumerId, PromiseRequest request, CancellationToken token)
    {
        var today = Today;
        var consumer = await db.Consumers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == consumerId, token) ?? throw new NotFoundException("The consumer");
        if (consumer.ConsumerState != ConsumerStatus.Active) throw new RuleException("Only an active consumer can promise to pay.");
        var day = request.PromisedOn ?? throw new RuleException("Choose the day they promised to pay by.");
        if (day < today) throw new RuleException("The day they promised can't be in the past.");
        var most = await ReadDaysAheadAsync(db, token);
        if (day > today.AddDays(most)) throw new RuleException($"A promise can be at most {most} {(most == 1 ? "day" : "days")} ahead.");
        if (request.Amount <= 0 || decimal.Round(request.Amount, 2) != request.Amount) throw new RuleException("The amount must be more than 0, with at most two decimals.");
        var note = Text.Optional(request.Note, "The note", 500);

        var balance = await db.LedgerEntries.AsNoTracking().Where(l => l.ConsumerId == consumerId).SumAsync(l => l.Debit - l.Credit, token);
        if (balance <= 0) throw new RuleException("This consumer owes nothing.");
        if (request.Amount > balance) throw new RuleException(string.Create(CultureInfo.InvariantCulture, $"The consumer owes {balance:N2}. The promise can't be more than that."));

        var order = await db.DisconnectionOrders.AsNoTracking().Where(o => o.ConsumerId == consumerId && InProgress.Contains(o.OrderState)).Select(o => o.OrderNumber).FirstOrDefaultAsync(token);
        if (order is not null) throw new RuleException($"{order} is already in progress for this consumer. Cancel or reject it first, then record the promise.");
        if ((await ReadAsync(db, db.PaymentPromises.AsNoTracking().Where(p => p.ConsumerId == consumerId).Where(HoldsOn(today)), today, token)).FirstOrDefault(p => p.Status == "Waiting") is { } open)
            throw new RuleException($"They already promised to pay by {Day(open.PromisedOn)}. Cancel that promise first to change it.");

        var promise = new PaymentPromise
        {
            Id = Guid.CreateVersion7(), ConsumerId = consumerId, PromisedOn = day, Amount = request.Amount, Note = note, RecordedOn = today, RecordedBy = user.Name ?? "Unknown",
        };
        db.PaymentPromises.Add(promise);
        await uow.CommitChangesAsync("", token);
        return await OneAsync(promise.Id, token);
    }

    public async Task<PromiseDto> CancelAsync(Guid id, CancellationToken token)
    {
        var promise = await db.PaymentPromises.FirstOrDefaultAsync(p => p.Id == id, token) ?? throw new NotFoundException("The promise");
        if (promise.CancelledAt is not null) throw new RuleException("This promise is already cancelled.");
        if (promise.PromisedOn < Today) throw new RuleException("The day promised has passed, so there is nothing to cancel.");
        (promise.CancelledAt, promise.CancelledBy) = (clock.GetUtcNow().UtcDateTime, user.Name ?? "Unknown");
        await uow.CommitChangesAsync("", token);
        return await OneAsync(id, token);
    }

    private async Task<PromiseDto> OneAsync(Guid id, CancellationToken token) => (await ReadAsync(db, db.PaymentPromises.AsNoTracking().Where(p => p.Id == id), Today, token)).Single();

    internal static string Day(DateOnly day) => day.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture);

    /// <summary>
    /// Promises with what was paid toward each: the payments made from the day it was given to the day promised, and recorded after it.
    /// A payment sent in late by a biller counts by the day it was made; a reversed one does not count.
    /// </summary>
    internal static async Task<IReadOnlyList<PromiseDto>> ReadAsync(WaterWorksContext db, IQueryable<PaymentPromise> query, DateOnly today, CancellationToken token)
    {
        var rows = await query.OrderByDescending(p => p.PromisedOn).ThenByDescending(p => p.CreatedAt)
            .Select(p => new { Promise = p, p.Consumer.AccountNo, p.Consumer.Name }).ToListAsync(token);
        if (rows.Count == 0) return [];
        var ids = rows.Select(r => r.Promise.ConsumerId).Distinct().ToList();
        var from = rows.Min(r => r.Promise.RecordedOn);
        var payments = (await db.Payments.AsNoTracking().Where(p => ids.Contains(p.ConsumerId) && p.PaymentState == PaymentStatus.Posted && p.TransactionDate >= from)
            .Select(p => new { p.ConsumerId, p.TransactionDate, p.CreatedAt, p.Amount }).ToListAsync(token)).ToLookup(p => p.ConsumerId);
        return rows.Select(r =>
        {
            var p = r.Promise;
            var paid = payments[p.ConsumerId].Where(x => x.TransactionDate >= p.RecordedOn && x.TransactionDate <= p.PromisedOn && x.CreatedAt >= p.CreatedAt).Sum(x => x.Amount);
            var status = p.CancelledAt is not null ? "Cancelled" : paid >= p.Amount ? "Kept" : p.PromisedOn < today ? "Broken" : "Waiting";
            return new PromiseDto(p.Id, p.ConsumerId, r.AccountNo, r.Name, p.PromisedOn, p.Amount, paid, status, p.CancelledAt is null && p.PromisedOn >= today,
                p.Note, p.RecordedOn, p.RecordedBy, p.CancelledAt, p.CancelledBy);
        }).ToList();
    }
}
