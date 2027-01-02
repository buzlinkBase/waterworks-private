using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Disconnections;
using WaterWorks.Core.Numbering;
using WaterWorks.Core.Readings;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Maintenance;

public sealed record ReportProblemRequest(Guid ProblemTypeId, RequestSource Source, string? Description, string? ReporterName, string? ReporterContact = null, MaintenancePriority? Priority = null,
    Guid? ConsumerId = null, Guid? AssetId = null, Guid? ZoneId = null, string? Address = null, decimal? Latitude = null, decimal? Longitude = null, DateTimeOffset? ReportedAt = null);

public sealed record ServiceRequestDto(Guid Id, string RequestNumber, ServiceRequestStatus Status, RequestSource Source, Guid ProblemTypeId, string ProblemType, MaintenancePriority Priority, string Description,
    Guid? ConsumerId, string? AccountNo, string? ConsumerName, Guid? AssetId, string? AssetName, Guid? ZoneId, string? ZoneName, string? Address, decimal? Latitude, decimal? Longitude,
    string ReporterName, string? ReporterContact, DateTime ReportedAt, string TakenBy, DateTime? AcknowledgedAt, string? AcknowledgedBy, Guid? JobOrderId, string? JobNumber, JobOrderStatus? JobStatus,
    Guid? DuplicateOfId, string? DuplicateOf, DateTime? ResolvedAt, string? ResolvedBy, string? Resolution);

/// <param name="Status">A status, "Waiting" for the ones nobody decided on, "Open" for every unfinished one, or empty for all.</param>
public sealed record ServiceRequestQuery(string? Search = null, string? Status = null, MaintenancePriority? Priority = null, Guid? ProblemTypeId = null, Guid? ZoneId = null, Guid? ConsumerId = null, int Page = 1, int PageSize = 25);

public sealed record SimilarQuery(Guid? ProblemTypeId = null, Guid? ConsumerId = null, Guid? AssetId = null, decimal? Latitude = null, decimal? Longitude = null, Guid? ExceptId = null);

/// <summary>An unfinished report or job that may be about the same problem.</summary>
/// <param name="Kind">"request" or "job".</param>
/// <param name="Why">"Same consumer", "Same asset" or the distance.</param>
public sealed record SimilarProblem(string Kind, Guid Id, string Number, string ProblemType, string Description, string? Address, string Status, DateTime ReportedAt, string Why);

public sealed record AttachRequest(Guid JobOrderId);
public sealed record DuplicateRequest(Guid OfId);

public interface IServiceRequestService
{
    Task<PagedResult<ServiceRequestDto>> SearchAsync(ServiceRequestQuery query, CancellationToken token);
    Task<ServiceRequestDto> GetAsync(Guid id, CancellationToken token);
    Task<IReadOnlyList<SimilarProblem>> SimilarAsync(SimilarQuery query, CancellationToken token);
    Task<ServiceRequestDto> ReportAsync(ReportProblemRequest request, CancellationToken token);
    Task<ServiceRequestDto> UpdateAsync(Guid id, ReportProblemRequest request, CancellationToken token);

    /// <summary>The office saw it. Anything else done with it counts as seeing it too.</summary>
    Task<ServiceRequestDto> AcknowledgeAsync(Guid id, CancellationToken token);
    Task<ServiceRequestDto> AttachAsync(Guid id, AttachRequest request, CancellationToken token);
    Task<ServiceRequestDto> DuplicateAsync(Guid id, DuplicateRequest request, CancellationToken token);
    Task<ServiceRequestDto> NoActionAsync(Guid id, DecisionRequest request, CancellationToken token);
}

/// <summary>Problems people report, and what the office decides to do about each. Making a job order of one is <see cref="IJobOrderService.CreateAsync"/>.</summary>
public sealed class ServiceRequestService(IUnitOfWorkService uow, INumberSeriesService numbers, ICurrentUser user, TimeProvider clock) : IServiceRequestService
{
    private readonly WaterWorksContext db = uow.Context;
    private static readonly ServiceRequestStatus[] Unfinished = [ServiceRequestStatus.Open, ServiceRequestStatus.InProgress];

    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private string Me => user.Name ?? "Unknown";

