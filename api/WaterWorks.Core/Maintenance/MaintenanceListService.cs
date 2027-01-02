using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Approvals;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Maintenance;

public sealed record TargetDto(MaintenancePriority Priority, int ResponseHours, int RepairHours);
public sealed record ProblemTypeDto(Guid Id, string Code, string Name, MaintenancePriority DefaultPriority, bool IsLeak, IReadOnlyList<string> Checklist, int SortOrder, bool IsActive, IReadOnlyList<TargetDto> Targets);
public sealed record ProblemTypeRequest(string? Code, string? Name, MaintenancePriority DefaultPriority, bool IsLeak, IReadOnlyList<string>? Checklist, int SortOrder, bool IsActive, IReadOnlyList<TargetDto>? Targets);

public sealed record MaterialDto(Guid Id, string Code, string Name, string? Category, string Unit, decimal UnitCost, bool IsActive);
public sealed record MaterialRequest(string? Code, string? Name, string? Category, string? Unit, decimal UnitCost, bool IsActive = true);

public sealed record CrewMemberDto(Guid? UserId, string? Name, bool IsLeader, decimal HourlyRate);
public sealed record CrewDto(Guid Id, string Name, string? Notes, bool IsActive, IReadOnlyList<CrewMemberDto> Members, int OpenJobs);
public sealed record CrewRequest(string? Name, string? Notes, bool IsActive, IReadOnlyList<CrewMemberDto>? Members);

/// <summary>Someone a job can be given to.</summary>
public sealed record FieldPerson(Guid UserId, string Name);

public interface IMaintenanceListService
{
    Task<MaintenanceRulesDto> GetRulesAsync(CancellationToken token);
    Task<MaintenanceRulesDto> SaveRulesAsync(MaintenanceRulesDto request, CancellationToken token);
    Task<IReadOnlyList<ProblemTypeDto>> GetProblemTypesAsync(CancellationToken token);
    Task<ProblemTypeDto> SaveProblemTypeAsync(Guid? id, ProblemTypeRequest request, CancellationToken token);
    Task<IReadOnlyList<MaterialDto>> GetMaterialsAsync(CancellationToken token);
    Task<MaterialDto> SaveMaterialAsync(Guid? id, MaterialRequest request, CancellationToken token);
    Task<IReadOnlyList<CrewDto>> GetCrewsAsync(CancellationToken token);
    Task<CrewDto> SaveCrewAsync(Guid? id, CrewRequest request, CancellationToken token);

    /// <summary>Members who may do field work. Empty when the member list can't be read: a crew can still be chosen.</summary>
    Task<IReadOnlyList<FieldPerson>> GetPeopleAsync(CancellationToken token);
}

/// <summary>The rules and lists repairs work with. A row no longer used is made inactive, never deleted.</summary>
public sealed class MaintenanceListService(IUnitOfWorkService uow, IMemberDirectory directory) : IMaintenanceListService
{
    public const string Execute = "waterworks:Job Order:Execute";
    private readonly WaterWorksContext db = uow.Context;

    public Task<MaintenanceRulesDto> GetRulesAsync(CancellationToken token) => MaintenanceRules.ReadAsync(db, token);

    public async Task<MaintenanceRulesDto> SaveRulesAsync(MaintenanceRulesDto request, CancellationToken token)
    {
        await MaintenanceRules.WriteAsync(db, request, token);
        await uow.CommitChangesAsync("", token);
        return await GetRulesAsync(token);
    }

    // ── Problem types ──────────────────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<ProblemTypeDto>> GetProblemTypesAsync(CancellationToken token) =>
        (await db.ProblemTypes.AsNoTracking().Include(t => t.Targets).OrderBy(t => t.SortOrder).ThenBy(t => t.Name).ToListAsync(token))
        .Select(t => new ProblemTypeDto(t.Id, t.Code, t.Name, t.DefaultPriority, t.IsLeak, MaintenanceRules.Lines(t.Checklist), t.SortOrder, t.IsActive,
            t.Targets.OrderByDescending(x => x.Priority).Select(x => new TargetDto(x.Priority, x.ResponseHours, x.RepairHours)).ToList())).ToList();

