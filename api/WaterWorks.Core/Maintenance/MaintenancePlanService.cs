using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Numbering;
using WaterWorks.Core.Readings;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Maintenance;

public sealed record MaintenancePlanRequest(string? Name, string? Description, Guid ProblemTypeId, Guid? AssetId, Guid? ZoneId, Guid? CrewId, int Every, IntervalUnit Unit, bool FromCompletion, DateOnly NextDueOn, int LeadDays,
    IReadOnlyList<string>? Checklist, decimal EstimatedCost = 0m, bool IsActive = true);

public sealed record MaintenancePlanDto(Guid Id, string Name, string? Description, Guid ProblemTypeId, string ProblemType, Guid? AssetId, string? AssetName, Guid? ZoneId, string? ZoneName, Guid? CrewId, string? CrewName,
    int Every, IntervalUnit Unit, bool FromCompletion, DateOnly NextDueOn, int LeadDays, IReadOnlyList<string> Checklist, decimal EstimatedCost, bool IsActive, Guid? OpenJobId, string? OpenJobNumber, DateOnly? OpenJobDueOn, DateTime? LastDoneAt);

public interface IMaintenancePlanService
{
    Task<IReadOnlyList<MaintenancePlanDto>> ListAsync(CancellationToken token);
    Task<MaintenancePlanDto> SaveAsync(Guid? id, MaintenancePlanRequest request, CancellationToken token);

    /// <summary>Makes the job orders that are due in this location. Returns how many.</summary>
    Task<int> RunDueAsync(CancellationToken token);
}

/// <summary>
/// Care that comes back. A job is made the lead days before it is due. While the last one is unfinished no other is made, so a
/// neglected schedule leaves one late job, not a pile; the dates passed over meanwhile are counted on the next job.
/// </summary>
public sealed class MaintenancePlanService(IUnitOfWorkService uow, INumberSeriesService numbers, ICurrentUser user, TimeProvider clock) : IMaintenancePlanService
{
    public const string MadeBy = "Maintenance schedule";
    private readonly WaterWorksContext db = uow.Context;

    public static DateOnly Next(DateOnly from, int every, IntervalUnit unit) => unit switch
    {
        IntervalUnit.Days => from.AddDays(every),
        IntervalUnit.Weeks => from.AddDays(7 * every),
        _ => from.AddMonths(every),
    };

    public async Task<IReadOnlyList<MaintenancePlanDto>> ListAsync(CancellationToken token)
    {
        var rows = await db.MaintenancePlans.AsNoTracking().Include(p => p.ProblemType).Include(p => p.Asset).Include(p => p.Zone).Include(p => p.Crew).OrderByDescending(p => p.IsActive).ThenBy(p => p.NextDueOn).ThenBy(p => p.Name).ToListAsync(token);
        var jobs = (await db.JobOrders.AsNoTracking().Where(j => j.PlanId != null).Select(j => new { Plan = j.PlanId!.Value, j.Id, j.JobNumber, j.JobState, j.PlanDueOn, j.DoneAt }).ToListAsync(token)).ToLookup(j => j.Plan);
        return rows.Select(p =>
        {
            var open = jobs[p.Id].FirstOrDefault(j => JobTargets.IsOpen(j.JobState));
            return new MaintenancePlanDto(p.Id, p.Name, p.Description, p.ProblemTypeId, p.ProblemType.Name, p.AssetId, p.Asset?.Name, p.ZoneId, p.Zone?.Name, p.CrewId, p.Crew?.Name, p.Every, p.Unit, p.FromCompletion, p.NextDueOn, p.LeadDays,
                MaintenanceRules.Lines(p.Checklist), p.EstimatedCost, p.IsActive, open?.Id, open?.JobNumber, open?.PlanDueOn, Times.Utc(jobs[p.Id].Max(j => j.DoneAt)));
        }).ToList();
    }

    public async Task<MaintenancePlanDto> SaveAsync(Guid? id, MaintenancePlanRequest r, CancellationToken token)
    {
        var (name, description, checklist) = (Text.Required(r.Name, "Name", 100), Text.Optional(r.Description, "The description", 1000), MaintenanceRules.Checklist(r.Checklist));
        if (!Enum.IsDefined(r.Unit) || r.Every is < 1 or > 365) throw new RuleException("It can come back every 1 to 365 days, weeks or months.");
        if (r.AssetId is null && r.ZoneId is null) throw new RuleException("Choose the asset or the zone it is for.");
        if (r.LeadDays is < 0 or > 90) throw new RuleException("The job can be made 0 to 90 days ahead.");
        // Otherwise the next job would be due before the last one is.
        if (Next(r.NextDueOn, r.Every, r.Unit).DayNumber - r.NextDueOn.DayNumber <= r.LeadDays) throw new RuleException("The days ahead must be fewer than the days between two jobs.");
        if (r.EstimatedCost < 0 || decimal.Round(r.EstimatedCost, 2) != r.EstimatedCost) throw new RuleException("The estimated cost must be 0 or more, with at most two decimals.");
        if (!await db.ProblemTypes.AnyAsync(t => t.Id == r.ProblemTypeId, token)) throw new RuleException("Choose the type of work.");
        if (r.AssetId is { } asset && !await db.Assets.AnyAsync(a => a.Id == asset && (a.IsActive || !r.IsActive), token)) throw new RuleException("Choose an active asset.");
        if (r.ZoneId is { } zone && !await db.Zones.AnyAsync(z => z.Id == zone, token)) throw new RuleException("Choose a zone of this location.");
        if (r.CrewId is { } crew && !await db.Crews.AnyAsync(c => c.Id == crew && c.IsActive, token)) throw new RuleException("Choose an active crew.");

        var row = id is null ? new MaintenancePlan { Id = Guid.CreateVersion7() } : await db.MaintenancePlans.FirstOrDefaultAsync(p => p.Id == id, token) ?? throw new NotFoundException("The schedule");
        if (await db.MaintenancePlans.AnyAsync(p => p.Name == name && p.Id != row.Id, token)) throw new RuleException($"There is already a schedule called {name}.");
        if ((id is null || row.NextDueOn != r.NextDueOn) && await db.JobOrders.AnyAsync(j => j.PlanId == row.Id && j.PlanDueOn == r.NextDueOn, token))
            throw new RuleException($"This schedule already has a job for {r.NextDueOn.ToString("MMMM d, yyyy", System.Globalization.CultureInfo.InvariantCulture)}. Choose another date.");
        (row.Name, row.Description, row.ProblemTypeId, row.AssetId, row.ZoneId, row.CrewId, row.Every, row.Unit, row.FromCompletion) = (name, description, r.ProblemTypeId, r.AssetId, r.ZoneId, r.CrewId, r.Every, r.Unit, r.FromCompletion);
        (row.NextDueOn, row.LeadDays, row.Checklist, row.EstimatedCost, row.IsActive) = (r.NextDueOn, r.LeadDays, checklist, r.EstimatedCost, r.IsActive);
        if (id is null) db.MaintenancePlans.Add(row);
        await uow.CommitChangesAsync("", token);
        return (await ListAsync(token)).Single(p => p.Id == row.Id);
    }