    public async Task<ServiceRequestDto> ReportAsync(ReportProblemRequest r, CancellationToken token)
    {
        var at = r.ReportedAt?.UtcDateTime ?? Now;
        if (at > Now.AddMinutes(5)) throw new RuleException("The report can't be in the future.");
        var row = new ServiceRequest { Id = Guid.CreateVersion7(), RequestNumber = await numbers.NextAsync(NumberSeriesCodes.ServiceRequest, token), ReportedAt = at > Now ? Now : at, TakenBy = Me };
        await FillAsync(row, r, token);
        db.ServiceRequests.Add(row);
        await SaveAsync(token);
        return await GetAsync(row.Id, token);
    }

    public async Task<ServiceRequestDto> UpdateAsync(Guid id, ReportProblemRequest r, CancellationToken token)
    {
        var row = await WaitingAsync(id, token);
        await FillAsync(row, r, token);
        await SaveAsync(token);
        return await GetAsync(id, token);
    }

    private async Task FillAsync(ServiceRequest row, ReportProblemRequest r, CancellationToken token)
    {
        var type = await db.ProblemTypes.AsNoTracking().FirstOrDefaultAsync(t => t.Id == r.ProblemTypeId, token) ?? throw new RuleException("Choose what the problem is.");
        if (!type.IsActive && row.ProblemTypeId != type.Id) throw new RuleException("This problem type is inactive.");
        if (!Enum.IsDefined(r.Source)) throw new RuleException("Choose how it was reported.");
        var priority = r.Priority ?? type.DefaultPriority;
        if (!Enum.IsDefined(priority)) throw new RuleException("Choose the priority.");
        var place = await Place.ResolveAsync(db, r.ConsumerId, r.AssetId, r.ZoneId, r.Address, r.Latitude, r.Longitude, token);
        (row.ProblemTypeId, row.Source, row.Priority, row.Description) = (type.Id, r.Source, priority, Text.Required(r.Description, "What is wrong", 1000));
        (row.ConsumerId, row.AssetId, row.ZoneId, row.Address, row.Latitude, row.Longitude) = (place.ConsumerId, place.AssetId, place.ZoneId, place.Address, place.Latitude, place.Longitude);
        row.ReporterName = Text.Optional(r.ReporterName, "Who reported it", 200) ?? place.ContactName ?? throw new RuleException("Who reported it is required.");
        row.ReporterContact = Text.Optional(r.ReporterContact, "The contact number", 100) ?? place.ContactNo;
    }

    public async Task<IReadOnlyList<SimilarProblem>> SimilarAsync(SimilarQuery q, CancellationToken token)
    {
        var meters = (await MaintenanceRules.ReadAsync(db, token)).NearbyMeters;
        // A box around the place first, so the database does most of the leaving out. A degree is about 111 km.
        var pinned = q is { Latitude: not null, Longitude: not null };
        var (lat, lon) = (q.Latitude ?? 0m, q.Longitude ?? 0m);
        var dLat = meters / 111_000m;
        var dLon = dLat / (decimal)Math.Max(0.01, Math.Cos((double)lat * Math.PI / 180));
        var (south, north, west, east) = (lat - dLat, lat + dLat, lon - dLon, lon + dLon);

        var requests = await db.ServiceRequests.AsNoTracking().Where(r => r.RequestState == ServiceRequestStatus.Open && r.Id != q.ExceptId
                && ((q.ConsumerId != null && r.ConsumerId == q.ConsumerId) || (q.AssetId != null && r.AssetId == q.AssetId)
                    || (pinned && (q.ProblemTypeId == null || r.ProblemTypeId == q.ProblemTypeId) && r.Latitude >= south && r.Latitude <= north && r.Longitude >= west && r.Longitude <= east)))
            .Select(r => new { Kind = "request", r.Id, Number = r.RequestNumber, Type = r.ProblemType.Name, r.Description, r.Address, State = r.RequestState.ToString(), r.ReportedAt, r.ConsumerId, r.AssetId, r.Latitude, r.Longitude }).ToListAsync(token);
        var jobs = await db.JobOrders.AsNoTracking().Where(r => JobTargets.Open.Contains(r.JobState)
                && ((q.ConsumerId != null && r.ConsumerId == q.ConsumerId) || (q.AssetId != null && r.AssetId == q.AssetId)
                    || (pinned && (q.ProblemTypeId == null || r.ProblemTypeId == q.ProblemTypeId) && r.Latitude >= south && r.Latitude <= north && r.Longitude >= west && r.Longitude <= east)))
            .Select(r => new { Kind = "job", r.Id, Number = r.JobNumber, Type = r.ProblemType.Name, r.Description, r.Address, State = r.JobState.ToString(), r.ReportedAt, r.ConsumerId, r.AssetId, r.Latitude, r.Longitude }).ToListAsync(token);

        return jobs.Concat(requests).Select(r =>
        {
            var far = pinned && r is { Latitude: { } y, Longitude: { } x } ? Place.Meters(lat, lon, y, x) : (double?)null;
            var why = q.ConsumerId is { } c && r.ConsumerId == c ? "Same consumer" : q.AssetId is { } a && r.AssetId == a ? "Same asset" : far <= meters ? $"{far:0} m away" : null;
            return (Row: why is null ? null : new SimilarProblem(r.Kind, r.Id, r.Number, r.Type, r.Description, r.Address, r.State, Times.Utc(r.ReportedAt), why), Far: far ?? 0);
        }).Where(x => x.Row is not null).OrderBy(x => x.Far).Select(x => x.Row!).Take(20).ToList();
    }

