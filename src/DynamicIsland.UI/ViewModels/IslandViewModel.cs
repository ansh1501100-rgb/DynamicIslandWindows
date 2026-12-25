using System.Collections.ObjectModel;
using System.Runtime.InteropServices.WindowsRuntime;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DynamicIsland.Core.Design;
using DynamicIsland.Core.Interfaces;
using DynamicIsland.Core.Models;
using DynamicIsland.Plugins;
using DynamicIsland.UI.Converters;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Streams;

namespace DynamicIsland.UI.ViewModels;

public sealed partial class SecondaryActivityBadge : ObservableObject
{
    public string Id { get; init; } = string.Empty;
    public string Glyph { get; init; } = "\uE946";
    public string Tooltip { get; init; } = string.Empty;
    public ActivityType Type { get; init; }
}

/// <summary>
/// Presentation-layer ViewModel bridging PresentationStateMachine snapshots to WinUI controls.
/// </summary>
public sealed partial class IslandViewModel : ObservableObject, IDisposable
{
    private readonly IPresentationController _presentationController;
    private readonly IMediaController _mediaController;
    private readonly ITimerService _timerService;
    private readonly IDownloadService _downloadService;
    private readonly INotificationAdapter _notificationAdapter;
    private readonly PluginHost _pluginHost;
    private readonly ISettingsStore _settingsStore;
    private readonly DispatcherQueue _dispatcher;

    private string? _lastArtworkHash;
    private bool _disposed;