    public async Task<int> RunDueAsync(CancellationToken token)
    {
        var today = LocalClock.Today(clock);
        var due = (await db.MaintenancePlans.AsNoTracking().Where(p => p.IsActive).Select(p => new { p.Id, p.NextDueOn, p.LeadDays }).ToListAsync(token)).Where(p => p.NextDueOn.AddDays(-p.LeadDays) <= today).OrderBy(p => p.NextDueOn).Select(p => p.Id).ToList();
        var made = 0;
        foreach (var id in due)
        {
            try { if (await MakeAsync(id, today, token)) made++; }
            // Another server made this one a moment ago, or took the number. What is left is made on the next round.
            catch (DbUpdateException) { db.ChangeTracker.Clear(); }
        }
        return made;
    }

    private async Task<bool> MakeAsync(Guid id, DateOnly today, CancellationToken token)
    {
        var p = await db.MaintenancePlans.Include(x => x.ProblemType).Include(x => x.Asset).FirstAsync(x => x.Id == id, token);
        if (await db.JobOrders.AnyAsync(j => j.PlanId == id && JobTargets.Open.Contains(j.JobState), token)) return false;

        // The last date that has come, or the coming one: dates in between were passed over.
        var (on, skipped) = (p.NextDueOn, 0);
        while (Next(on, p.Every, p.Unit) is var later && later <= today) { on = later; skipped++; }
        var now = clock.GetUtcNow().UtcDateTime;
        var place = await Place.ResolveAsync(db, null, p.AssetId, p.ZoneId, p.Asset is null ? "Whole zone" : p.Asset.Address ?? p.Asset.Name, null, null, token);
        var job = new JobOrder
        {
            Id = Guid.CreateVersion7(), JobNumber = await numbers.NextAsync(NumberSeriesCodes.JobOrder, token), Kind = JobOrderKind.Preventive, Priority = MaintenancePriority.Normal, ProblemTypeId = p.ProblemTypeId,
            Description = p.Description ?? p.Name, AssetId = place.AssetId, ZoneId = place.ZoneId, Address = place.Address, Latitude = place.Latitude, Longitude = place.Longitude, ReportedAt = now, RequestedAt = now,
            RequestedByUserId = user.UserId ?? Guid.Empty, RequestedBy = MadeBy, PlanId = p.Id, PlanDueOn = on, PlanSkipped = skipped, EstimatedCost = p.EstimatedCost, CrewId = p.CrewId, AssignedAt = p.CrewId is null ? null : now, ScheduledOn = on,
            // Any time on the day is in time.
            RepairDueAt = LocalClock.ToUtc(on.AddDays(1).ToDateTime(TimeOnly.MinValue)),
            JobState = p.CrewId is null ? JobOrderStatus.Ready : JobOrderStatus.Assigned,
        };
        db.JobOrders.Add(job);
        if (p.EstimatedCost > 0) db.JobOrderLines.Add(new JobOrderLine { Id = Guid.CreateVersion7(), JobOrderId = job.Id, Kind = JobLineKind.Other, Description = "Estimated cost", UnitCost = p.EstimatedCost, Planned = 1m, SortOrder = 1 });
        var order = 0;
        foreach (var line in MaintenanceRules.Lines(p.Checklist ?? p.ProblemType.Checklist))
            db.JobOrderTasks.Add(new JobOrderTask { Id = Guid.CreateVersion7(), JobOrderId = job.Id, Description = line, SortOrder = ++order });
        JobOrderService.Log(db, job, "Made by the schedule", null, skipped > 0 ? $"{p.Name}. {skipped} earlier date{(skipped == 1 ? "" : "s")} passed over." : p.Name, now, null, MadeBy);
        // Counted again from the day the job is done, when the schedule works that way.
        p.NextDueOn = Next(on, p.Every, p.Unit);
        await uow.CommitChangesAsync("", token);
        return true;
    }
}