    public async Task<ProblemTypeDto> SaveProblemTypeAsync(Guid? id, ProblemTypeRequest r, CancellationToken token)
    {
        var (code, name, checklist) = (Text.Code(r.Code, "Code"), Text.Required(r.Name, "Name", 100), MaintenanceRules.Checklist(r.Checklist));
        if (!Enum.IsDefined(r.DefaultPriority)) throw new RuleException("Choose the usual priority.");
        var targets = r.Targets ?? [];
        if (targets.Select(t => t.Priority).Distinct().Count() != targets.Count || targets.Any(t => !Enum.IsDefined(t.Priority))) throw new RuleException("Give each priority one target.");
        foreach (var t in targets)
        {
            if (t.ResponseHours is < 1 or > 8760 || t.RepairHours is < 1 or > 8760) throw new RuleException("Target hours must be from 1 to 8,760.");
            if (t.RepairHours < t.ResponseHours) throw new RuleException($"{t.Priority}: the hours to finish can't be fewer than the hours to start.");
        }
        var row = id is null ? new ProblemType { Id = Guid.CreateVersion7() } : await db.ProblemTypes.Include(t => t.Targets).FirstOrDefaultAsync(t => t.Id == id, token) ?? throw new NotFoundException("The problem type");
        if (await db.ProblemTypes.AnyAsync(t => t.Code == code && t.Id != row.Id, token)) throw new RuleException($"A problem type with code {code} already exists.");

        (row.Code, row.Name, row.DefaultPriority, row.IsLeak, row.Checklist, row.SortOrder, row.IsActive) = (code, name, r.DefaultPriority, r.IsLeak, checklist, r.SortOrder, r.IsActive);
        if (id is null) db.ProblemTypes.Add(row);
        foreach (var t in targets)
        {
            if (row.Targets.FirstOrDefault(x => x.Priority == t.Priority) is { } have) (have.ResponseHours, have.RepairHours) = (t.ResponseHours, t.RepairHours);
            else db.ProblemTypeTargets.Add(new ProblemTypeTarget { Id = Guid.CreateVersion7(), ProblemTypeId = row.Id, Priority = t.Priority, ResponseHours = t.ResponseHours, RepairHours = t.RepairHours });
        }
        db.ProblemTypeTargets.RemoveRange(row.Targets.Where(x => targets.All(t => t.Priority != x.Priority)).ToList());
        await uow.CommitChangesAsync("", token);
        return (await GetProblemTypesAsync(token)).Single(t => t.Id == row.Id);
    }

    // ── Materials ──────────────────────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<MaterialDto>> GetMaterialsAsync(CancellationToken token) =>
        await db.Materials.AsNoTracking().OrderBy(m => m.Category).ThenBy(m => m.Name).Select(m => new MaterialDto(m.Id, m.Code, m.Name, m.Category, m.Unit, m.UnitCost, m.IsActive)).ToListAsync(token);

    public async Task<MaterialDto> SaveMaterialAsync(Guid? id, MaterialRequest r, CancellationToken token)
    {
        var (code, name, category, unit) = (Text.Code(r.Code, "Code", 30), Text.Required(r.Name, "Name", 200), Text.Optional(r.Category, "The category", 100), Text.Required(r.Unit, "The unit", 20));
        if (r.UnitCost < 0 || decimal.Round(r.UnitCost, 2) != r.UnitCost) throw new RuleException("The cost must be 0 or more, with at most two decimals.");
        var row = id is null ? new Material { Id = Guid.CreateVersion7() } : await db.Materials.FirstOrDefaultAsync(m => m.Id == id, token) ?? throw new NotFoundException("The material");
        if (await db.Materials.AnyAsync(m => m.Code == code && m.Id != row.Id, token)) throw new RuleException($"A material with code {code} already exists.");
        (row.Code, row.Name, row.Category, row.Unit, row.UnitCost, row.IsActive) = (code, name, category, unit, r.UnitCost, r.IsActive);
        if (id is null) db.Materials.Add(row);
        await uow.CommitChangesAsync("", token);
        return new MaterialDto(row.Id, row.Code, row.Name, row.Category, row.Unit, row.UnitCost, row.IsActive);
    }

