using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Readings;
using WaterWorks.Domain.Entities;
using WaterWorks.Domain.Setup;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Disputes;

public sealed record DisputeDto(Guid Id, string BillNumber, Guid ConsumerId, string AccountNo, string ConsumerName, decimal BillAmount, string Reason,
    string Status, string RaisedBy, DateTime RaisedAt, string? ClosedBy, DateTime? ClosedAt, string? Outcome);
public sealed record RaiseDisputeRequest(string? BillNumber, string? Reason);
public sealed record CloseDisputeRequest(string? Outcome, bool Withdrawn);
public sealed record DisputeRulesDto(bool HoldPenalty, bool HoldDisconnection);

public interface IDisputeService
{
    Task<DisputeRulesDto> GetRulesAsync(CancellationToken token);
    Task<DisputeRulesDto> SaveRulesAsync(DisputeRulesDto request, CancellationToken token);
    Task<IReadOnlyList<DisputeDto>> ListAsync(bool openOnly, CancellationToken token);
    Task<DisputeDto> RaiseAsync(RaiseDisputeRequest request, CancellationToken token);
    Task<DisputeDto> CloseAsync(Guid id, CloseDisputeRequest request, CancellationToken token);
}

public sealed class DisputeService(IUnitOfWorkService uow, ICurrentUser user, TimeProvider clock) : IDisputeService
{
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
        return await q.OrderByDescending(d => d.CreatedAt).Take(500).Select(d => new DisputeDto(d.Id, d.Bill.BillNumber ?? "", d.ConsumerId, d.Consumer.AccountNo, d.Consumer.Name,
            d.Bill.TotalDue, d.Reason, d.DisputeState.ToString(), d.RaisedBy, d.CreatedAt, d.ClosedBy, d.ClosedAt, d.Outcome)).ToListAsync(token);
    }

    public async Task<DisputeDto> RaiseAsync(RaiseDisputeRequest request, CancellationToken token)
    {
        var number = Text.Required(request.BillNumber, "The bill number", 40);
        var reason = Text.Required(request.Reason, "The reason", 500);
        var bill = await db.Bills.FirstOrDefaultAsync(b => b.BillNumber == number, token) ?? throw new RuleException($"There is no posted bill numbered {number}.");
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
        var d = await db.BillDisputes.FirstOrDefaultAsync(x => x.Id == id, token) ?? throw new NotFoundException("The dispute");
        if (d.DisputeState != DisputeStatus.Open) throw new RuleException("This dispute is already closed.");
        d.Outcome = Text.Required(request.Outcome, "The outcome", 500);
        d.DisputeState = request.Withdrawn ? DisputeStatus.Withdrawn : DisputeStatus.Resolved;
        d.ClosedBy = user.Name ?? "Unknown"; d.ClosedAt = clock.GetUtcNow().UtcDateTime;
        await uow.CommitChangesAsync("", token);
        return (await ListAsync(false, token)).First(x => x.Id == id);
    }
}
