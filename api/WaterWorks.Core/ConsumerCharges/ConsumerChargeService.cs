using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Billing;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.ConsumerCharges;

/// <summary><see cref="Billed"/> is how many posted bills have carried it so far.</summary>
public sealed record ConsumerChargeDto(Guid Id, Guid ConsumerId, string Name, decimal Amount, int? Bills, int Billed, DateOnly StartDate, bool IsActive, string? Notes);

public sealed record ConsumerChargeRequest(Guid ConsumerId, string? Name, decimal Amount, int? Bills, DateOnly StartDate, string? Notes = null);

public interface IConsumerChargeService
{
    Task<IReadOnlyList<ConsumerChargeDto>> ListAsync(Guid consumerId, CancellationToken token);
    Task<ConsumerChargeDto> SaveAsync(Guid? id, ConsumerChargeRequest request, CancellationToken token);
    Task<ConsumerChargeDto> SetActiveAsync(Guid id, bool active, CancellationToken token);
}

/// <summary>
/// Charges set for one consumer: an installment on a connection or a repair, a promissory note. Each is added to the
/// consumer's bills from its start date, a set number of times (or until stopped).
/// </summary>
public sealed class ConsumerChargeService(IUnitOfWorkService uow) : IConsumerChargeService
{
    private readonly WaterWorksContext db = uow.Context;

    public async Task<IReadOnlyList<ConsumerChargeDto>> ListAsync(Guid consumerId, CancellationToken token)
    {
        var rows = await db.ConsumerCharges.AsNoTracking().Where(c => c.ConsumerId == consumerId).OrderByDescending(c => c.IsActive).ThenBy(c => c.StartDate).ThenBy(c => c.Name).ToListAsync(token);
        var billed = await ConsumerChargeBook.BilledAsync(db, rows.Select(r => r.Id).ToList(), token);
        return rows.Select(c => ToDto(c, billed.GetValueOrDefault(c.Id))).ToList();
    }

    public async Task<ConsumerChargeDto> SaveAsync(Guid? id, ConsumerChargeRequest request, CancellationToken token)
    {
        var checkedRequest = Check(request);

        var charge = id is null ? new ConsumerCharge() : await db.ConsumerCharges.FirstOrDefaultAsync(c => c.Id == id, token) ?? throw new NotFoundException("The charge");
        if (id is null)
        {
            var consumer = await db.Consumers.AsNoTracking().Where(c => c.Id == request.ConsumerId).Select(c => c.ConsumerState).Cast<ConsumerStatus?>().FirstOrDefaultAsync(token)
                ?? throw new NotFoundException("The consumer");
            if (consumer == ConsumerStatus.Closed) throw new RuleException("This account is closed.");
            charge.ConsumerId = request.ConsumerId;
            db.ConsumerCharges.Add(charge);
        }

        var billed = id is null ? 0 : (await ConsumerChargeBook.BilledAsync(db, [charge.Id], token)).GetValueOrDefault(charge.Id);
        if (request.Bills is { } total && total < billed) throw new RuleException($"{billed} bill{(billed == 1 ? " has" : "s have")} already carried this charge, so it can't be set to {total}.");
        // What a posted bill already carried is history: the amount and the start date no longer change.
        if (billed > 0 && (request.Amount != charge.Amount || request.StartDate != charge.StartDate))
            throw new RuleException("Bills have already carried this charge, so its amount and start date can't change. Stop it and add a new one.");

        Apply(charge, checkedRequest);
        await uow.CommitChangesAsync("", token);
        return (await ListAsync(charge.ConsumerId, token)).First(c => c.Id == charge.Id);
    }

    /// <summary>The request with its texts trimmed, once it follows the rules of the form.</summary>
    internal static ConsumerChargeRequest Check(ConsumerChargeRequest request)
    {
        var name = Text.Required(request.Name, "The name", 100);
        if (request.Amount <= 0 || decimal.Round(request.Amount, 2) != request.Amount) throw new RuleException("The amount must be more than 0, with at most two decimals.");
        if (request.Bills is < 1 or > 120) throw new RuleException("The number of bills must be from 1 to 120, or left empty to charge every bill until stopped.");
        return request with { Name = name, Notes = Text.Optional(request.Notes, "The notes", 500) };
    }

    internal static void Apply(ConsumerCharge charge, ConsumerChargeRequest request)
    {
        charge.Name = request.Name!; charge.Amount = request.Amount; charge.Bills = request.Bills; charge.StartDate = request.StartDate; charge.Notes = request.Notes;
    }

    public async Task<ConsumerChargeDto> SetActiveAsync(Guid id, bool active, CancellationToken token)
    {
        var charge = await db.ConsumerCharges.FirstOrDefaultAsync(c => c.Id == id, token) ?? throw new NotFoundException("The charge");
        charge.IsActive = active;
        await uow.CommitChangesAsync("", token);
        return (await ListAsync(charge.ConsumerId, token)).First(c => c.Id == id);
    }

    private static ConsumerChargeDto ToDto(ConsumerCharge c, int billed) => new(c.Id, c.ConsumerId, c.Name, c.Amount, c.Bills, billed, c.StartDate, c.IsActive, c.Notes);
}

/// <summary>The active charges of a set of consumers and how many bills each has already carried, read once for a bill run.</summary>
public sealed class ConsumerChargeBook
{
    private readonly ILookup<Guid, ConsumerCharge> _byConsumer;
    private readonly Dictionary<Guid, int> _billed;

    private ConsumerChargeBook(ILookup<Guid, ConsumerCharge> byConsumer, Dictionary<Guid, int> billed) { _byConsumer = byConsumer; _billed = billed; }

    public static async Task<ConsumerChargeBook> LoadAsync(WaterWorksContext db, IReadOnlyCollection<Guid> consumerIds, CancellationToken token)
    {
        var charges = await db.ConsumerCharges.AsNoTracking().Where(c => c.IsActive && consumerIds.Contains(c.ConsumerId)).ToListAsync(token);
        return new ConsumerChargeBook(charges.ToLookup(c => c.ConsumerId), await BilledAsync(db, charges.Select(c => c.Id).ToList(), token));
    }

    /// <summary>How many posted bills carry each charge: counted from the bill lines, so making the bills again never counts twice.</summary>
    public static async Task<Dictionary<Guid, int>> BilledAsync(WaterWorksContext db, IReadOnlyList<Guid> chargeIds, CancellationToken token) =>
        chargeIds.Count == 0 ? [] : await db.BillLines.AsNoTracking()
            .Where(l => l.ConsumerChargeId != null && chargeIds.Contains(l.ConsumerChargeId!.Value) && l.Bill.BillState != BillStatus.Draft)
            .GroupBy(l => l.ConsumerChargeId!.Value).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N, token);

    /// <summary>The lines this consumer's next bill carries: each charge that has started and has bills left, worded "Name (3 of 6)".</summary>
    public IReadOnlyList<ConsumerChargeInput> For(Guid consumerId, DateOnly billDate) =>
        _byConsumer[consumerId].Where(c => c.StartDate <= billDate)
            .Select(c => (Charge: c, Billed: _billed.GetValueOrDefault(c.Id)))
            .Where(x => x.Charge.Bills is null || x.Billed < x.Charge.Bills)
            .Select(x => new ConsumerChargeInput(x.Charge.Id, x.Charge.Bills is { } total ? $"{x.Charge.Name} ({x.Billed + 1} of {total})" : x.Charge.Name, x.Charge.Amount)).ToList();
}
