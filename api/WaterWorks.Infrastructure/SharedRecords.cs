using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Onepunch.MasterData.Contracts;
using WaterWorks.Domain.Entities;

namespace WaterWorks.Infrastructure;

/// <summary>Where each shared field lives on Water Works's own records.</summary>
public static class SharedRecordMap
{
    public const string Source = MasterRecordSources.WaterWorks;

    /// <summary>The basic fields of a record, or null when it isn't shared.</summary>
    public static MasterRecordData? Of(object entity) => entity switch
    {
        // A disconnected consumer is still one: only a closed account is out of use.
        Consumer c => new()
        {
            Id = c.Id, Kind = MasterRecordKind.Consumer, Code = c.AccountNo, Name = c.Name, Address = c.Address, Phone = c.ContactNo, Email = c.Email,
            IsActive = c.ConsumerState != ConsumerStatus.Closed,
        },
        // What only Admin and Procurement keep of an item (its barcode, brand) is not known here, and never named as changed.
        MaterialUnit u => new() { Id = u.Id, Kind = MasterRecordKind.Unit, Code = u.Code, Name = u.Name, IsActive = u.IsActive },
        MaterialCategory c => new() { Id = c.Id, Kind = MasterRecordKind.ItemCategory, Code = c.Code, Name = c.Name, IsActive = c.IsActive },
        Material m => new() { Id = m.Id, Kind = MasterRecordKind.Item, Code = m.Code, Name = m.Name, ParentId = m.CategoryId, UnitId = m.UnitId, IsActive = m.IsActive },
        // Where it is on the map, its condition and its cost stay here.
        Asset a => new()
        {
            Id = a.Id, Kind = MasterRecordKind.Asset, Code = a.Code, Name = a.Name, Address = a.Address, Description = a.Specification, Brand = a.Manufacturer, IsActive = a.IsActive,
        },
        _ => null,
    };
}

/// <summary>
/// Notes every change to a shared record for the Admin app, whichever screen or import made it
/// (Observer on the save). A change received from it is not noted (<see cref="WaterWorksContext.ReceivingShared"/>).
/// </summary>
public sealed class SharedRecordInterceptor : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData data, InterceptionResult<int> result)
    {
        Note(data.Context);
        return base.SavingChanges(data, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData data, InterceptionResult<int> result, CancellationToken token = default)
    {
        Note(data.Context);
        return base.SavingChangesAsync(data, result, token);
    }

    private static void Note(DbContext? context)
    {
        if (context is not WaterWorksContext { ReceivingShared: false } db) return;
        foreach (var entry in db.ChangeTracker.Entries<ISharedRecord>().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToList())
        {
            if (SharedRecordMap.Of(entry.Entity) is not { } record) continue;
            var before = entry.State == EntityState.Added ? null : SharedRecordMap.Of(entry.OriginalValues.ToObject());
            var changed = before is null ? null : Differences(before, record);
            if (changed is { Count: 0 } && entry.State == EntityState.Modified) continue;

            var now = DateTime.UtcNow;
            entry.Entity.SharedChangedAt = now;
            // Left from a save of the same change that failed and is tried again.
            foreach (var noted in db.ChangeTracker.Entries<SharedChange>().Where(e => e.State == EntityState.Added && e.Entity.RecordId == record.Id).ToList())
                noted.State = EntityState.Detached;
            db.Add(Change(new MasterRecordChanged { Record = record, Changed = changed, Before = before, Deleted = entry.State == EntityState.Deleted, OccurredAtUtc = now }));
        }
    }

    public static SharedChange Change(MasterRecordChanged message) =>
        new() { RecordId = message.Record.Id, Message = JsonSerializer.Serialize(message with { Source = SharedRecordMap.Source }) };

    private static List<string> Differences(MasterRecordData before, MasterRecordData after) =>
        typeof(MasterRecordData).GetProperties().Where(p => !Equals(p.GetValue(before), p.GetValue(after))).Select(p => p.Name).ToList();
}
