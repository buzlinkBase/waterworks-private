using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Disconnections;
using WaterWorks.Core.Numbering;
using WaterWorks.Core.Readings;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Maintenance;

/// <param name="ConsumersAffected">Null: everyone active in the zones.</param>
public sealed record InterruptionRequest(InterruptionKind Kind, string? Reason, IReadOnlyList<Guid>? ZoneIds, DateTimeOffset StartsAt, DateTimeOffset ExpectedEndAt, string? Areas = null, string? Advice = null, Guid? JobOrderId = null, int? ConsumersAffected = null, string? Notes = null);

public sealed record InterruptionZoneDto(Guid Id, string Name, string Barangay);
public sealed record InterruptionDto(Guid Id, string InterruptionNumber, InterruptionKind Kind, InterruptionStatus Status, string Reason, string? Areas, string? Advice, Guid? JobOrderId, string? JobNumber, DateTime StartsAt, DateTime ExpectedEndAt,
    DateTime? RestoredAt, decimal? Hours, bool IsLate, int ConsumersAffected, string RecordedBy, string? Notes, IReadOnlyList<InterruptionZoneDto> Zones);

public sealed record InterruptionQuery(string? Status = null, Guid? JobOrderId = null, int Page = 1, int PageSize = 25);

public interface IInterruptionService
{
    Task<PagedResult<InterruptionDto>> SearchAsync(InterruptionQuery query, CancellationToken token);
    Task<InterruptionDto> GetAsync(Guid id, CancellationToken token);
    Task<InterruptionDto> SaveAsync(Guid? id, InterruptionRequest request, CancellationToken token);
    Task<InterruptionDto> RestoreAsync(Guid id, StepRequest request, CancellationToken token);
    Task<InterruptionDto> CancelAsync(Guid id, DecisionRequest request, CancellationToken token);
}

/// <summary>Water off for some zones: announced ahead, or because something broke.</summary>
public sealed class InterruptionService(IUnitOfWorkService uow, INumberSeriesService numbers, ICurrentUser user, TimeProvider clock) : IInterruptionService
{
    private readonly WaterWorksContext db = uow.Context;
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<InterruptionDto> SaveAsync(Guid? id, InterruptionRequest r, CancellationToken token)
    {
        if (!Enum.IsDefined(r.Kind)) throw new RuleException("Choose whether it is planned or an emergency.");
        var (starts, ends) = (r.StartsAt.UtcDateTime, r.ExpectedEndAt.UtcDateTime);
        if (ends <= starts) throw new RuleException("The water can't be back before it goes off.");
        if (ends - starts > TimeSpan.FromDays(60)) throw new RuleException("An interruption can be at most 60 days. Check the dates.");
        var zones = (r.ZoneIds ?? []).Distinct().ToList();
        if (zones.Count == 0) throw new RuleException("Choose at least one zone.");
        if (await db.Zones.CountAsync(z => zones.Contains(z.Id), token) != zones.Count) throw new RuleException("Choose zones of this location.");
        if (r.JobOrderId is { } job && !await db.JobOrders.AnyAsync(j => j.Id == job, token)) throw new NotFoundException("The job order");
        if (r.ConsumersAffected is < 0) throw new RuleException("The number of consumers can't be negative.");
        var (reason, areas, advice, notes) = (Text.Required(r.Reason, "The reason", 300), Text.Optional(r.Areas, "The areas", 1000), Text.Optional(r.Advice, "The advice", 1000), Text.Optional(r.Notes, "The note", 500));

        WaterInterruption row;
        if (id is null)
        {
            row = new WaterInterruption { Id = Guid.CreateVersion7(), InterruptionNumber = await numbers.NextAsync(NumberSeriesCodes.Interruption, token), RecordedBy = user.Name ?? "Unknown" };
            db.WaterInterruptions.Add(row);
        }
        else
        {
            row = await OpenAsync(id.Value, token);
            db.WaterInterruptionZones.RemoveRange(row.Zones.Where(z => !zones.Contains(z.ZoneId)).ToList());
        }
        foreach (var z in zones.Where(z => row.Zones.All(x => x.ZoneId != z)).ToList()) db.WaterInterruptionZones.Add(new WaterInterruptionZone { Id = Guid.CreateVersion7(), InterruptionId = row.Id, ZoneId = z });
        (row.Kind, row.Reason, row.Areas, row.Advice, row.Notes, row.JobOrderId, row.StartsAt, row.ExpectedEndAt) = (r.Kind, reason, areas, advice, notes, r.JobOrderId, starts, ends);
        row.ConsumersAffected = r.ConsumersAffected ?? await db.Consumers.CountAsync(c => zones.Contains(c.ZoneId) && c.ConsumerState == ConsumerStatus.Active, token);
        row.InterruptionState = starts <= Now ? InterruptionStatus.Ongoing : InterruptionStatus.Scheduled;
        await SaveAsync(token);
        return await GetAsync(row.Id, token);
    }

