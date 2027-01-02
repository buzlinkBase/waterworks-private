using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Approvals;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Maintenance;

public sealed record TargetDto(MaintenancePriority Priority, int ResponseHours, int RepairHours);
public sealed record ProblemTypeDto(Guid Id, string Code, string Name, MaintenancePriority DefaultPriority, bool IsLeak, IReadOnlyList<string> Checklist, int SortOrder, bool IsActive, IReadOnlyList<TargetDto> Targets);
public sealed record ProblemTypeRequest(string? Code, string? Name, MaintenancePriority DefaultPriority, bool IsLeak, IReadOnlyList<string>? Checklist, int SortOrder, bool IsActive, IReadOnlyList<TargetDto>? Targets);

public sealed record MaterialDto(Guid Id, string Code, string Name, Guid? CategoryId, string? Category, Guid UnitId, string Unit, decimal UnitCost, bool IsActive);
public sealed record MaterialRequest(string? Code, string? Name, Guid? CategoryId, Guid UnitId, decimal UnitCost, bool IsActive = true);

/// <summary>A unit or a category of materials, to choose from.</summary>
public sealed record MaterialGroupDto(Guid Id, string Code, string Name, bool IsActive);
public sealed record MaterialGroupRequest(string? Code, string? Name);

public sealed record CrewMemberDto(Guid? EmployeeId, Guid? UserId, string? Name, bool IsLeader, decimal HourlyRate, bool HasLeft = false);
public sealed record CrewDto(Guid Id, string Name, string? Notes, bool IsActive, IReadOnlyList<CrewMemberDto> Members, int OpenJobs);
public sealed record CrewRequest(string? Name, string? Notes, bool IsActive, IReadOnlyList<CrewMemberDto>? Members);

/// <summary>Someone who can be put in a crew: an employee in Admin, or a member who does field work without being one.</summary>
public sealed record CrewCandidate(Guid? EmployeeId, Guid? UserId, string Name, string? EmployeeNo);

/// <param name="Note">Why the employees are missing, when they couldn't be read.</param>
public sealed record CrewCandidates(IReadOnlyList<CrewCandidate> People, string? Note);

/// <summary>An employee of the company as Admin lists them, with who they sign in as.</summary>
public sealed record Employee(Guid Id, string? EmployeeNo, string Name, bool IsSeparated, Guid? UserId);

/// <summary>The company's employees, kept in the Admin app, read with the caller's own rights.</summary>
public interface IEmployeeDirectory
{
    /// <summary>The first employees whose name or number matches.</summary>
    /// <exception cref="RuleException">They can't be read, with the reason.</exception>
    Task<IReadOnlyList<Employee>> SearchAsync(string? search, CancellationToken token);

    /// <inheritdoc cref="SearchAsync"/>
    Task<Employee?> FindAsync(Guid id, CancellationToken token);
}

public interface IMaintenanceListService
{
    Task<MaintenanceRulesDto> GetRulesAsync(CancellationToken token);
    Task<MaintenanceRulesDto> SaveRulesAsync(MaintenanceRulesDto request, CancellationToken token);
    Task<IReadOnlyList<ProblemTypeDto>> GetProblemTypesAsync(CancellationToken token);
    Task<ProblemTypeDto> SaveProblemTypeAsync(Guid? id, ProblemTypeRequest request, CancellationToken token);
    Task<IReadOnlyList<MaterialDto>> GetMaterialsAsync(CancellationToken token);
    Task<MaterialDto> SaveMaterialAsync(Guid? id, MaterialRequest request, CancellationToken token);
    Task<IReadOnlyList<MaterialGroupDto>> GetUnitsAsync(CancellationToken token);
    Task<MaterialGroupDto> AddUnitAsync(MaterialGroupRequest request, CancellationToken token);
    Task<IReadOnlyList<MaterialGroupDto>> GetCategoriesAsync(CancellationToken token);
    Task<MaterialGroupDto> AddCategoryAsync(MaterialGroupRequest request, CancellationToken token);
    Task<IReadOnlyList<CrewDto>> GetCrewsAsync(CancellationToken token);
    Task<CrewDto> SaveCrewAsync(Guid? id, CrewRequest request, CancellationToken token);


    /// <summary>Who can be put in a crew.</summary>
    Task<CrewCandidates> SearchCandidatesAsync(string? search, CancellationToken token);
}

