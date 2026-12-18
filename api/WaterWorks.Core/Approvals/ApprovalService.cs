using Microsoft.EntityFrameworkCore;
using WaterWorks.Core.Common;
using WaterWorks.Core.Readings;
using WaterWorks.Domain.Entities;
using WaterWorks.Domain.Setup;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core.Approvals;

/// <summary>How the location wants things approved. Read from the location's settings, with safe defaults when none are set.</summary>
public sealed record ApprovalRulesDto(decimal SecondApprovalAmount, int ReminderHours);

public static class ApprovalRules
{
    public const int DefaultReminderHours = 48;

    public static async Task<ApprovalRulesDto> ReadAsync(WaterWorksContext db, CancellationToken token)
    {
        var values = await db.LocationSettings.AsNoTracking()
            .Where(s => s.Key == SettingKeys.SecondApprovalAmount || s.Key == SettingKeys.ApprovalReminderHours).ToDictionaryAsync(s => s.Key, s => s.Value, token);
        var amount = decimal.TryParse(values.GetValueOrDefault(SettingKeys.SecondApprovalAmount), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var a) ? Math.Max(0, a) : 0;
        var hours = int.TryParse(values.GetValueOrDefault(SettingKeys.ApprovalReminderHours), out var h) && h > 0 ? h : DefaultReminderHours;
        return new ApprovalRulesDto(amount, hours);
    }
}

/// <summary>What the caller may decide, from their permissions.</summary>
public sealed record ApprovalCaller(bool CanApproveAdjustments, bool CanApproveLarge, bool CanApproveDiscounts);

/// <summary>A request waiting for the caller. <see cref="Overdue"/>: it has waited longer than the location's reminder time.</summary>
public sealed record ApprovalItem(
    string Type, Guid Id, string Title, string Detail, decimal? Amount, string RequestedBy, DateTime RequestedAt, int WaitingHours, bool Overdue, string Step, string Path);

public sealed record ApprovalInbox(int Count, int Overdue, IReadOnlyList<ApprovalItem> Items);

public interface IApprovalService
{
    Task<ApprovalRulesDto> GetRulesAsync(CancellationToken token);
    Task<ApprovalRulesDto> SaveRulesAsync(ApprovalRulesDto request, CancellationToken token);
    Task<ApprovalInbox> GetInboxAsync(ApprovalCaller caller, CancellationToken token);
}

/// <summary>
/// The approvals inbox: everything waiting for a decision the caller may make, oldest first with the overdue ones
/// on top, and the location's approval rules (the amount that needs a second approval, the reminder time).
/// </summary>
public sealed class ApprovalService(WaterWorksContext db, ICurrentUser user, TimeProvider clock) : IApprovalService
{
    public Task<ApprovalRulesDto> GetRulesAsync(CancellationToken token) => ApprovalRules.ReadAsync(db, token);

    public async Task<ApprovalRulesDto> SaveRulesAsync(ApprovalRulesDto request, CancellationToken token)
    {
        if (request.SecondApprovalAmount < 0 || decimal.Round(request.SecondApprovalAmount, 2) != request.SecondApprovalAmount)
            throw new RuleException("The amount must be 0 or more, with at most two decimals. Use 0 for one approval only.");
        if (request.ReminderHours is < 1 or > 24 * 30) throw new RuleException("The reminder time must be between 1 hour and 30 days.");

        await SetAsync(SettingKeys.SecondApprovalAmount, request.SecondApprovalAmount.ToString(System.Globalization.CultureInfo.InvariantCulture), "Credit and debit memos of this amount or more need a second approval. 0 = one approval is enough.", token);
        await SetAsync(SettingKeys.ApprovalReminderHours, request.ReminderHours.ToString(), "Hours a request may wait before it is shown as overdue in the approvals inbox.", token);
        await db.SaveChangesAsync(token);
        return await GetRulesAsync(token);
    }

    private async Task SetAsync(string key, string value, string description, CancellationToken token)
    {
        var setting = await db.LocationSettings.FirstOrDefaultAsync(s => s.Key == key, token);
        if (setting is null) db.LocationSettings.Add(new LocationSetting { Key = key, Value = value, Description = description });
        else setting.Value = value;
    }

    public async Task<ApprovalInbox> GetInboxAsync(ApprovalCaller caller, CancellationToken token)
    {
        var rules = await ApprovalRules.ReadAsync(db, token);
        var now = clock.GetUtcNow().UtcDateTime;
        var me = user.UserId;
        var items = new List<ApprovalItem>();

        if (caller.CanApproveAdjustments)
        {
            var pending = await db.Adjustments.AsNoTracking().Include(a => a.Consumer)
                .Where(a => a.AdjustmentState == AdjustmentStatus.Pending || a.AdjustmentState == AdjustmentStatus.PartlyApproved).ToListAsync(token);
            foreach (var a in pending)
            {
                if (a.RequestedByUserId == me) continue; // not for the person who asked
                var second = a.AdjustmentState == AdjustmentStatus.PartlyApproved;
                if (second && (!caller.CanApproveLarge || a.FirstApprovedByUserId == me)) continue;
                var since = second ? a.FirstApprovedAt ?? a.CreatedAt : a.CreatedAt;
                items.Add(Item("Adjustment", a.Id, $"{a.Kind} memo · {a.Consumer.Name}", a.Reason, a.Amount, a.RequestedBy, since, now, rules,
                    a.RequiresSecondApproval ? (second ? "Second approval" : "First approval") : "Approval", "/adjustments"));
            }
        }

        if (caller.CanApproveDiscounts)
        {
            var pending = await db.DiscountEnrollments.AsNoTracking().Include(e => e.Consumer).Include(e => e.DiscountType)
                .Where(e => e.EnrollmentState == EnrollmentStatus.Pending).ToListAsync(token);
            items.AddRange(pending.Select(e => Item("Discount", e.Id, $"{e.DiscountType.Name} · {e.Consumer.Name}", e.Notes ?? "Discount application", null, e.RequestedBy, e.CreatedAt, now, rules, "Approval", "/discounts")));
        }

        var ordered = items.OrderByDescending(i => i.Overdue).ThenBy(i => i.RequestedAt).ToList();
        return new ApprovalInbox(ordered.Count, ordered.Count(i => i.Overdue), ordered);
    }

    private static ApprovalItem Item(string type, Guid id, string title, string detail, decimal? amount, string requestedBy, DateTime since, DateTime now, ApprovalRulesDto rules, string step, string path)
    {
        var hours = Math.Max(0, (int)(now - since).TotalHours);
        return new ApprovalItem(type, id, title, detail, amount, requestedBy, since, hours, hours >= rules.ReminderHours, step, path);
    }
}