    // ── What the office decides ────────────────────────────────────────────────────────────────────

    private async Task<ServiceRequest> WaitingAsync(Guid id, CancellationToken token)
    {
        var row = await db.ServiceRequests.FirstOrDefaultAsync(r => r.Id == id, token) ?? throw new NotFoundException("The service request");
        return row.RequestState == ServiceRequestStatus.Open ? row : throw new RuleException("This request is not waiting any more. Reload the page.");
    }

    private void See(ServiceRequest row) { if (row.AcknowledgedAt is null) (row.AcknowledgedAt, row.AcknowledgedBy) = (Now, Me); }

    public async Task<ServiceRequestDto> AcknowledgeAsync(Guid id, CancellationToken token)
    {
        See(await WaitingAsync(id, token));
        await SaveAsync(token);
        return await GetAsync(id, token);
    }

    public async Task<ServiceRequestDto> AttachAsync(Guid id, AttachRequest r, CancellationToken token)
    {
        var row = await WaitingAsync(id, token);
        var job = await db.JobOrders.FirstOrDefaultAsync(j => j.Id == r.JobOrderId, token) ?? throw new NotFoundException("The job order");
        if (!JobTargets.IsOpen(job.JobState)) throw new RuleException($"{job.JobNumber} is already finished. Make a new job order.");
        JobOrderService.LinkTo(row, job, Me, Now);
        JobOrderService.Log(db, job, "Another report added", job.JobState, $"{row.RequestNumber}, {row.ReporterName}", Now, user.UserId, Me);
        await SaveAsync(token);
        return await GetAsync(id, token);
    }

