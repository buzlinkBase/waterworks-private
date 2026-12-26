using Microsoft.EntityFrameworkCore;
using Onepunch.MasterData.Contracts;
using WaterWorks.Core.Common;
using WaterWorks.Domain.Entities;
using WaterWorks.Domain.Setup;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Shared;

public interface ISharedRecordLink
{
    /// <summary>The first time a set-up location is seen, every consumer it already has is noted for the Admin app. Does nothing after that.</summary>
    Task LinkAsync(CancellationToken token);

    /// <summary>Writes a consumer's basic details changed in the Admin app.</summary>
    Task ApplyAsync(MasterRecordChanged change, CancellationToken token);
}

/// <summary>
/// Keeps the consumers' name, address and contact the same here and in Admin's Consumers list. Consumers are opened and closed
/// here only, where they get their route, class and meter, so a message never adds one, renumbers one or changes its state.
/// </summary>
public sealed class SharedRecordLink(IUnitOfWorkService uow, TimeProvider clock) : ISharedRecordLink
{
    private readonly WaterWorksContext db = uow.Context;

    public async Task LinkAsync(CancellationToken token)
    {
        var profile = await db.LocationProfiles.FirstOrDefaultAsync(token);
        if (profile is not { SetupState: LocationSetupState.Completed, SharedLinkedAt: null }) return;
        foreach (var row in await db.Consumers.AsNoTracking().OrderBy(c => c.CreatedAt).ToListAsync(token))
            db.SharedChanges.Add(SharedRecordInterceptor.Change(new MasterRecordChanged
            {
                Record = SharedRecordMap.Of(row)!, Replay = true, OccurredAtUtc = DateTime.SpecifyKind(row.UpdatedAt ?? row.CreatedAt, DateTimeKind.Utc),
            }));
        profile.SharedLinkedAt = clock.GetUtcNow().UtcDateTime;
        await uow.CommitChangesAsync("", token);
    }

    public async Task ApplyAsync(MasterRecordChanged m, CancellationToken token)
    {
        var d = m.Record;
        if (d.Kind != MasterRecordKind.Consumer || m.Source == SharedRecordMap.Source || m.Replay || m.Deleted) return;
        var row = await db.Consumers.FirstOrDefaultAsync(c => c.Id == d.Id, token);
        if (row is null || row.SharedChangedAt > m.OccurredAtUtc) return;

        if (m.Touches(nameof(d.Name))) row.Name = Cut(d.Name, 200) ?? row.Name;
        if (m.Touches(nameof(d.Address))) row.Address = Cut(d.Address, 300);
        if (m.Touches(nameof(d.Phone))) row.ContactNo = Cut(d.Phone, 50);
        if (m.Touches(nameof(d.Email))) row.Email = Cut(d.Email, 200);
        row.SharedChangedAt = m.OccurredAtUtc;

        db.ReceivingShared = true;
        try { await uow.CommitChangesAsync("", token); }
        finally { db.ReceivingShared = false; }
    }

    private static string? Cut(string? value, int length) => string.IsNullOrWhiteSpace(value) ? null : value.Trim() is var text ? text[..Math.Min(text.Length, length)] : null;
}
