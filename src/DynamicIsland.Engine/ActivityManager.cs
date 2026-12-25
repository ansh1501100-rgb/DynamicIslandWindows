using DynamicIsland.Core.Interfaces;
using DynamicIsland.Core.Models;
using Microsoft.Extensions.Logging;

namespace DynamicIsland.Engine;

/// <summary>
/// Thread-safe owner of activity lifecycle, duplicate detection, expiration, and history recording.
/// </summary>
public sealed class ActivityManager : IActivityManager
{
    private readonly object _gate = new();
    private readonly Dictionary<string, ActivityModel> _items = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _dedupIndex = new(StringComparer.OrdinalIgnoreCase);
    private readonly ISettingsStore _settingsStore;
    private readonly IActivityHistoryStore? _historyStore;
    private readonly ILogger<ActivityManager> _logger;

    public event EventHandler<ActivityChangedEventArgs>? Changed;

    public ActivityManager(
        ISettingsStore settingsStore,
        ILogger<ActivityManager> logger,
        IActivityHistoryStore? historyStore = null)
    {
        _settingsStore = settingsStore;
        _logger = logger;
        _historyStore = historyStore;
    }

    public IReadOnlyList<ActivityModel> GetAll()
    {
        lock (_gate)
        {
            return _items.Values
                .Select(a => a.Clone())
                .OrderByDescending(a => a.Priority)
                .ThenByDescending(a => a.UpdatedAt)
                .ToArray();
        }
    }

    public ActivityModel? GetById(string id)
    {
        lock (_gate)
        {
            return _items.TryGetValue(id, out var item) ? item.Clone() : null;
        }
    }

    public void Upsert(ActivityModel activity)
    {
        ArgumentNullException.ThrowIfNull(activity);
        if (!IsTypeEnabled(activity.Type))
        {
            return;
        }

        ActivityModel stored;
        lock (_gate)
        {
            var effectiveId = activity.Id;
            if (!string.IsNullOrWhiteSpace(activity.DeduplicationKey) &&
                _dedupIndex.TryGetValue(activity.DeduplicationKey, out var existingId) &&
                _items.ContainsKey(existingId))
            {
                effectiveId = existingId;
            }

            if (_items.TryGetValue(effectiveId, out var existing))
            {
                // Do not resurrect an explicitly dismissed activity unless it is re-created cleanly.
                if (existing.Status == ActivityStatus.Dismissed && activity.Status == ActivityStatus.Created)
                {
                    return;
                }

                existing.Title = activity.Title;
                existing.Subtitle = activity.Subtitle;
                existing.IconKey = activity.IconKey;
                existing.Glyph = activity.Glyph;
                existing.Priority = activity.Priority;
                existing.Progress = activity.Progress;
                existing.ExpiresAt = activity.ExpiresAt;
                existing.IsExpandable = activity.IsExpandable;
                existing.IsPersistent = activity.IsPersistent;
                existing.ActivityData = activity.ActivityData;
                existing.UpdatedAt = DateTimeOffset.UtcNow;

                if (existing.Status is ActivityStatus.Created or ActivityStatus.Pending or ActivityStatus.Stale)
                {
                    existing.Status = activity.Status == ActivityStatus.Created ? ActivityStatus.Active : activity.Status;
                }
                else if (activity.Status != ActivityStatus.Created)
                {
                    existing.Status = activity.Status;
                }

                stored = existing;
            }
            else
            {
                stored = activity.Clone();
                if (stored.Status is ActivityStatus.Created or ActivityStatus.Pending)
                {
                    stored.Status = ActivityStatus.Active;
                }
                stored.UpdatedAt = DateTimeOffset.UtcNow;
                _items[stored.Id] = stored;
                if (!string.IsNullOrWhiteSpace(stored.DeduplicationKey))
                {
                    _dedupIndex[stored.DeduplicationKey] = stored.Id;
                }
            }
        }

        Publish();
    }