    public async Task<ServiceRequestDto> DuplicateAsync(Guid id, DuplicateRequest r, CancellationToken token)
    {
        var row = await WaitingAsync(id, token);
        if (r.OfId == id) throw new RuleException("A request can't repeat itself.");
        var first = await db.ServiceRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == r.OfId, token) ?? throw new NotFoundException("The other request");
        if (first.RequestState == ServiceRequestStatus.Duplicate) throw new RuleException($"{first.RequestNumber} is itself a duplicate. Choose the first one.");
        See(row);
        (row.RequestState, row.DuplicateOfId, row.ResolvedAt, row.ResolvedBy, row.Resolution) = (ServiceRequestStatus.Duplicate, first.Id, Now, Me, $"Same as {first.RequestNumber}");
        await SaveAsync(token);
        return await GetAsync(id, token);
    }

    public async Task<ServiceRequestDto> NoActionAsync(Guid id, DecisionRequest r, CancellationToken token)
    {
        var row = await WaitingAsync(id, token);
        var reason = Text.Required(r.Reason, "The reason", 500);
        See(row);
        (row.RequestState, row.ResolvedAt, row.ResolvedBy, row.Resolution) = (ServiceRequestStatus.NoAction, Now, Me, reason);
        await SaveAsync(token);
        return await GetAsync(id, token);
    }

    private async Task SaveAsync(CancellationToken token)
    {
        try { await uow.CommitChangesAsync("", token); }
        catch (DbUpdateConcurrencyException) { throw new RuleException("Someone else just changed this. Refresh and try again."); }
    }

    // ── Reading back ───────────────────────────────────────────────────────────────────────────────

    private IQueryable<ServiceRequest> Query() => db.ServiceRequests.AsNoTracking().Include(r => r.ProblemType).Include(r => r.Consumer).Include(r => r.Asset).Include(r => r.Zone).Include(r => r.JobOrder);

    public async Task<PagedResult<ServiceRequestDto>> SearchAsync(ServiceRequestQuery query, CancellationToken token)
    {
        var (page, size) = (Math.Max(1, query.Page), Math.Clamp(query.PageSize, 1, 100));
        var q = Query();
        if (Text.Clean(query.Search) is { } s)
            q = q.Where(r => r.RequestNumber.Contains(s) || r.Description.Contains(s) || r.ReporterName.Contains(s) || (r.Address != null && r.Address.Contains(s)) || (r.Consumer != null && (r.Consumer.Name.Contains(s) || r.Consumer.AccountNo.Contains(s))));
        if (query.Status == "Waiting") q = q.Where(r => r.RequestState == ServiceRequestStatus.Open);
        else if (query.Status == "Open") q = q.Where(r => Unfinished.Contains(r.RequestState));
        else if (query.Status is { Length: > 0 } name)
        {
            if (!Enum.TryParse<ServiceRequestStatus>(name, out var state)) throw new RuleException("Unknown status.");
            q = q.Where(r => r.RequestState == state);
        }
        if (query.Priority is { } priority) q = q.Where(r => r.Priority == priority);
        if (query.ProblemTypeId is { } type) q = q.Where(r => r.ProblemTypeId == type);
        if (query.ZoneId is { } zone) q = q.Where(r => r.ZoneId == zone);
        if (query.ConsumerId is { } consumer) q = q.Where(r => r.ConsumerId == consumer);
        var total = await q.CountAsync(token);
        var rows = await q.OrderByDescending(r => r.ReportedAt).ThenByDescending(r => r.RequestNumber).Skip((page - 1) * size).Take(size).ToListAsync(token);
        return new PagedResult<ServiceRequestDto>(await ToDtosAsync(rows, token), total, page, size);
    }

    public async Task<ServiceRequestDto> GetAsync(Guid id, CancellationToken token) =>
        (await ToDtosAsync([await Query().FirstOrDefaultAsync(r => r.Id == id, token) ?? throw new NotFoundException("The service request")], token)).Single();

    private async Task<List<ServiceRequestDto>> ToDtosAsync(List<ServiceRequest> rows, CancellationToken token)
    {
        var firstIds = rows.Where(r => r.DuplicateOfId is not null).Select(r => r.DuplicateOfId!.Value).ToList();
        var firsts = firstIds.Count == 0 ? [] : await db.ServiceRequests.AsNoTracking().Where(r => firstIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.RequestNumber, token);
        return rows.Select(r => new ServiceRequestDto(r.Id, r.RequestNumber, r.RequestState, r.Source, r.ProblemTypeId, r.ProblemType.Name, r.Priority, r.Description, r.ConsumerId, r.Consumer?.AccountNo, r.Consumer?.Name,
            r.AssetId, r.Asset?.Name, r.ZoneId, r.Zone?.Name, r.Address, r.Latitude, r.Longitude, r.ReporterName, r.ReporterContact, Times.Utc(r.ReportedAt), r.TakenBy, Times.Utc(r.AcknowledgedAt), r.AcknowledgedBy,
            r.JobOrderId, r.JobOrder?.JobNumber, r.JobOrder?.JobState, r.DuplicateOfId, r.DuplicateOfId is { } f ? firsts.GetValueOrDefault(f) : null, Times.Utc(r.ResolvedAt), r.ResolvedBy, r.Resolution)).ToList();
    }
}