    // ── Crews ──────────────────────────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<CrewDto>> GetCrewsAsync(CancellationToken token)
    {
        var open = await db.JobOrders.AsNoTracking().Where(j => j.CrewId != null && JobTargets.Open.Contains(j.JobState)).GroupBy(j => j.CrewId!.Value).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.N, token);
        return (await db.Crews.AsNoTracking().Include(c => c.Members).OrderBy(c => c.Name).ToListAsync(token)).Select(c => new CrewDto(c.Id, c.Name, c.Notes, c.IsActive,
            c.Members.OrderByDescending(m => m.IsLeader).ThenBy(m => m.Name).Select(m => new CrewMemberDto(m.UserId, m.Name, m.IsLeader, m.HourlyRate)).ToList(), open.GetValueOrDefault(c.Id))).ToList();
    }

    public async Task<CrewDto> SaveCrewAsync(Guid? id, CrewRequest r, CancellationToken token)
    {
        var (name, notes, members) = (Text.Required(r.Name, "Name", 100), Text.Optional(r.Notes, "The note", 500), r.Members ?? []);
        if (members.Count > 50) throw new RuleException("A crew can have at most 50 people.");
        if (members.Count(m => m.IsLeader) > 1) throw new RuleException("Choose one leader.");
        if (members.Where(m => m.UserId is not null).GroupBy(m => m.UserId).Any(g => g.Count() > 1)) throw new RuleException("The same person is in the crew twice.");
        if (members.Any(m => m.HourlyRate < 0 || decimal.Round(m.HourlyRate, 2) != m.HourlyRate)) throw new RuleException("An hourly rate must be 0 or more, with at most two decimals.");
        var people = members.Select(m => new CrewMember { Id = Guid.CreateVersion7(), UserId = m.UserId, Name = Text.Required(m.Name, "Each person's name", 200), IsLeader = m.IsLeader, HourlyRate = m.HourlyRate }).ToList();

        var row = id is null ? new Crew { Id = Guid.CreateVersion7() } : await db.Crews.Include(c => c.Members).FirstOrDefaultAsync(c => c.Id == id, token) ?? throw new NotFoundException("The crew");
        if (await db.Crews.AnyAsync(c => c.Name == name && c.Id != row.Id, token)) throw new RuleException($"There is already a crew called {name}.");
        if (id is not null && row.IsActive && !r.IsActive && await db.JobOrders.AnyAsync(j => j.CrewId == row.Id && JobTargets.Open.Contains(j.JobState), token))
            throw new RuleException("This crew still has open jobs. Give them to another crew first.");
        (row.Name, row.Notes, row.IsActive) = (name, notes, r.IsActive);
        if (id is null) db.Crews.Add(row);
        db.CrewMembers.RemoveRange(row.Members.ToList());
        foreach (var p in people) { p.CrewId = row.Id; db.CrewMembers.Add(p); }
        await uow.CommitChangesAsync("", token);
        return (await GetCrewsAsync(token)).Single(c => c.Id == row.Id);
    }

    public async Task<IReadOnlyList<FieldPerson>> GetPeopleAsync(CancellationToken token) =>
        (await directory.GetAsync(token)).Where(m => m.Can(Execute)).OrderBy(m => m.Name).Select(m => new FieldPerson(m.UserId, m.Name)).ToList();
}
