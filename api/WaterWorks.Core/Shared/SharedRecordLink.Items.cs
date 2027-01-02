using Microsoft.EntityFrameworkCore;
using Onepunch.MasterData.Contracts;
using WaterWorks.Domain.Entities;
using WaterWorks.Domain.Setup;

namespace WaterWorks.Core.Shared;

/// <summary>The units, categories and items the company shares, written to the materials; and the employees in the crews.</summary>
public sealed partial class SharedRecordLink
{
    public async Task ApplyAsync(EmployeeUpdate e, CancellationToken token)
    {
        var rows = await db.CrewMembers.Where(m => m.EmployeeId == e.Id && (m.EmployeeChangedAt == null || m.EmployeeChangedAt <= e.OccurredAtUtc)).ToListAsync(token);
        foreach (var row in rows) (row.Name, row.HasLeft, row.EmployeeChangedAt) = (Cut(e.Name, 200) ?? row.Name, e.Left, e.OccurredAtUtc);
        if (rows.Count > 0) await uow.CommitChangesAsync("", token);
    }

    private async Task ItemsAsync(MasterRecordChanged m, CancellationToken token)
    {
        // A location that isn't set up yet asks for all of them when it is.
        if (!await db.LocationProfiles.AnyAsync(p => p.SetupState == LocationSetupState.Completed, token)) return;
        var saved = m.Record.Kind switch
        {
            MasterRecordKind.Unit => await UnitAsync(m, token),
            MasterRecordKind.ItemCategory => await CategoryAsync(m, token),
            _ => await MaterialAsync(m, token),
        };
        if (saved) await SaveReceivedAsync(token);
    }

    private async Task<bool> UnitAsync(MasterRecordChanged m, CancellationToken token)
    {
        var (row, isNew) = await FindAsync(db.MaterialUnits, m, token);
        if (row is null) return false;
        if (m.Deleted) { row.IsActive = false; return true; }
        var d = m.Record;
        if (isNew || m.Touches(nameof(d.Code))) row.Code = await CodeAsync(db.MaterialUnits.Where(x => x.Id != row.Id).Select(x => x.Code), d, 16, token);
        if (isNew || m.Touches(nameof(d.Name))) row.Name = Cut(d.Name, 100) ?? row.Code;
        if (isNew || m.Touches(nameof(d.IsActive))) row.IsActive = d.IsActive;
        return true;
    }

    private async Task<bool> CategoryAsync(MasterRecordChanged m, CancellationToken token)
    {
        var (row, isNew) = await FindAsync(db.MaterialCategories, m, token);
        if (row is null) return false;
        if (m.Deleted) { row.IsActive = false; return true; }
        var d = m.Record;
        if (isNew || m.Touches(nameof(d.Code))) row.Code = await CodeAsync(db.MaterialCategories.Where(x => x.Id != row.Id).Select(x => x.Code), d, 16, token);
        if (isNew || m.Touches(nameof(d.Name))) row.Name = Cut(d.Name, 100) ?? row.Code;
        if (isNew || m.Touches(nameof(d.IsActive))) row.IsActive = d.IsActive;
        return true;
    }

    private async Task<bool> MaterialAsync(MasterRecordChanged m, CancellationToken token)
    {
        var (row, isNew) = await FindAsync(db.Materials, m, token);
        if (row is null) return false;
        if (m.Deleted) { row.IsActive = false; return true; }
        var d = m.Record;
        if (isNew || m.Touches(nameof(d.Code))) row.Code = await CodeAsync(db.Materials.Where(x => x.Id != row.Id).Select(x => x.Code), d, 32, token);
        if (isNew || m.Touches(nameof(d.Name))) row.Name = Cut(d.Name, 200) ?? row.Code;
        if (isNew || m.Touches(nameof(d.ParentId))) row.CategoryId = await ExistingAsync(db.MaterialCategories, d.ParentId, token);
        // As in Procurement: stock is held in the counting unit, so it is only taken when the item is new.
        if (isNew) row.UnitId = await ExistingAsync(db.MaterialUnits, d.UnitId, token) ?? throw new InvalidOperationException($"Item {d.Id} has no unit.");
        if (isNew || m.Touches(nameof(d.IsActive))) row.IsActive = d.IsActive;
        return true;
    }

    /// <summary>The record the message is about, or a new one. Null when there is nothing to write.</summary>
    private static async Task<(T? Row, bool IsNew)> FindAsync<T>(DbSet<T> set, MasterRecordChanged m, CancellationToken token) where T : BaseEntity, ISharedRecord, new()
    {
        var row = await set.FirstOrDefaultAsync(x => x.Id == m.Record.Id, token);
        if (row is null && m.Deleted || row is not null && (m.Replay || row.SharedChangedAt > m.OccurredAtUtc)) return (null, false);
        var isNew = row is null;
        if (row is null) set.Add(row = new T { Id = m.Record.Id });
        row.SharedChangedAt = m.OccurredAtUtc;
        return (row, isNew);
    }

    // Not here yet: its own message is on the way, and this one is tried again after it.
    private static async Task<Guid?> ExistingAsync<T>(DbSet<T> set, Guid? id, CancellationToken token) where T : BaseEntity =>
        id is null || await set.AnyAsync(x => x.Id == id, token) ? id : throw new InvalidOperationException($"{typeof(T).Name} {id} has not arrived yet.");

    /// <summary>The code in capitals. One already taken here by another record gets a number.</summary>
    private static async Task<string> CodeAsync(IQueryable<string> others, MasterRecordData d, int length, CancellationToken token)
    {
        var code = (Cut(d.Code, length) ?? d.Id.ToString("N")[..8]).ToUpperInvariant();
        if (!await others.AnyAsync(x => x == code, token)) return code;
        for (var n = 2; ; n++)
        {
            var suffix = $"-{n}";
            var next = code[..Math.Min(code.Length, length - suffix.Length)] + suffix;
            if (!await others.AnyAsync(x => x == next, token)) return next;
        }
    }
}
