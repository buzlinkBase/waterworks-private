using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Readings;
using WaterWorks.Domain.Entities;
using WaterWorks.Domain.Setup;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Approvals;

/// <summary>The location's approval settings.</summary>
public sealed record ApprovalRulesDto(bool OwnerAdminOverride, int ReminderHours);

public static class ApprovalRules
{
    public const int DefaultReminderHours = 48;

    public static async Task<ApprovalRulesDto> ReadAsync(WaterWorksContext db, CancellationToken token)
    {
        var values = await db.LocationSettings.AsNoTracking()
            .Where(s => s.Key == SettingKeys.OwnerAdminOverride || s.Key == SettingKeys.ApprovalReminderHours).ToDictionaryAsync(s => s.Key, s => s.Value, token);
        var hours = int.TryParse(values.GetValueOrDefault(SettingKeys.ApprovalReminderHours), out var h) && h > 0 ? h : DefaultReminderHours;
        return new ApprovalRulesDto(values.GetValueOrDefault(SettingKeys.OwnerAdminOverride) == "true", hours);
    }
}

/// <summary>A waiting request. <see cref="Overdue"/>: its step has waited longer than the location's reminder time.</summary>
public sealed record ApprovalItem(
    string Type, Guid Id, string Title, string Detail, decimal? Amount, string RequestedBy, DateTime RequestedAt, int WaitingHours, bool Overdue, string Step, string Path,
    IReadOnlyList<string> WaitingFor, bool CanDecide, bool IsOverride);

public sealed record ApprovalInbox(int Count, int Overdue, IReadOnlyList<ApprovalItem> Items);

public sealed record ReassignRequest(Guid UserId, string? Note);

public interface IApprovalService
{
    Task<ApprovalRulesDto> GetRulesAsync(CancellationToken token);
    Task<ApprovalRulesDto> SaveRulesAsync(ApprovalRulesDto request, CancellationToken token);

    /// <summary>What the caller may decide. <paramref name="all"/> adds everything else waiting, for Owners and Admins.</summary>
    Task<ApprovalInbox> GetInboxAsync(bool all, CancellationToken token);

    Task ReassignAsync(string type, Guid requestId, ReassignRequest request, CancellationToken token);
}

public sealed class ApprovalService(IUnitOfWorkService uow, IApprovalEngine engine, ICurrentUser user, TimeProvider clock) : IApprovalService
{
    private readonly WaterWorksContext db = uow.Context;

    public Task<ApprovalRulesDto> GetRulesAsync(CancellationToken token) => ApprovalRules.ReadAsync(db, token);

    public async Task<ApprovalRulesDto> SaveRulesAsync(ApprovalRulesDto request, CancellationToken token)
    {
        if (request.ReminderHours is < 1 or > 24 * 30) throw new RuleException("The reminder time must be between 1 hour and 30 days.");

        await SetAsync(SettingKeys.OwnerAdminOverride, request.OwnerAdminOverride ? "true" : "false", "Owners and Admins may decide any approval step, including their own requests.", token);
        await SetAsync(SettingKeys.ApprovalReminderHours, request.ReminderHours.ToString(), "Hours a request may wait before it is shown as overdue in the approvals inbox.", token);
        await uow.CommitChangesAsync("", token);
        return await GetRulesAsync(token);
    }

    private async Task SetAsync(string key, string value, string description, CancellationToken token)
    {
        var setting = await db.LocationSettings.FirstOrDefaultAsync(s => s.Key == key, token);
        if (setting is null) db.LocationSettings.Add(new LocationSetting { Key = key, Value = value, Description = description });
        else setting.Value = value;
    }

    public async Task<ApprovalInbox> GetInboxAsync(bool all, CancellationToken token)
    {
        var rules = await ApprovalRules.ReadAsync(db, token);
        var now = clock.GetUtcNow().UtcDateTime;
        var subjects = await ApprovalSubjects.PendingAsync(db, token);
        var infos = await engine.DescribeAsync(subjects, token);
        var everything = all && user.IsOwnerOrAdmin;

        var items = subjects.Select(s =>
        {
            var info = infos[s.RequestId];
            var hours = Math.Max(0, (int)(now - info.WaitingSince).TotalHours);
            return new ApprovalItem(
                s.Type == ApprovalType.Memo ? "Adjustment" : s.Type.ToString(), s.RequestId, s.Title, s.Detail, s.Amount, s.RequestedBy, s.RequestedAt, hours,
                hours >= rules.ReminderHours, info.StepLabel, ApprovalTypes.Of(s.Type).Path, info.WaitingFor, info.CanDecide, info.IsOverride);
        }).Where(i => everything || i.CanDecide).OrderByDescending(i => i.Overdue).ThenBy(i => i.RequestedAt).ToList();

        return new ApprovalInbox(items.Count(i => i.CanDecide), items.Count(i => i.CanDecide && i.Overdue), items);
    }

    public async Task ReassignAsync(string type, Guid requestId, ReassignRequest request, CancellationToken token)
    {
        var kind = type == "Adjustment" ? ApprovalType.Memo : Enum.TryParse<ApprovalType>(type, out var parsed) ? parsed : throw new RuleException("Unknown kind of request.");
        var subject = (await ApprovalSubjects.PendingAsync(db, token)).FirstOrDefault(s => s.Type == kind && s.RequestId == requestId)
            ?? throw new NotFoundException("The waiting request");
        await engine.ReassignAsync(subject, request.UserId, request.Note, token);
    }
}