/// <summary>The rules and lists repairs work with. A row no longer used is made inactive, never deleted.</summary>
public sealed class MaintenanceListService(IUnitOfWorkService uow, IMemberDirectory directory, IEmployeeDirectory employees) : IMaintenanceListService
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
        await db.Materials.AsNoTracking().OrderBy(m => m.Category!.Name).ThenBy(m => m.Name)
            .Select(m => new MaterialDto(m.Id, m.Code, m.Name, m.CategoryId, m.Category != null ? m.Category.Name : null, m.UnitId, m.Unit.Code, m.UnitCost, m.IsActive)).ToListAsync(token);

    public async Task<MaterialDto> SaveMaterialAsync(Guid? id, MaterialRequest r, CancellationToken token)
    {
        var (code, name) = (Text.Code(r.Code, "Code", 32), Text.Required(r.Name, "Name", 200));
        if (r.UnitCost < 0 || decimal.Round(r.UnitCost, 2) != r.UnitCost) throw new RuleException("The cost must be 0 or more, with at most two decimals.");
        var row = id is null ? new Material { Id = Guid.CreateVersion7() } : await db.Materials.FirstOrDefaultAsync(m => m.Id == id, token) ?? throw new NotFoundException("The material");
        if (await db.Materials.AnyAsync(m => m.Code == code && m.Id != row.Id, token)) throw new RuleException($"A material with code {code} already exists.");
        if (id is not null && row.UnitId != r.UnitId) throw new RuleException("The unit of a material can't be changed. Add another material instead.");
        if (id is null && !await db.MaterialUnits.AnyAsync(u => u.Id == r.UnitId && u.IsActive, token)) throw new RuleException("Choose the unit the material is counted in.");
        if (r.CategoryId is { } category && category != row.CategoryId && !await db.MaterialCategories.AnyAsync(c => c.Id == category && c.IsActive, token)) throw new RuleException("Choose the category from the list.");
        (row.Code, row.Name, row.CategoryId, row.UnitId, row.UnitCost, row.IsActive) = (code, name, r.CategoryId, r.UnitId, r.UnitCost, r.IsActive);
        if (id is null) db.Materials.Add(row);
        await uow.CommitChangesAsync("", token);
        return (await GetMaterialsAsync(token)).Single(m => m.Id == row.Id);
    }

    // Shared with the company's other apps, where they are changed (Admin, Shared records). Here they are chosen and added.
    public async Task<IReadOnlyList<MaterialGroupDto>> GetUnitsAsync(CancellationToken token) =>
        await db.MaterialUnits.AsNoTracking().OrderBy(u => u.Name).Select(u => new MaterialGroupDto(u.Id, u.Code, u.Name, u.IsActive)).ToListAsync(token);

    public async Task<MaterialGroupDto> AddUnitAsync(MaterialGroupRequest r, CancellationToken token)
    {
        var (code, name) = (Text.Code(r.Code, "Code", 16), Text.Required(r.Name, "Name", 100));
        if (await db.MaterialUnits.AnyAsync(u => u.Code == code, token)) throw new RuleException($"A unit with code {code} already exists.");
        var row = new MaterialUnit { Id = Guid.CreateVersion7(), Code = code, Name = name };
        db.MaterialUnits.Add(row);
        await uow.CommitChangesAsync("", token);
        return new MaterialGroupDto(row.Id, row.Code, row.Name, row.IsActive);
    }

    public async Task<IReadOnlyList<MaterialGroupDto>> GetCategoriesAsync(CancellationToken token) =>
        await db.MaterialCategories.AsNoTracking().OrderBy(c => c.Name).Select(c => new MaterialGroupDto(c.Id, c.Code, c.Name, c.IsActive)).ToListAsync(token);

    public async Task<MaterialGroupDto> AddCategoryAsync(MaterialGroupRequest r, CancellationToken token)
    {
        var (code, name) = (Text.Code(r.Code, "Code", 16), Text.Required(r.Name, "Name", 100));
        if (await db.MaterialCategories.AnyAsync(c => c.Code == code, token)) throw new RuleException($"A category with code {code} already exists.");
        var row = new MaterialCategory { Id = Guid.CreateVersion7(), Code = code, Name = name };
        db.MaterialCategories.Add(row);
        await uow.CommitChangesAsync("", token);
        return new MaterialGroupDto(row.Id, row.Code, row.Name, row.IsActive);
    }

    // ── Crews ──────────────────────────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<CrewDto>> GetCrewsAsync(CancellationToken token)
    {
        var open = await db.JobOrders.AsNoTracking().Where(j => j.CrewId != null && JobTargets.Open.Contains(j.JobState)).GroupBy(j => j.CrewId!.Value).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.N, token);
        return (await db.Crews.AsNoTracking().Include(c => c.Members).OrderBy(c => c.Name).ToListAsync(token)).Select(c => new CrewDto(c.Id, c.Name, c.Notes, c.IsActive,
            c.Members.OrderByDescending(m => m.IsLeader).ThenBy(m => m.Name).Select(m => new CrewMemberDto(m.EmployeeId, m.UserId, m.Name, m.IsLeader, m.HourlyRate, m.HasLeft)).ToList(), open.GetValueOrDefault(c.Id))).ToList();
    }

    public async Task<CrewDto> SaveCrewAsync(Guid? id, CrewRequest r, CancellationToken token)
    {
        var (name, notes, members) = (Text.Required(r.Name, "Name", 100), Text.Optional(r.Notes, "The note", 500), r.Members ?? []);
        if (members.Count > 50) throw new RuleException("A crew can have at most 50 people.");
        if (members.Count(m => m.IsLeader) > 1) throw new RuleException("Choose one leader.");
        if (members.Any(m => m.HourlyRate < 0 || decimal.Round(m.HourlyRate, 2) != m.HourlyRate)) throw new RuleException("An hourly rate must be 0 or more, with at most two decimals.");

        var row = id is null ? new Crew { Id = Guid.CreateVersion7() } : await db.Crews.Include(c => c.Members).FirstOrDefaultAsync(c => c.Id == id, token) ?? throw new NotFoundException("The crew");
        if (await db.Crews.AnyAsync(c => c.Name == name && c.Id != row.Id, token)) throw new RuleException($"There is already a crew called {name}.");
        if (id is not null && row.IsActive && !r.IsActive && await db.JobOrders.AnyAsync(j => j.CrewId == row.Id && JobTargets.Open.Contains(j.JobState), token))
            throw new RuleException("This crew still has open jobs. Give them to another crew first.");
        var people = new List<CrewMember>();
        foreach (var m in members) people.Add(await PersonAsync(m, row.Members, token));
        if (people.Where(p => p.EmployeeId is not null).GroupBy(p => p.EmployeeId).Any(g => g.Count() > 1) || people.Where(p => p.UserId is not null).GroupBy(p => p.UserId).Any(g => g.Count() > 1))
            throw new RuleException("The same person is in the crew twice.");

        (row.Name, row.Notes, row.IsActive) = (name, notes, r.IsActive);
        if (id is null) db.Crews.Add(row);
        db.CrewMembers.RemoveRange(row.Members.ToList());
        foreach (var p in people) { p.CrewId = row.Id; db.CrewMembers.Add(p); }
        await uow.CommitChangesAsync("", token);
        return (await GetCrewsAsync(token)).Single(c => c.Id == row.Id);
    }

    /// <summary>Who a line of the crew is. Names come from Admin, never from the request; someone already in the crew stays as they are.</summary>
    private async Task<CrewMember> PersonAsync(CrewMemberDto m, ICollection<CrewMember> before, CancellationToken token)
    {
        var made = new CrewMember { Id = Guid.CreateVersion7(), IsLeader = m.IsLeader, HourlyRate = m.HourlyRate };
        var had = m.EmployeeId is { } e ? before.FirstOrDefault(b => b.EmployeeId == e)
            : m.UserId is { } u ? before.FirstOrDefault(b => b.UserId == u && b.EmployeeId == null)
            // Typed in before people were chosen from Admin.
            : before.FirstOrDefault(b => b.EmployeeId == null && b.UserId == null && b.Name == m.Name?.Trim());
        if (had is not null)
        {
            (made.EmployeeId, made.UserId, made.Name, made.HasLeft, made.EmployeeChangedAt) = (had.EmployeeId, had.UserId, had.Name, had.HasLeft, had.EmployeeChangedAt);
            return made;
        }
        if (m.EmployeeId is { } employeeId)
        {
            var who = await employees.FindAsync(employeeId, token) ?? throw new RuleException("This employee is no longer in Admin. Choose someone else.");
            if (who.IsSeparated) throw new RuleException($"{who.Name} has left the company. Choose someone else.");
            (made.EmployeeId, made.UserId, made.Name) = (who.Id, who.UserId, who.Name);
            return made;
        }
        if (m.UserId is not { } userId) throw new RuleException("Choose each person from the list. Someone new is added in Admin, under Employees.");
        made.UserId = userId;
        made.Name = (await directory.GetAsync(token)).FirstOrDefault(x => x.UserId == userId)?.Name ?? throw new RuleException("One of the people could not be found in Admin. Choose them again.");
        return made;
    }

    public async Task<CrewCandidates> SearchCandidatesAsync(string? search, CancellationToken token)
    {
        var people = new List<CrewCandidate>();
        string? note = null;
        try { people.AddRange((await employees.SearchAsync(Text.Clean(search), token)).Where(e => !e.IsSeparated).Select(e => new CrewCandidate(e.Id, e.UserId, e.Name, e.EmployeeNo))); }
        catch (RuleException ex) { note = ex.Message; }
        var members = (await directory.GetAsync(token)).Where(m => m.Can(Execute));
        var wanted = Text.Clean(search);
        people.AddRange(members.Where(m => (wanted is null || m.Name.Contains(wanted, StringComparison.OrdinalIgnoreCase)) && people.All(p => p.UserId != m.UserId)).Select(m => new CrewCandidate(null, m.UserId, m.Name, null)).ToList());
        return new CrewCandidates(people.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList(), note);
    }
}
