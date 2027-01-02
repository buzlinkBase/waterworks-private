using Microsoft.EntityFrameworkCore;
using Onepunch.MasterData.Contracts;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Domain.Setup;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Shared;

public interface ISharedRecordLink
{
    /// <summary>
    /// The first time a set-up location is seen: every consumer, material and asset it already has is noted for the Admin app, and
    /// <paramref name="ask"/> asks Tenant Service for the items the company keeps there. Does nothing after that.
    /// </summary>
    Task LinkAsync(Func<MasterRecordsRequested, Task> ask, CancellationToken token);

    /// <summary>Writes the basic details of a consumer or an asset, or a unit, category or item, changed in the Admin app or another product.</summary>
    Task ApplyAsync(MasterRecordChanged change, CancellationToken token);

    /// <summary>Follows a change to an employee who is in a crew.</summary>
    Task ApplyAsync(EmployeeUpdate employee, CancellationToken token);
}

/// <summary>What a crew follows of an employee.</summary>
public sealed record EmployeeUpdate(Guid Id, string Name, bool Left, DateTime OccurredAtUtc);

/// <summary>
/// Keeps the consumers' name, address and contact the same here and in Admin's Consumers list. Consumers are opened and closed
/// here only, where they get their route, class and meter, so a message never adds one, renumbers one or changes its state.
/// Assets work the same way: they are added and retired here, where their jobs and schedules are.
/// Materials are the company's shared items: one added or changed elsewhere is written here too, all but its price.
/// </summary>
public sealed partial class SharedRecordLink(IUnitOfWorkService uow, TimeProvider clock) : ISharedRecordLink
{
    private readonly WaterWorksContext db = uow.Context;

    public async Task LinkAsync(Func<MasterRecordsRequested, Task> ask, CancellationToken token)
    {
        var profile = await db.LocationProfiles.FirstOrDefaultAsync(token);
        if (profile is not { SetupState: LocationSetupState.Completed } || profile is { SharedLinkedAt: not null, ItemsLinkedAt: not null, AssetsLinkedAt: not null }) return;
        var now = clock.GetUtcNow().UtcDateTime;
        if (profile.SharedLinkedAt is null)
        {
            await NoteAllAsync(db.Consumers, token);
            profile.SharedLinkedAt = now;
        }
        if (profile.ItemsLinkedAt is null)
        {
            await NoteAllAsync(db.MaterialUnits, token);
            await NoteAllAsync(db.MaterialCategories, token);
            await NoteAllAsync(db.Materials, token);
            // Asked before the save: if either fails, both happen again, which changes nothing.
            await ask(new MasterRecordsRequested
            {
                TenantId = profile.TenantId, Source = SharedRecordMap.Source, Kinds = [MasterRecordKind.Unit, MasterRecordKind.ItemCategory, MasterRecordKind.Item],
            });
            profile.ItemsLinkedAt = now;
        }
        if (profile.AssetsLinkedAt is null)
        {
            await NoteAllAsync(db.Assets, token);
            profile.AssetsLinkedAt = now;
        }
        await uow.CommitChangesAsync("", token);
    }

    private async Task NoteAllAsync<T>(IQueryable<T> rows, CancellationToken token) where T : BaseEntity, ISharedRecord
    {
        foreach (var row in await rows.AsNoTracking().OrderBy(r => r.CreatedAt).ToListAsync(token))
            db.SharedChanges.Add(SharedRecordInterceptor.Change(new MasterRecordChanged
            {
                Record = SharedRecordMap.Of(row)!, Replay = true, OccurredAtUtc = DateTime.SpecifyKind(row.UpdatedAt ?? row.CreatedAt, DateTimeKind.Utc),
            }));
    }

    public async Task ApplyAsync(MasterRecordChanged m, CancellationToken token)
    {
        if (m.Source == SharedRecordMap.Source) return;
        if (m.Record.Kind is MasterRecordKind.Unit or MasterRecordKind.ItemCategory or MasterRecordKind.Item) { await ItemsAsync(m, token); return; }
        if (m.Replay || m.Deleted) return;
        if (m.Record.Kind == MasterRecordKind.Asset) await AssetAsync(m, token);
        else if (m.Record.Kind == MasterRecordKind.Consumer) await ConsumerAsync(m, token);
    }

    private async Task AssetAsync(MasterRecordChanged m, CancellationToken token)
    {
        var d = m.Record;
        var row = await db.Assets.FirstOrDefaultAsync(a => a.Id == d.Id, token);
        if (row is null || row.SharedChangedAt > m.OccurredAtUtc) return;

        if (m.Touches(nameof(d.Name))) row.Name = Cut(d.Name, 200) ?? row.Name;
        if (m.Touches(nameof(d.Address))) row.Address = Cut(d.Address, 300);
        if (m.Touches(nameof(d.Description))) row.Specification = Cut(d.Description, 200);
        if (m.Touches(nameof(d.Brand))) row.Manufacturer = Cut(d.Brand, 100);
        row.SharedChangedAt = m.OccurredAtUtc;
        await SaveReceivedAsync(token);
    }

    private async Task ConsumerAsync(MasterRecordChanged m, CancellationToken token)
    {
        var d = m.Record;
        var row = await db.Consumers.FirstOrDefaultAsync(c => c.Id == d.Id, token);
        if (row is null || row.SharedChangedAt > m.OccurredAtUtc) return;

        if (m.Touches(nameof(d.Name))) row.Name = Cut(d.Name, 200) ?? row.Name;
        if (m.Touches(nameof(d.Address))) row.Address = Cut(d.Address, 300);
        if (m.Touches(nameof(d.Phone))) row.ContactNo = Cut(d.Phone, 50);
        if (m.Touches(nameof(d.Email))) row.Email = Cut(d.Email, 200);
        row.SharedChangedAt = m.OccurredAtUtc;
        await SaveReceivedAsync(token);
    }

    // Not noted again for the others: it came from them.
    private async Task SaveReceivedAsync(CancellationToken token)
    {
        db.ReceivingShared = true;
        try { await uow.CommitChangesAsync("", token); }
        finally { db.ReceivingShared = false; }
    }

    private static string? Cut(string? value, int length) => string.IsNullOrWhiteSpace(value) ? null : value.Trim() is var text ? text[..Math.Min(text.Length, length)] : null;
}
