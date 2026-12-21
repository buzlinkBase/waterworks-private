using WaterWorks.Domain.Entities;

namespace WaterWorks.Core.Approvals;

public sealed record SlaDecision(bool Remind, bool Escalate);

/// <summary>Reminder and escalation timing of a step (as in HRIS), with no I/O.</summary>
public static class ApprovalSlaPolicy
{
    public const int MaxReminders = 10;

    public static bool HasSla(ApprovalWorkflowStep step) =>
        step.RemindAfterHours is > 0 || (step.EscalateAfterHours is > 0 && step.EscalateToUserId.HasValue);

    public static SlaDecision Evaluate(ApprovalInstance instance, ApprovalWorkflowStep step, DateTime nowUtc)
    {
        var waited = nowUtc - instance.StepEnteredAt;
        if (waited <= TimeSpan.Zero) return new(false, false);

        var escalate = step.EscalateAfterHours is > 0 && step.EscalateToUserId.HasValue && instance.EscalatedToUserId is null
            && waited >= TimeSpan.FromHours(step.EscalateAfterHours.Value);

        var remind = false;
        if (step.RemindAfterHours is > 0 && instance.ReminderCount < MaxReminders)
        {
            if (instance.ReminderCount == 0) remind = waited >= TimeSpan.FromHours(step.RemindAfterHours.Value);
            else if (step.RemindRepeatHours is > 0 && instance.LastReminderAt is { } last) remind = nowUtc - last >= TimeSpan.FromHours(step.RemindRepeatHours.Value);
        }
        return new(remind, escalate);
    }
}