    public void Complete(string id)
    {
        ActivityModel? completedCopy = null;
        lock (_gate)
        {
            if (!_items.TryGetValue(id, out var item)) return;
            item.Status = ActivityStatus.Completed;
            item.Progress = 1.0;
            item.IsPersistent = false;
            item.UpdatedAt = DateTimeOffset.UtcNow;
            item.ExpiresAt ??= DateTimeOffset.UtcNow.AddSeconds(6);
            completedCopy = item.Clone();
        }

        RecordHistoryFireAndForget(completedCopy);
        Publish();
    }

    public void Suspend(string id)
    {
        lock (_gate)
        {
            if (!_items.TryGetValue(id, out var item)) return;
            item.Status = ActivityStatus.Suspended;
            item.UpdatedAt = DateTimeOffset.UtcNow;
        }
        Publish();
    }

    public void Restore(string id)
    {
        lock (_gate)
        {
            if (!_items.TryGetValue(id, out var item)) return;
            if (item.Status is ActivityStatus.Suspended or ActivityStatus.Stale)
            {
                item.Status = ActivityStatus.Active;
                item.UpdatedAt = DateTimeOffset.UtcNow;
            }
        }
        Publish();
    }

    public void Dismiss(string id)
    {
        ActivityModel? dismissedCopy = null;
        lock (_gate)
        {
            if (!_items.TryGetValue(id, out var item)) return;
            item.Status = ActivityStatus.Dismissed;
            item.UpdatedAt = DateTimeOffset.UtcNow;
            dismissedCopy = item.Clone();
            RemoveInternal(id, item);
        }

        RecordHistoryFireAndForget(dismissedCopy);
        Publish();
    }

    public void Remove(string id)
    {
        bool removed;
        lock (_gate)
        {
            if (_items.TryGetValue(id, out var item))
            {
                RemoveInternal(id, item);
                removed = true;
            }
            else
            {
                removed = false;
            }
        }

        if (removed)
        {
            Publish();
        }
    }

    public void SweepExpired(DateTimeOffset now)
    {
        var changed = false;
        var expiredCopies = new List<ActivityModel>();

        lock (_gate)
        {
            foreach (var item in _items.Values.ToArray())
            {
                if (item.ExpiresAt.HasValue && item.ExpiresAt.Value <= now)
                {
                    expiredCopies.Add(item.Clone());
                    RemoveInternal(item.Id, item);
                    changed = true;
                    continue;
                }

                // Mark non-persistent idle activities stale after 2 minutes without updates.
                if (!item.IsPersistent &&
                    item.Status == ActivityStatus.Active &&
                    (now - item.UpdatedAt) > TimeSpan.FromMinutes(2))
                {
                    item.Status = ActivityStatus.Stale;
                    changed = true;
                }
            }
        }

        if (changed)
        {
            foreach (var copy in expiredCopies)
            {
                RecordHistoryFireAndForget(copy);
            }
            Publish();
        }
    }

    private void RemoveInternal(string id, ActivityModel item)
    {
        _items.Remove(id);
        if (!string.IsNullOrWhiteSpace(item.DeduplicationKey) &&
            _dedupIndex.TryGetValue(item.DeduplicationKey, out var mapped) &&
            mapped == id)
        {
            _dedupIndex.Remove(item.DeduplicationKey);
        }
    }

    private bool IsTypeEnabled(ActivityType type)
    {
        var s = _settingsStore.Current.Activities;
        return type switch
        {
            ActivityType.Music => s.EnableMusic,
            ActivityType.Notification => s.EnableNotifications,
            ActivityType.Timer => s.EnableTimers,
            ActivityType.Download => s.EnableDownloads,
            ActivityType.Battery => s.EnableBattery,
            ActivityType.System => s.EnableSystemMonitoring,
            _ => true
        };
    }

    private void RecordHistoryFireAndForget(ActivityModel? copy)
    {
        if (copy is null || _historyStore is null || !_settingsStore.Current.Privacy.PersistHistory)
        {
            return;
        }

        if (copy.Type == ActivityType.System)
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await _historyStore.RecordAsync(copy).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Failed to persist activity history for {ActivityId}", copy.Id);
            }
        });
    }

    private void Publish()
    {
        var all = GetAll();
        var primary = all.FirstOrDefault(x => x.Status is ActivityStatus.Active or ActivityStatus.Completed);
        Changed?.Invoke(this, new ActivityChangedEventArgs(primary, all));
    }
}