    [ObservableProperty] private PresentationState _presentation = PresentationState.Compact;
    [ObservableProperty] private PresentationState _stablePresentation = PresentationState.Compact;
    [ObservableProperty] private WindowVisualState _windowState = WindowVisualState.VisiblePassive;
    [ObservableProperty] private string _primaryId = string.Empty;
    [ObservableProperty] private ActivityType _primaryType = ActivityType.System;
    [ObservableProperty] private string _primaryTitle = "Dynamic Island";
    [ObservableProperty] private string _primarySubtitle = "Ready on Windows";
    [ObservableProperty] private string _primaryGlyph = "\uE946";
    [ObservableProperty] private double _progressValue;
    [ObservableProperty] private bool _hasProgress;
    [ObservableProperty] private bool _isMusicActive;
    [ObservableProperty] private bool _isMusicPlaying;
    [ObservableProperty] private bool _isTimerActive;
    [ObservableProperty] private bool _isTimerRunning;
    [ObservableProperty] private bool _isDownloadActive;
    [ObservableProperty] private bool _isBatteryActive;
    [ObservableProperty] private bool _isSystemActive;
    [ObservableProperty] private bool _isNotificationVisible;
    [ObservableProperty] private bool _isCustomPluginActive;
    [ObservableProperty] private string _musicPositionText = "00:00";
    [ObservableProperty] private string _musicDurationText = "00:00";
    [ObservableProperty] private string _downloadSpeedText = string.Empty;
    [ObservableProperty] private string _downloadEtaText = string.Empty;
    [ObservableProperty] private string _systemCpuText = "0%";
    [ObservableProperty] private string _systemRamText = "0%";
    [ObservableProperty] private string _systemNetText = "0 KB/s";
    [ObservableProperty] private string _notificationTitle = string.Empty;
    [ObservableProperty] private string _notificationBody = string.Empty;
    [ObservableProperty] private string _notificationGlyph = "\uEA8F";
    [ObservableProperty] private BitmapImage? _artworkImage;
    [ObservableProperty] private bool _hasArtwork;
    [ObservableProperty] private string _accentColorHex = DesignTokens.Colors.DefaultAccentHex;
    [ObservableProperty] private double _capsuleOpacity = 0.96;
    [ObservableProperty] private Brush _capsuleBackgroundBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 6, 6, 8));
    [ObservableProperty] private Brush _capsuleBorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(36, 255, 255, 255));
    [ObservableProperty] private Brush _primaryTextBrush = new SolidColorBrush(Colors.White);
    [ObservableProperty] private Brush _secondaryTextBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 176, 179, 188));
    [ObservableProperty] private double _specularHighlightOpacity;

    public ObservableCollection<SecondaryActivityBadge> SecondaryBadges { get; } = new();

    public event EventHandler<IslandStateSnapshot>? SnapshotApplied;

    public IslandViewModel(
        IPresentationController presentationController,
        IMediaController mediaController,
        ITimerService timerService,
        IDownloadService downloadService,
        INotificationAdapter notificationAdapter,
        PluginHost pluginHost,
        ISettingsStore settingsStore)
    {
        _presentationController = presentationController;
        _mediaController = mediaController;
        _timerService = timerService;
        _downloadService = downloadService;
        _notificationAdapter = notificationAdapter;
        _pluginHost = pluginHost;
        _settingsStore = settingsStore;
        _dispatcher = DispatcherQueue.GetForCurrentThread();

        _presentationController.StateChanged += OnStateChanged;
        _settingsStore.SettingsChanged += OnSettingsChanged;

        ApplySnapshot(_presentationController.CurrentState);
    }

    private void OnSettingsChanged(object? sender, AppSettings settings)
    {
        _dispatcher.TryEnqueue(() => ApplyTheme(settings));
    }

    private void ApplyTheme(AppSettings settings)
    {
        var palette = DesignTokens.ResolveThemePalette(settings.Appearance.Theme, settings.Appearance.AccentColorHex);
        AccentColorHex = palette.AccentHex;
        CapsuleOpacity = settings.Appearance.Opacity;
        SpecularHighlightOpacity = palette.SpecularHighlightOpacity;

        if (HexToBrushConverter.TryParseHex(palette.BackgroundTopHex, out var topCol) &&
            HexToBrushConverter.TryParseHex(palette.BackgroundBottomHex, out var botCol))
        {
            if (topCol == botCol)
            {
                CapsuleBackgroundBrush = new SolidColorBrush(topCol);
            }
            else
            {
                var grad = new LinearGradientBrush
                {
                    StartPoint = new Windows.Foundation.Point(0, 0),
                    EndPoint = new Windows.Foundation.Point(0, 1)
                };
                grad.GradientStops.Add(new GradientStop { Color = topCol, Offset = 0 });
                grad.GradientStops.Add(new GradientStop { Color = botCol, Offset = 1 });
                CapsuleBackgroundBrush = grad;
            }
        }

        if (HexToBrushConverter.TryParseHex(palette.BorderHex, out var borderCol))
        {
            CapsuleBorderBrush = new SolidColorBrush(borderCol);
        }
        if (HexToBrushConverter.TryParseHex(palette.PrimaryTextHex, out var primaryCol))
        {
            PrimaryTextBrush = new SolidColorBrush(primaryCol);
        }
        if (HexToBrushConverter.TryParseHex(palette.SecondaryTextHex, out var secCol))
        {
            SecondaryTextBrush = new SolidColorBrush(secCol);
        }
    }

    private void OnStateChanged(object? sender, IslandStateSnapshot snapshot)
    {
        _dispatcher.TryEnqueue(() => ApplySnapshot(snapshot));
    }

    private void ApplySnapshot(IslandStateSnapshot snapshot)
    {
        if (_disposed) return;

        Presentation = snapshot.Presentation;
        StablePresentation = snapshot.StableTargetPresentation;
        WindowState = snapshot.WindowState;
        ApplyTheme(_settingsStore.Current);

        IsNotificationVisible = snapshot.StableTargetPresentation == PresentationState.TemporaryNotification &&
                                snapshot.TemporaryNotification is not null;

        if (snapshot.TemporaryNotification is not null)
        {
            NotificationTitle = snapshot.TemporaryNotification.Title;
            NotificationBody = snapshot.TemporaryNotification.Subtitle;
            NotificationGlyph = snapshot.TemporaryNotification.Glyph;
        }

        var primary = snapshot.PrimaryActivity;
        ResetActivityFlags();

        if (primary is null)
        {
            PrimaryId = string.Empty;
            PrimaryType = ActivityType.System;
            PrimaryTitle = "Dynamic Island";
            PrimarySubtitle = "No active media or timers";
            PrimaryGlyph = "\uE946";
            HasProgress = false;
            ProgressValue = 0;
            ClearArtwork();
        }
        else
        {
            PrimaryId = primary.Id;
            PrimaryType = primary.Type;
            PrimaryTitle = primary.Title;
            PrimarySubtitle = primary.Subtitle;
            PrimaryGlyph = primary.Glyph;
            HasProgress = primary.Progress.HasValue;
            ProgressValue = primary.Progress ?? 0;

            switch (primary.ActivityData)
            {
                case MusicActivityData music:
                    IsMusicActive = true;
                    IsMusicPlaying = music.IsPlaying;
                    MusicPositionText = FormatShortTime(music.Position);
                    MusicDurationText = FormatShortTime(music.Duration);
                    UpdateArtworkAsync(music.ArtworkBytes, music.ArtworkHash);
                    break;

                case TimerActivityData timer:
                    IsTimerActive = true;
                    IsTimerRunning = timer.IsRunning;
                    ClearArtwork();
                    break;

                case DownloadActivityData download:
                    IsDownloadActive = true;
                    DownloadSpeedText = download.BytesPerSecond > 0
                        ? $"{download.BytesPerSecond / (1024.0 * 1024):0.##} MB/s"
                        : (download.IsCompleted ? "Done" : "Starting");
                    DownloadEtaText = download.EstimatedRemaining.HasValue
                        ? $"ETA {FormatShortTime(download.EstimatedRemaining.Value)}"
                        : string.Empty;
                    ClearArtwork();
                    break;

                case BatteryActivityData:
                    IsBatteryActive = true;
                    ClearArtwork();
                    break;

                case SystemActivityData sys:
                    IsSystemActive = true;
                    SystemCpuText = $"{sys.CpuPercent:0}%";
                    SystemRamText = $"{sys.MemoryPercent:0}% ({sys.UsedMemoryMb:N0} MB)";
                    SystemNetText = $"↓{sys.NetworkDownKbps:0} ↑{sys.NetworkUpKbps:0} KB/s";
                    ClearArtwork();
                    break;

                case CustomActivityData:
                    IsCustomPluginActive = true;
                    ClearArtwork();
                    break;

                default:
                    ClearArtwork();
                    break;
            }
        }

        SyncSecondaryBadges(snapshot.SecondaryActivities);
        SnapshotApplied?.Invoke(this, snapshot);
    }

    private void SyncSecondaryBadges(IReadOnlyList<ActivityModel> items)
    {
        if (SecondaryBadges.Count == items.Count &&
            SecondaryBadges.Zip(items).All(pair => pair.First.Id == pair.Second.Id && pair.First.Glyph == pair.Second.Glyph))
        {
            return;
        }

        SecondaryBadges.Clear();
        foreach (var item in items)
        {
            SecondaryBadges.Add(new SecondaryActivityBadge
            {
                Id = item.Id,
                Glyph = item.Glyph,
                Tooltip = item.Title,
                Type = item.Type
            });
        }
    }

    private async void UpdateArtworkAsync(byte[]? bytes, string? hash)
    {
        if (bytes is null || bytes.Length == 0)
        {
            ClearArtwork();
            return;
        }

        if (string.Equals(_lastArtworkHash, hash, StringComparison.Ordinal))
        {
            return;
        }

        _lastArtworkHash = hash;
        try
        {
            using var stream = new InMemoryRandomAccessStream();
            await stream.WriteAsync(bytes.AsBuffer());
            stream.Seek(0);
            var bitmap = new BitmapImage();
            await bitmap.SetSourceAsync(stream);
            ArtworkImage = bitmap;
            HasArtwork = true;
        }
        catch
        {
            ClearArtwork();
        }
    }

    private void ClearArtwork()
    {
        _lastArtworkHash = null;
        ArtworkImage = null;
        HasArtwork = false;
    }

    private void ResetActivityFlags()
    {
        IsMusicActive = false;
        IsMusicPlaying = false;
        IsTimerActive = false;
        IsTimerRunning = false;
        IsDownloadActive = false;
        IsBatteryActive = false;
        IsSystemActive = false;
        IsCustomPluginActive = false;
    }

    [RelayCommand]
    private Task PlayPauseAsync() => _mediaController.PlayPauseAsync();

    [RelayCommand]
    private Task NextTrackAsync() => _mediaController.NextTrackAsync();

    [RelayCommand]
    private Task PreviousTrackAsync() => _mediaController.PreviousTrackAsync();

    [RelayCommand]
    private void ToggleTimerPause()
    {
        if (string.IsNullOrEmpty(PrimaryId)) return;
        if (IsTimerRunning) _timerService.Pause(PrimaryId);
        else _timerService.Resume(PrimaryId);
    }

    [RelayCommand]
    private void ResetTimer()
    {
        if (!string.IsNullOrEmpty(PrimaryId)) _timerService.Reset(PrimaryId);
    }

    [RelayCommand]
    private void CancelTimer()
    {
        if (!string.IsNullOrEmpty(PrimaryId)) _timerService.Cancel(PrimaryId);
    }

    [RelayCommand]
    private void CancelDownload()
    {
        if (!string.IsNullOrEmpty(PrimaryId))
        {
            var rawId = PrimaryId.StartsWith("download-", StringComparison.Ordinal)
                ? PrimaryId["download-".Length..]
                : PrimaryId;
            _downloadService.Cancel(rawId);
        }
    }

    [RelayCommand]
    private void DismissNotification() => _presentationController.DismissCurrentNotification();

    [RelayCommand]
    private void SelectSecondary(string? activityId)
    {
        if (!string.IsNullOrWhiteSpace(activityId))
        {
            _presentationController.SelectActivity(activityId);
        }
    }

    [RelayCommand]
    private void ToggleExpand() => _presentationController.ToggleExpand();

    [RelayCommand]
    private void Collapse() => _presentationController.Collapse();

    [RelayCommand]
    private Task ToggleFocusPluginAsync() => _pluginHost.InvokeActionAsync("builtin.focus-session", "toggle");

    private static string FormatShortTime(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        return t.TotalHours >= 1
            ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}"
            : $"{t.Minutes:00}:{t.Seconds:00}";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _presentationController.StateChanged -= OnStateChanged;
        _settingsStore.SettingsChanged -= OnSettingsChanged;
    }
}
