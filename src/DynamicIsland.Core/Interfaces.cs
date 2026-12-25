using DynamicIsland.Core.Models;

namespace DynamicIsland.Core.Interfaces;

public interface IActivityEventBus
{
    ValueTask PublishAsync(ActivityEvent activityEvent, CancellationToken cancellationToken = default);
    bool TryPublish(ActivityEvent activityEvent);
    IAsyncEnumerable<ActivityEvent> ReadAllAsync(CancellationToken cancellationToken);
}

public interface IActivityManager
{
    event EventHandler<ActivityChangedEventArgs>? Changed;
    IReadOnlyList<ActivityModel> GetAll();
    ActivityModel? GetById(string id);
    void Upsert(ActivityModel activity);
    void Complete(string id);
    void Suspend(string id);
    void Restore(string id);
    void Dismiss(string id);
    void Remove(string id);
    void SweepExpired(DateTimeOffset now);
}

public interface IPriorityScheduler
{
    ActivityModel? SelectPrimary(
        IReadOnlyList<ActivityModel> activities,
        string? pinnedActivityId,
        AppSettings settings);

    IReadOnlyList<ActivityModel> SelectSecondary(
        IReadOnlyList<ActivityModel> activities,
        ActivityModel? primary,
        int maxCount = 3);

    ActivityModel? SelectTemporaryNotification(
        IReadOnlyList<ActivityModel> activities,
        PresentationState currentPresentation);
}

public interface IPresentationController
{
    event EventHandler<IslandStateSnapshot>? StateChanged;
    IslandStateSnapshot CurrentState { get; }
    void RefreshFromActivities();
    void ToggleExpand();
    void Expand(string? activityId = null, bool viaHold = false);
    void Collapse();
    void SetHover(bool isHovered);
    void SetPressed(bool isPressed);
    void SetKeyboardFocus(bool hasFocus);
    void SelectActivity(string activityId);
    void DismissCurrentNotification();
    void UpdateGeometryTarget(DisplayBounds displayBounds);
    void BeginTransition();
    void CompleteTransition();
}

public interface IPlatformIntegration : IDisposable
{
    string Name { get; }
    Task StartAsync(CancellationToken cancellationToken = default);
    Task StopAsync(CancellationToken cancellationToken = default);
}

public interface IMediaController : IPlatformIntegration
{
    Task PlayPauseAsync(CancellationToken cancellationToken = default);
    Task NextTrackAsync(CancellationToken cancellationToken = default);
    Task PreviousTrackAsync(CancellationToken cancellationToken = default);
}

public interface ITimerService : IDisposable
{
    string Start(TimeSpan duration, string label = "Focus Timer");
    bool Pause(string id);
    bool Resume(string id);
    bool Reset(string id);
    bool Cancel(string id);
    IReadOnlyList<TimerActivityData> GetTimers();
}

public interface IDownloadService : IDisposable
{
    Task<string> StartHttpDownloadAsync(Uri url, string destinationDirectory, string? displayName = null, CancellationToken cancellationToken = default);
    void ReportExternalProgress(string id, string fileName, long receivedBytes, long totalBytes, double bytesPerSecond = 0, string sourceName = "Integration");
    void ReportFailure(string id, string fileName, string errorMessage, string sourceName = "Integration");
    void Cancel(string id);
    void Remove(string id);
}

public interface INotificationAdapter : IPlatformIntegration
{
    bool HasOsPermission { get; }
    Task<bool> RequestOsPermissionAsync(CancellationToken cancellationToken = default);
    void PublishAppNotification(string appName, string title, string body, string? groupKey = null, int priority = 85);
    void Dismiss(string activityId);
}

public interface IBatteryProvider : IPlatformIntegration
{
    BatteryActivityData LatestSnapshot { get; }
    void RefreshNow();
}

public interface ISystemMonitorProvider : IPlatformIntegration
{
    SystemActivityData LatestSnapshot { get; }
    void RefreshNow();
}

public interface ISettingsStore
{
    event EventHandler<AppSettings>? SettingsChanged;
    AppSettings Current { get; }
    Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default);
    Task ResetToDefaultsAsync(CancellationToken cancellationToken = default);
}

public interface IActivityHistoryStore : IDisposable
{
    Task InitializeAsync(CancellationToken cancellationToken = default);
    Task RecordAsync(ActivityModel activity, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ActivityHistoryEntry>> GetRecentAsync(int limit = 100, CancellationToken cancellationToken = default);
    Task PurgeExpiredAsync(int retentionDays, CancellationToken cancellationToken = default);
    Task ClearAllAsync(CancellationToken cancellationToken = default);
}

public sealed record DisplayBounds(
    string DeviceId,
    string FriendlyName,
    bool IsPrimary,
    int PixelX,
    int PixelY,
    int PixelWidth,
    int PixelHeight,
    int WorkAreaX,
    int WorkAreaY,
    int WorkAreaWidth,
    int WorkAreaHeight,
    uint Dpi);

public interface IDisplayMonitorService
{
    IReadOnlyList<DisplayBounds> GetDisplays();
    DisplayBounds GetTargetDisplay(string? preferredDeviceId);
    CapsuleGeometry ComputeGeometry(
        PresentationState presentation,
        DisplayBounds display,
        AppSettings settings,
        int secondaryCount);
}

public interface IStartupRegistrationService
{
    bool IsRegistered();
    void SetEnabled(bool enabled, string executablePath);
}

public interface IDemoModeService : IDisposable
{
    bool IsRunning { get; }
    void Start();
    void Stop();
    void TriggerSampleNotification();
    void StartSampleDownload();
}
