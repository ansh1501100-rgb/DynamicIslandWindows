using System.Diagnostics;
using DynamicIsland.Core.Interfaces;
using DynamicIsland.Core.Models;
using ActivityEvent = DynamicIsland.Core.Models.ActivityEvent;

namespace DynamicIsland.Activities;

/// <summary>
/// Monotonic Stopwatch-backed multi-timer service immune to wall-clock adjustments.
/// </summary>
public sealed class TimerService : ITimerService
{
    private sealed class TimerEntry
    {
        public required string Id { get; init; }
        public required string Label { get; init; }
        public required TimeSpan TotalDuration { get; init; }
        public long EndTimestamp { get; set; }
        public TimeSpan PausedRemaining { get; set; }
        public bool IsRunning { get; set; }
        public bool IsCompleted { get; set; }
    }

    private readonly object _gate = new();
    private readonly Dictionary<string, TimerEntry> _timers = new(StringComparer.Ordinal);
    private readonly IActivityEventBus _eventBus;
    private readonly Timer _tickTimer;
    private bool _disposed;

    public TimerService(IActivityEventBus eventBus)
    {
        _eventBus = eventBus;
        _tickTimer = new Timer(_ => Tick(), null, 200, 200);
    }

    public string Start(TimeSpan duration, string label = "Focus Timer")
    {
        if (duration <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(duration), "Timer duration must be positive.");
        }

        var id = "timer-" + Guid.NewGuid().ToString("N")[..10];
        var entry = new TimerEntry
        {
            Id = id,
            Label = string.IsNullOrWhiteSpace(label) ? "Timer" : label.Trim(),
            TotalDuration = duration,
            EndTimestamp = Stopwatch.GetTimestamp() + SecondsToTicks(duration.TotalSeconds),
            PausedRemaining = duration,
            IsRunning = true,
            IsCompleted = false
        };

        lock (_gate)
        {
            _timers[id] = entry;
        }

