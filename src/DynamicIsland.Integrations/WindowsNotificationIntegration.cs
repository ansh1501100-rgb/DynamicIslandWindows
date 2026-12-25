using System.Collections.Concurrent;
using DynamicIsland.Core.Interfaces;
using DynamicIsland.Core.Models;
using Microsoft.Extensions.Logging;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace DynamicIsland.Integrations;

/// <summary>
/// Privacy-conscious notification adapter supporting in-app notifications, grouping, deduplication,
/// and opt-in Windows UserNotificationListener integration where permitted by OS policy.
/// </summary>
public sealed class WindowsNotificationIntegration : INotificationAdapter
{
    private readonly IActivityEventBus _eventBus;
    private readonly ISettingsStore _settingsStore;
    private readonly ILogger<WindowsNotificationIntegration> _logger;
    private readonly ConcurrentDictionary<string, int> _groupCounts = new(StringComparer.OrdinalIgnoreCase);

    private UserNotificationListener? _listener;
    private Timer? _pollTimer;
    private readonly HashSet<uint> _seenNotificationIds = new();
    private bool _disposed;

    public string Name => "Windows Notifications Adapter";
    public bool HasOsPermission { get; private set; }

    public WindowsNotificationIntegration(
        IActivityEventBus eventBus,
        ISettingsStore settingsStore,
        ILogger<WindowsNotificationIntegration> logger)
    {
        _eventBus = eventBus;
        _settingsStore = settingsStore;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (_settingsStore.Current.Privacy.AllowWindowsNotificationListener)
        {
            await RequestOsPermissionAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        _pollTimer?.Dispose();
        _pollTimer = null;
        return Task.CompletedTask;
    }

    public async Task<bool> RequestOsPermissionAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            _listener = UserNotificationListener.Current;
            var status = await _listener.RequestAccessAsync().AsTask(cancellationToken).ConfigureAwait(false);
            HasOsPermission = status == UserNotificationListenerAccessStatus.Allowed;
            if (HasOsPermission && _pollTimer is null)
            {
                _pollTimer = new Timer(_ => _ = PollOsNotificationsAsync(), null, 1500, 2500);
            }
            return HasOsPermission;
        }
        catch (Exception ex)
        {
            HasOsPermission = false;
            _logger.LogInformation(ex, "Windows UserNotificationListener is unavailable for this package identity; falling back to app-scoped notifications.");
            return false;
        }
    }

    public void PublishAppNotification(
        string appName,
        string title,
        string body,
        string? groupKey = null,
        int priority = 85)
    {
        if (!_settingsStore.Current.Activities.EnableNotifications) return;

        var normalizedGroup = string.IsNullOrWhiteSpace(groupKey) ? appName : groupKey;
        int count = _groupCounts.AddOrUpdate(normalizedGroup, 1, (_, prev) => prev + 1);
        int durationSec = _settingsStore.Current.Behavior.NotificationDurationSeconds;

        var id = $"notif-{normalizedGroup.ToLowerInvariant().Replace(' ', '-')}-{Guid.NewGuid().ToString("N")[..6]}";
        var dedupKey = $"notif:{normalizedGroup}:{title}";

        var model = new ActivityModel
        {
            Id = id,
            Type = ActivityType.Notification,
            Title = count > 1 ? $"{title} ({count})" : title,
            Subtitle = string.IsNullOrWhiteSpace(body) ? appName : $"{appName} · {body}",
            IconKey = "notification",
            Glyph = "\uEA8F",
            Priority = priority,
            Status = ActivityStatus.Active,
            IsPersistent = false,
            IsExpandable = true,
            DeduplicationKey = dedupKey,
            ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(durationSec),
            ActivityData = new NotificationActivityData(
                AppId: appName,
                AppName: appName,
                Title: title,
                Body: body,
                GroupKey: normalizedGroup,
                GroupCount: count)
        };

        _eventBus.TryPublish(new ActivityEvent(ActivityEventKind.Upsert, model, id, Name));
    }

    public void Dismiss(string activityId)
    {
        _eventBus.TryPublish(new ActivityEvent(ActivityEventKind.Dismiss, null, activityId, Name));
    }

    private async Task PollOsNotificationsAsync()
    {
        if (_disposed || !HasOsPermission || _listener is null || !_settingsStore.Current.Privacy.AllowWindowsNotificationListener)
        {
            return;
        }

        try
        {
            var items = await _listener.GetNotificationsAsync(NotificationKinds.Toast).AsTask().ConfigureAwait(false);
            foreach (var notification in items)
            {
                lock (_seenNotificationIds)
                {
                    if (!_seenNotificationIds.Add(notification.Id)) continue;
                }

                var binding = notification.Notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric);
                var texts = binding?.GetTextElements().Select(t => t.Text).Where(t => !string.IsNullOrWhiteSpace(t)).ToArray();
                var appName = notification.AppInfo?.DisplayInfo.DisplayName ?? "Windows";
                var title = texts is { Length: > 0 } ? texts[0] : "Notification";
                var body = texts is { Length: > 1 } ? string.Join(" · ", texts.Skip(1)) : string.Empty;

                PublishAppNotification(appName, title, body, groupKey: appName, priority: 86);
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "OS notification polling skipped.");
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _pollTimer?.Dispose();
    }
}
