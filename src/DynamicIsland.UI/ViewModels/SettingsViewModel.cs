using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DynamicIsland.Core.Interfaces;
using DynamicIsland.Core.Models;
using DynamicIsland.Plugins;

namespace DynamicIsland.UI.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly ISettingsStore _settingsStore;
    private readonly IActivityHistoryStore _historyStore;
    private readonly IDisplayMonitorService _displayMonitor;
    private readonly IStartupRegistrationService _startupService;
    private readonly IDemoModeService _demoModeService;
    private readonly ITimerService _timerService;
    private readonly INotificationAdapter _notificationAdapter;
    private readonly PluginHost _pluginHost;

    private AppSettings _draft;

    [ObservableProperty] private bool _launchAtStartup;
    [ObservableProperty] private bool _overlayEnabled;
    [ObservableProperty] private bool _alwaysOnTop;
    [ObservableProperty] private int _positionPresetIndex;
    [ObservableProperty] private int _selectedDisplayIndex;

    [ObservableProperty] private double _compactWidth;
    [ObservableProperty] private double _compactHeight;
    [ObservableProperty] private double _expandedWidth;
    [ObservableProperty] private double _expandedHeight;
    [ObservableProperty] private double _capsuleOpacity;
    [ObservableProperty] private string _accentColorHex = "#FF4F9CFF";
    [ObservableProperty] private double _fontScale;
    [ObservableProperty] private double _expandedCornerRadius;
    [ObservableProperty] private int _themeIndex;

    [ObservableProperty] private bool _animationsEnabled;
    [ObservableProperty] private double _animationSpeed;
    [ObservableProperty] private double _springIntensity;
    [ObservableProperty] private int _transitionStyleIndex;
    [ObservableProperty] private bool _reducedMotion;

    [ObservableProperty] private bool _enableMusic;
    [ObservableProperty] private bool _enableNotifications;
    [ObservableProperty] private bool _enableTimers;
    [ObservableProperty] private bool _enableDownloads;
    [ObservableProperty] private bool _enableBattery;
    [ObservableProperty] private bool _enableSystemMonitoring;
    [ObservableProperty] private bool _showSystemWhenIdle;

    [ObservableProperty] private bool _autoCollapse;
    [ObservableProperty] private int _autoCollapseSeconds;
    [ObservableProperty] private int _notificationDurationSeconds;
    [ObservableProperty] private bool _expandOnHover;
    [ObservableProperty] private bool _holdToExpand;
    [ObservableProperty] private bool _allowDragPositioning;
    [ObservableProperty] private bool _hideWhenIdle;

    [ObservableProperty] private bool _allowWindowsNotificationListener;
    [ObservableProperty] private int _retentionDays;
    [ObservableProperty] private bool _persistHistory;

    [ObservableProperty] private bool _isDemoModeRunning;
    [ObservableProperty] private string _statusBanner = string.Empty;

    public ObservableCollection<DisplayBounds> Displays { get; } = new();
    public ObservableCollection<ActivityHistoryEntry> HistoryEntries { get; } = new();
    public ObservableCollection<IIslandActivity> Plugins { get; } = new();

    public SettingsViewModel(
        ISettingsStore settingsStore,
        IActivityHistoryStore historyStore,
        IDisplayMonitorService displayMonitor,
        IStartupRegistrationService startupService,
        IDemoModeService demoModeService,
        ITimerService timerService,
        INotificationAdapter notificationAdapter,
        PluginHost pluginHost)
    {
        _settingsStore = settingsStore;
        _historyStore = historyStore;
        _displayMonitor = displayMonitor;
        _startupService = startupService;
        _demoModeService = demoModeService;
        _timerService = timerService;
        _notificationAdapter = notificationAdapter;
        _pluginHost = pluginHost;
        _draft = _settingsStore.Current.Clone();

        LoadFromSettings(_draft);
    }

    public async Task InitializeAsync()
    {
        RefreshDisplays();
        RefreshPlugins();
        await RefreshHistoryAsync();
    }

    public void RefreshDisplays()
    {
        Displays.Clear();
        var all = _displayMonitor.GetDisplays();
        foreach (var d in all) Displays.Add(d);

        int idx = 0;
        if (!string.IsNullOrWhiteSpace(_draft.General.SelectedDisplayDeviceId))
        {
            for (int i = 0; i < Displays.Count; i++)
            {
                if (string.Equals(Displays[i].DeviceId, _draft.General.SelectedDisplayDeviceId, StringComparison.OrdinalIgnoreCase))
                {
                    idx = i;
                    break;
                }
            }
        }
        SelectedDisplayIndex = idx;
    }

    private void RefreshPlugins()
    {
        Plugins.Clear();
        foreach (var p in _pluginHost.RegisteredPlugins) Plugins.Add(p);
    }

    private void LoadFromSettings(AppSettings s)
    {
        LaunchAtStartup = s.General.LaunchAtStartup;
        OverlayEnabled = s.General.OverlayEnabled;
        AlwaysOnTop = s.General.AlwaysOnTop;
        PositionPresetIndex = (int)s.General.PositionPreset;

        CompactWidth = s.Appearance.CompactWidth;
        CompactHeight = s.Appearance.CompactHeight;
        ExpandedWidth = s.Appearance.ExpandedWidth;
        ExpandedHeight = s.Appearance.ExpandedHeight;
        CapsuleOpacity = s.Appearance.Opacity;
        AccentColorHex = s.Appearance.AccentColorHex;
        FontScale = s.Appearance.FontScale;
        ExpandedCornerRadius = s.Appearance.ExpandedCornerRadius;
        ThemeIndex = (int)s.Appearance.Theme;

        AnimationsEnabled = s.Animations.Enabled;
        AnimationSpeed = s.Animations.SpeedMultiplier;
        SpringIntensity = s.Animations.SpringIntensity;
        TransitionStyleIndex = (int)s.Animations.TransitionStyle;
        ReducedMotion = s.Animations.ReducedMotion;

        EnableMusic = s.Activities.EnableMusic;
        EnableNotifications = s.Activities.EnableNotifications;
        EnableTimers = s.Activities.EnableTimers;
        EnableDownloads = s.Activities.EnableDownloads;
        EnableBattery = s.Activities.EnableBattery;
        EnableSystemMonitoring = s.Activities.EnableSystemMonitoring;
        ShowSystemWhenIdle = s.Activities.ShowSystemInCompactWhenIdle;

        AutoCollapse = s.Behavior.AutoCollapse;
        AutoCollapseSeconds = s.Behavior.AutoCollapseDelaySeconds;
        NotificationDurationSeconds = s.Behavior.NotificationDurationSeconds;
        ExpandOnHover = s.Behavior.ExpandOnHover;
        HoldToExpand = s.Behavior.HoldToExpand;
        AllowDragPositioning = s.Behavior.AllowDragPositioning;
        HideWhenIdle = s.Behavior.HideWhenIdle;

        AllowWindowsNotificationListener = s.Privacy.AllowWindowsNotificationListener;
        RetentionDays = s.Privacy.RetentionDays;
        PersistHistory = s.Privacy.PersistHistory;
        IsDemoModeRunning = _demoModeService.IsRunning;
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        _draft.General.LaunchAtStartup = LaunchAtStartup;
        _draft.General.OverlayEnabled = OverlayEnabled;
        _draft.General.AlwaysOnTop = AlwaysOnTop;
        _draft.General.PositionPreset = (IslandPositionPreset)Math.Clamp(PositionPresetIndex, 0, 3);
        if (SelectedDisplayIndex >= 0 && SelectedDisplayIndex < Displays.Count)
        {
            _draft.General.SelectedDisplayDeviceId = Displays[SelectedDisplayIndex].DeviceId;
        }

        _draft.Appearance.CompactWidth = CompactWidth;
        _draft.Appearance.CompactHeight = CompactHeight;
        _draft.Appearance.ExpandedWidth = ExpandedWidth;
        _draft.Appearance.ExpandedHeight = ExpandedHeight;
        _draft.Appearance.Opacity = CapsuleOpacity;
        _draft.Appearance.AccentColorHex = AccentColorHex;
        _draft.Appearance.FontScale = FontScale;
        _draft.Appearance.ExpandedCornerRadius = ExpandedCornerRadius;
        _draft.Appearance.Theme = (ThemeMode)Math.Clamp(ThemeIndex, 0, Enum.GetValues<ThemeMode>().Length - 1);

        _draft.Animations.Enabled = AnimationsEnabled;
        _draft.Animations.SpeedMultiplier = AnimationSpeed;
        _draft.Animations.SpringIntensity = SpringIntensity;
        _draft.Animations.TransitionStyle = (TransitionStyle)Math.Clamp(TransitionStyleIndex, 0, 2);
        _draft.Animations.ReducedMotion = ReducedMotion;

        _draft.Activities.EnableMusic = EnableMusic;
        _draft.Activities.EnableNotifications = EnableNotifications;
        _draft.Activities.EnableTimers = EnableTimers;
        _draft.Activities.EnableDownloads = EnableDownloads;
        _draft.Activities.EnableBattery = EnableBattery;
        _draft.Activities.EnableSystemMonitoring = EnableSystemMonitoring;
        _draft.Activities.ShowSystemInCompactWhenIdle = ShowSystemWhenIdle;

        _draft.Behavior.AutoCollapse = AutoCollapse;
        _draft.Behavior.AutoCollapseDelaySeconds = AutoCollapseSeconds;
        _draft.Behavior.NotificationDurationSeconds = NotificationDurationSeconds;
        _draft.Behavior.ExpandOnHover = ExpandOnHover;
        _draft.Behavior.HoldToExpand = HoldToExpand;
        _draft.Behavior.AllowDragPositioning = AllowDragPositioning;
        _draft.Behavior.HideWhenIdle = HideWhenIdle;

        _draft.Privacy.AllowWindowsNotificationListener = AllowWindowsNotificationListener;
        _draft.Privacy.RetentionDays = RetentionDays;
        _draft.Privacy.PersistHistory = PersistHistory;

        try
        {
            var exePath = Environment.ProcessPath ?? string.Empty;
            if (!string.IsNullOrEmpty(exePath))
            {
                _startupService.SetEnabled(LaunchAtStartup, exePath);
            }
        }
        catch (Exception ex)
        {
            StatusBanner = $"Saved settings, but startup registration failed: {ex.Message}";
        }

        await _settingsStore.SaveAsync(_draft);

        if (AllowWindowsNotificationListener && !_notificationAdapter.HasOsPermission)
        {
            await _notificationAdapter.RequestOsPermissionAsync();
        }

        StatusBanner = $"Settings saved at {DateTime.Now:HH:mm:ss}";
    }

    [RelayCommand]
    private async Task ResetDefaultsAsync()
    {
        await _settingsStore.ResetToDefaultsAsync();
        _draft = _settingsStore.Current.Clone();
        LoadFromSettings(_draft);
        StatusBanner = "Restored default settings.";
    }

    [RelayCommand]
    private async Task RefreshHistoryAsync()
    {
        var entries = await _historyStore.GetRecentAsync(50);
        HistoryEntries.Clear();
        foreach (var entry in entries) HistoryEntries.Add(entry);
    }

    [RelayCommand]
    private async Task ClearHistoryAsync()
    {
        await _historyStore.ClearAllAsync();
        HistoryEntries.Clear();
        StatusBanner = "Cleared local activity history.";
    }

    [RelayCommand]
    private void ToggleDemoMode()
    {
        if (_demoModeService.IsRunning) _demoModeService.Stop();
        else _demoModeService.Start();
        IsDemoModeRunning = _demoModeService.IsRunning;
        StatusBanner = IsDemoModeRunning ? "Demo Mode active — simulated activities running." : "Demo Mode stopped.";
    }

    [RelayCommand]
    private void StartQuickTimer()
    {
        _timerService.Start(TimeSpan.FromMinutes(1), "Quick 1m Timer");
        StatusBanner = "Started 1 minute focus timer.";
    }

    [RelayCommand]
    private void TriggerSampleNotification()
    {
        _demoModeService.TriggerSampleNotification();
        StatusBanner = "Triggered sample notification banner.";
    }

    [RelayCommand]
    private void StartSampleDownload()
    {
        _demoModeService.StartSampleDownload();
        StatusBanner = "Started sample download activity.";
    }
}