        PublishTimerActivity(entry, duration);
        return id;
    }

    public bool Pause(string id)
    {
        TimerEntry? entry;
        TimeSpan remaining;
        lock (_gate)
        {
            if (!_timers.TryGetValue(id, out entry) || !entry.IsRunning || entry.IsCompleted)
            {
                return false;
            }
            remaining = ComputeRemaining(entry);
            entry.PausedRemaining = remaining;
            entry.IsRunning = false;
        }

        PublishTimerActivity(entry, remaining);
        return true;
    }

    public bool Resume(string id)
    {
        TimerEntry? entry;
        TimeSpan remaining;
        lock (_gate)
        {
            if (!_timers.TryGetValue(id, out entry) || entry.IsRunning || entry.IsCompleted)
            {
                return false;
            }
            remaining = entry.PausedRemaining;
            entry.EndTimestamp = Stopwatch.GetTimestamp() + SecondsToTicks(remaining.TotalSeconds);
            entry.IsRunning = true;
        }

        PublishTimerActivity(entry, remaining);
        return true;
    }

    public bool Reset(string id)
    {
        TimerEntry? entry;
        lock (_gate)
        {
            if (!_timers.TryGetValue(id, out entry))
            {
                return false;
            }
            entry.IsCompleted = false;
            entry.IsRunning = true;
            entry.PausedRemaining = entry.TotalDuration;
            entry.EndTimestamp = Stopwatch.GetTimestamp() + SecondsToTicks(entry.TotalDuration.TotalSeconds);
        }

        PublishTimerActivity(entry, entry.TotalDuration);
        return true;
    }

    public bool Cancel(string id)
    {
        lock (_gate)
        {
            if (!_timers.Remove(id))
            {
                return false;
            }
        }

        _eventBus.TryPublish(new ActivityEvent(ActivityEventKind.Remove, null, id, nameof(TimerService)));
        return true;
    }

    public IReadOnlyList<TimerActivityData> GetTimers()
    {
        lock (_gate)
        {
            return _timers.Values.Select(e =>
            {
                var rem = e.IsRunning ? ComputeRemaining(e) : e.PausedRemaining;
                return new TimerActivityData(e.Id, e.Label, e.TotalDuration, rem, e.IsRunning, e.IsCompleted);
            }).ToArray();
        }
    }

    private void Tick()
    {
        List<(TimerEntry Entry, TimeSpan Remaining, bool JustCompleted)> updates = [];
        lock (_gate)
        {
            foreach (var entry in _timers.Values.ToArray())
            {
                if (!entry.IsRunning || entry.IsCompleted) continue;

                var remaining = ComputeRemaining(entry);
                bool done = remaining <= TimeSpan.Zero;
                if (done)
                {
                    remaining = TimeSpan.Zero;
                    entry.IsRunning = false;
                    entry.IsCompleted = true;
                    entry.PausedRemaining = TimeSpan.Zero;
                }
                updates.Add((entry, remaining, done));
            }
        }

        foreach (var (entry, remaining, justCompleted) in updates)
        {
            PublishTimerActivity(entry, remaining);
            if (justCompleted)
            {
                // Emit a short-lived completion notification alongside the completed timer.
                _eventBus.TryPublish(new ActivityEvent(
                    ActivityEventKind.Upsert,
                    new ActivityModel
                    {
                        Id = "notif-" + entry.Id,
                        Type = ActivityType.Notification,
                        Title = $"{entry.Label} finished",
                        Subtitle = $"Completed {Format(entry.TotalDuration)} countdown",
                        IconKey = "timer",
                        Glyph = "\uE916",
                        Priority = 92,
                        Status = ActivityStatus.Active,
                        ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(7),
                        ActivityData = new NotificationActivityData(
                            "DynamicIsland.Timers",
                            "Timer",
                            $"{entry.Label} finished",
                            $"Completed {Format(entry.TotalDuration)} countdown",
                            "timers",
                            1)
                    },
                    Source: nameof(TimerService)));
            }
        }
    }

    private void PublishTimerActivity(TimerEntry entry, TimeSpan remaining)
    {
        double progress = entry.TotalDuration.TotalSeconds > 0
            ? Math.Clamp(1.0 - (remaining.TotalSeconds / entry.TotalDuration.TotalSeconds), 0.0, 1.0)
            : 1.0;

        var model = new ActivityModel
        {
            Id = entry.Id,
            Type = ActivityType.Timer,
            Title = entry.IsCompleted ? $"{entry.Label} · Done" : entry.Label,
            Subtitle = entry.IsCompleted
                ? "Completed"
                : (entry.IsRunning ? Format(remaining) : $"{Format(remaining)} · Paused"),
            IconKey = "timer",
            Glyph = entry.IsCompleted ? "\uE73E" : "\uE916",
            Priority = entry.IsCompleted ? 96 : 92,
            Progress = progress,
            Status = entry.IsCompleted ? ActivityStatus.Completed : ActivityStatus.Active,
            IsPersistent = !entry.IsCompleted,
            IsExpandable = true,
            ExpiresAt = entry.IsCompleted ? DateTimeOffset.UtcNow.AddSeconds(12) : null,
            ActivityData = new TimerActivityData(
                entry.Id,
                entry.Label,
                entry.TotalDuration,
                remaining,
                entry.IsRunning,
                entry.IsCompleted)
        };

        _eventBus.TryPublish(new ActivityEvent(ActivityEventKind.Upsert, model, model.Id, nameof(TimerService)));
    }

    private static TimeSpan ComputeRemaining(TimerEntry entry)
    {
        long deltaTicks = entry.EndTimestamp - Stopwatch.GetTimestamp();
        if (deltaTicks <= 0) return TimeSpan.Zero;
        return TimeSpan.FromSeconds(deltaTicks / (double)Stopwatch.Frequency);
    }

    private static long SecondsToTicks(double seconds) => (long)Math.Round(seconds * Stopwatch.Frequency);

    public static string Format(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        return t.TotalHours >= 1
            ? $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}"
            : $"{t.Minutes:00}:{t.Seconds:00}";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _tickTimer.Dispose();
    }
}