    private async Task<WaterInterruption> OpenAsync(Guid id, CancellationToken token)
    {
        var row = await db.WaterInterruptions.Include(i => i.Zones).FirstOrDefaultAsync(i => i.Id == id, token) ?? throw new NotFoundException("The interruption");
        return row.InterruptionState is InterruptionStatus.Scheduled or InterruptionStatus.Ongoing ? row : throw new RuleException("This interruption is over, so it can't change.");
    }

    public async Task<InterruptionDto> RestoreAsync(Guid id, StepRequest r, CancellationToken token)
    {
        var row = await OpenAsync(id, token);
        var at = r.At?.UtcDateTime ?? Now;
        if (at > Now.AddMinutes(5)) throw new RuleException("The water can't be back in the future.");
        if (at < row.StartsAt) throw new RuleException("The water can't be back before it went off. If it never went off, cancel it.");
        (row.InterruptionState, row.RestoredAt) = (InterruptionStatus.Restored, at);
        if (Text.Optional(r.Note, "The note", 500) is { } note) row.Notes = note;
        await SaveAsync(token);
        return await GetAsync(id, token);
    }

    public async Task<InterruptionDto> CancelAsync(Guid id, DecisionRequest r, CancellationToken token)
    {
        var row = await OpenAsync(id, token);
        row.Notes = Text.Required(r.Reason, "The reason", 500);
        row.InterruptionState = InterruptionStatus.Cancelled;
        await SaveAsync(token);
        return await GetAsync(id, token);
    }

    private async Task SaveAsync(CancellationToken token)
    {
        try { await uow.CommitChangesAsync("", token); }
        catch (DbUpdateConcurrencyException) { throw new RuleException("Someone else just changed this. Refresh and try again."); }
    }

    private IQueryable<WaterInterruption> Query() => db.WaterInterruptions.AsNoTracking().Include(i => i.JobOrder).Include(i => i.Zones).ThenInclude(z => z.Zone).ThenInclude(z => z.Barangay);

    public async Task<PagedResult<InterruptionDto>> SearchAsync(InterruptionQuery query, CancellationToken token)
    {
        var (page, size, now) = (Math.Max(1, query.Page), Math.Clamp(query.PageSize, 1, 100), Now);
        var q = Query();
        if (query.JobOrderId is { } job) q = q.Where(i => i.JobOrderId == job);
        // One planned for a time that has come is going on, without anyone saying so.
        q = query.Status switch
        {
            null or "" => q,
            "Open" => q.Where(i => i.InterruptionState == InterruptionStatus.Scheduled || i.InterruptionState == InterruptionStatus.Ongoing),
            nameof(InterruptionStatus.Scheduled) => q.Where(i => i.InterruptionState == InterruptionStatus.Scheduled && i.StartsAt > now),
            nameof(InterruptionStatus.Ongoing) => q.Where(i => i.InterruptionState == InterruptionStatus.Ongoing || (i.InterruptionState == InterruptionStatus.Scheduled && i.StartsAt <= now)),
            nameof(InterruptionStatus.Restored) => q.Where(i => i.InterruptionState == InterruptionStatus.Restored),
            nameof(InterruptionStatus.Cancelled) => q.Where(i => i.InterruptionState == InterruptionStatus.Cancelled),
            _ => throw new RuleException("Unknown status."),
        };
        var total = await q.CountAsync(token);
        var rows = await q.OrderByDescending(i => i.StartsAt).Skip((page - 1) * size).Take(size).ToListAsync(token);
        return new PagedResult<InterruptionDto>(rows.Select(i => ToDto(i, now)).ToList(), total, page, size);
    }

    public async Task<InterruptionDto> GetAsync(Guid id, CancellationToken token) => ToDto(await Query().FirstOrDefaultAsync(i => i.Id == id, token) ?? throw new NotFoundException("The interruption"), Now);

    internal static InterruptionStatus StateOf(WaterInterruption i, DateTime now) => i.InterruptionState == InterruptionStatus.Scheduled && i.StartsAt <= now ? InterruptionStatus.Ongoing : i.InterruptionState;

    /// <summary>How long the water was off, or has been off so far.</summary>
    internal static decimal? HoursOf(WaterInterruption i, DateTime now) => StateOf(i, now) switch
    {
        InterruptionStatus.Restored => Math.Round((decimal)(i.RestoredAt!.Value - i.StartsAt).TotalHours, 2),
        InterruptionStatus.Ongoing => Math.Round((decimal)(now - i.StartsAt).TotalHours, 2),
        _ => null,
    };

    private static InterruptionDto ToDto(WaterInterruption i, DateTime now) => new(i.Id, i.InterruptionNumber, i.Kind, StateOf(i, now), i.Reason, i.Areas, i.Advice, i.JobOrderId, i.JobOrder?.JobNumber, Times.Utc(i.StartsAt), Times.Utc(i.ExpectedEndAt),
        Times.Utc(i.RestoredAt), HoursOf(i, now), (i.RestoredAt ?? now) > i.ExpectedEndAt && i.InterruptionState != InterruptionStatus.Cancelled, i.ConsumersAffected, i.RecordedBy, i.Notes,
        i.Zones.Select(z => new InterruptionZoneDto(z.ZoneId, z.Zone.Name, z.Zone.Barangay.Name)).OrderBy(z => z.Barangay).ThenBy(z => z.Name).ToList());
}
