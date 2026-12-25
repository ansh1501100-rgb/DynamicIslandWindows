using DynamicIsland.Core.Interfaces;
using DynamicIsland.Core.Models;

namespace DynamicIsland.Engine;

/// <summary>
/// Resolves primary, secondary, and temporary-notification activity selection without letting
/// low-priority background telemetry interrupt user interactions or active media/timers.
/// </summary>
public sealed class PriorityScheduler : IPriorityScheduler
{
    public ActivityModel? SelectPrimary(
        IReadOnlyList<ActivityModel> activities,
        string? pinnedActivityId,
        AppSettings settings)
    {
        var eligible = activities
            .Where(IsEligibleForCompact)
            .Where(a => a.Type != ActivityType.Notification)
            .Where(a => a.Type != ActivityType.System || settings.Activities.ShowSystemInCompactWhenIdle || a.Id == pinnedActivityId)
            .ToArray();

        if (eligible.Length == 0)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(pinnedActivityId))
        {
            var pinned = eligible.FirstOrDefault(a => a.Id == pinnedActivityId);
            if (pinned is not null)
            {
                return pinned;
            }
        }

        return eligible
            .OrderByDescending(a => ComputeEffectiveScore(a, settings))
            .ThenByDescending(a => a.UpdatedAt)
            .FirstOrDefault();
    }

    public IReadOnlyList<ActivityModel> SelectSecondary(
        IReadOnlyList<ActivityModel> activities,
        ActivityModel? primary,
        int maxCount = 3)
    {
        return activities
            .Where(IsEligibleForCompact)
            .Where(a => primary is null || a.Id != primary.Id)
            .Where(a => a.Type is not ActivityType.System and not ActivityType.Notification)
            .OrderByDescending(a => a.Priority)
            .ThenByDescending(a => a.UpdatedAt)
            .Take(Math.Max(0, maxCount))
            .ToArray();
    }

    public ActivityModel? SelectTemporaryNotification(
        IReadOnlyList<ActivityModel> activities,
        PresentationState currentPresentation)
    {
        // Never abruptly hijack an activity the user has explicitly expanded.
        if (currentPresentation == PresentationState.Expanded)
        {
            return null;
        }

        return activities
            .Where(a => a.Type == ActivityType.Notification &&
                        a.Status is ActivityStatus.Active or ActivityStatus.Created)
            .OrderByDescending(a => a.Priority)
            .ThenByDescending(a => a.CreatedAt)
            .FirstOrDefault();
    }

    private static bool IsEligibleForCompact(ActivityModel activity)
    {
        if (activity.Status is not (ActivityStatus.Active or ActivityStatus.Completed))
        {
            return false;
        }

        if (activity.ActivityData is BatteryActivityData battery)
        {
            // Routine battery status shouldn't dominate compact mode unless charging just changed or low/critical.
            if (!battery.HasBattery) return false;
            return battery.IsLowBattery || battery.IsCriticalBattery || battery.IsCharging;
        }

        return true;
    }

    private static int ComputeEffectiveScore(ActivityModel activity, AppSettings settings)
    {
        int baseWeight = settings.Behavior.ActivityPriorities.TryGetValue(activity.Type, out int configured)
            ? configured
            : activity.Priority;

        int bonus = 0;
        if (activity.ActivityData is MusicActivityData music)
        {
            bonus += music.IsPlaying ? 18 : -15;
        }
        else if (activity.ActivityData is TimerActivityData timer)
        {
            bonus += timer.IsCompleted ? 25 : (timer.IsRunning ? 15 : -10);
        }
        else if (activity.ActivityData is BatteryActivityData battery)
        {
            if (battery.IsCriticalBattery) bonus += 40;
            else if (battery.IsLowBattery) bonus += 20;
            else bonus -= 25;
        }

        return Math.Max(baseWeight, activity.Priority) + bonus;
    }
}
