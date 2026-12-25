namespace DynamicIsland.Core.Models;

public abstract record ActivityData;

public sealed record MusicActivityData(
    string TrackTitle,
    string Artist,
    string Album,
    bool IsPlaying,
    TimeSpan Position,
    TimeSpan Duration,
    byte[]? ArtworkBytes,
    string? ArtworkHash,
    string? SourceAppId,
    bool CanPlayPause,
    bool CanNext,
    bool CanPrevious) : ActivityData;

public sealed record TimerActivityData(
    string TimerId,
    string Label,
    TimeSpan TotalDuration,
    TimeSpan Remaining,
    bool IsRunning,
    bool IsCompleted) : ActivityData;

public sealed record DownloadActivityData(
    string DownloadId,
    string FileName,
    long ReceivedBytes,
    long TotalBytes,
    double BytesPerSecond,
    TimeSpan? EstimatedRemaining,
    bool IsCompleted,
    bool IsFailed,
    string? ErrorMessage,
    string SourceName) : ActivityData;

public sealed record NotificationActivityData(
    string AppId,
    string AppName,
    string Title,
    string Body,
    string? GroupKey,
    int GroupCount) : ActivityData;

public sealed record BatteryActivityData(
    int Percentage,
    bool IsCharging,
    bool IsAcConnected,
    bool IsLowBattery,
    bool IsCriticalBattery,
    TimeSpan? EstimatedRemaining,
    bool HasBattery) : ActivityData;

public sealed record SystemActivityData(
    double CpuPercent,
    double MemoryPercent,
    ulong UsedMemoryMb,
    ulong TotalMemoryMb,
    double NetworkDownKbps,
    double NetworkUpKbps,
    bool IsNetworkConnected,
    double DiskActivePercent) : ActivityData;

public sealed record CustomActivityData(
    string PluginId,
    IReadOnlyDictionary<string, string> Metadata) : ActivityData;

public sealed class ActivityModel
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public required ActivityType Type { get; init; }
    public string Title { get; set; } = string.Empty;
    public string Subtitle { get; set; } = string.Empty;
    public string IconKey { get; set; } = "default";
    public string Glyph { get; set; } = "\uE946";
    public ActivityStatus Status { get; set; } = ActivityStatus.Created;
    public int Priority { get; set; } = 30;
    public double? Progress { get; set; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ExpiresAt { get; set; }
    public bool IsExpandable { get; set; } = true;
    public bool IsPersistent { get; set; }
    public string? DeduplicationKey { get; set; }
    public ActivityData? ActivityData { get; set; }

    public ActivityModel Clone() => new()
    {
        Id = Id,
        Type = Type,
        Title = Title,
        Subtitle = Subtitle,
        IconKey = IconKey,
        Glyph = Glyph,
        Status = Status,
        Priority = Priority,
        Progress = Progress,
        CreatedAt = CreatedAt,
        UpdatedAt = UpdatedAt,
        ExpiresAt = ExpiresAt,
        IsExpandable = IsExpandable,
        IsPersistent = IsPersistent,
        DeduplicationKey = DeduplicationKey,
        ActivityData = ActivityData
    };
}

public sealed record ActivityEvent(
    ActivityEventKind Kind,
    ActivityModel? Activity,
    string? TargetActivityId = null,
    string? Source = null)
{
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.UtcNow;
}

public enum ActivityEventKind
{
    Upsert,
    Complete,
    Suspend,
    Restore,
    Dismiss,
    Remove,
    ExpireSweep
}

public sealed class ActivityChangedEventArgs(
    ActivityModel? primary,
    IReadOnlyList<ActivityModel> all,
    ActivityModel? temporaryNotification = null) : EventArgs
{
    public ActivityModel? Primary { get; } = primary;
    public IReadOnlyList<ActivityModel> All { get; } = all;
    public ActivityModel? TemporaryNotification { get; } = temporaryNotification;
}

public sealed record ActivityHistoryEntry(
    long RowId,
    string ActivityId,
    ActivityType Type,
    string Title,
    string Subtitle,
    ActivityStatus Status,
    DateTimeOffset RecordedAt);
