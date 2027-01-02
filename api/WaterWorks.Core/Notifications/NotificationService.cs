using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Readings;
using WaterWorks.Domain.Entities;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Notifications;

public sealed record NotificationDto(Guid Id, NotificationKind Kind, string Title, string? Body, string Path, int Count, DateTime SentAt, bool IsRead);
public sealed record NotificationList(int Unread, IReadOnlyList<NotificationDto> Items);
/// <param name="Ids">Null: all of them.</param>
public sealed record MarkReadRequest(IReadOnlyList<Guid>? Ids = null);

public interface INotificationService
{
    /// <summary>The caller's own, newest first.</summary>
    Task<NotificationList> GetAsync(CancellationToken token);
    Task<NotificationList> MarkReadAsync(MarkReadRequest request, CancellationToken token);
}

public sealed class NotificationService(IUnitOfWorkService uow, ICurrentUser user, TimeProvider clock) : INotificationService
{
    private const int Shown = 30;
    private readonly WaterWorksContext db = uow.Context;

    public async Task<NotificationList> GetAsync(CancellationToken token)
    {
        if (user.UserId is not { } me) return new NotificationList(0, []);
        var mine = db.UserNotifications.AsNoTracking().Where(n => n.UserId == me);
        var unread = await mine.CountAsync(n => n.ReadAt == null, token);
        var rows = await mine.OrderByDescending(n => n.SentAt).ThenByDescending(n => n.Id).Take(Shown).ToListAsync(token);
        return new NotificationList(unread, rows.Select(n => new NotificationDto(n.Id, n.Kind, n.Title, n.Body, n.Path, n.Count, DateTime.SpecifyKind(n.SentAt, DateTimeKind.Utc), n.ReadAt is not null)).ToList());
    }

    public async Task<NotificationList> MarkReadAsync(MarkReadRequest request, CancellationToken token)
    {
        if (user.UserId is { } me)
        {
            var rows = db.UserNotifications.Where(n => n.UserId == me && n.ReadAt == null);
            if (request.Ids is { } ids) rows = rows.Where(n => ids.Contains(n.Id));
            foreach (var n in await rows.ToListAsync(token)) n.ReadAt = clock.GetUtcNow().UtcDateTime;
            await uow.CommitChangesAsync("", token);
        }
        return await GetAsync(token);
    }
}

public static class Notify
{
    /// <summary>Adds it to what is being saved, so nobody is told of something that wasn't. Many of the same in one save show as one.</summary>
    public static void Add(WaterWorksContext db, DateTime now, Guid userId, NotificationKind kind, string title, string? body, string path)
    {
        var same = db.ChangeTracker.Entries<UserNotification>().Where(e => e.State == EntityState.Added).Select(e => e.Entity)
            .FirstOrDefault(n => n.UserId == userId && n.Kind == kind && n.Title == title);
        if (same is not null)
        {
            same.Count++;
            same.Body = $"{same.Count} of these came together.";
            return;
        }
        db.UserNotifications.Add(new UserNotification { Id = Guid.CreateVersion7(), UserId = userId, Kind = kind, Title = Cut(title, 200)!, Body = Cut(Text.Clean(body), 600), Path = path, SentAt = now });
    }

    private static string? Cut(string? text, int max) => text?.Length > max ? text[..max] : text;
}
