using System.Runtime.InteropServices;
using DynamicIsland.Core.Interfaces;
using DynamicIsland.Core.Models;
using Microsoft.Extensions.Logging;

namespace DynamicIsland.Integrations;

/// <summary>
/// Polls Windows power status safely and handles desktop machines without batteries.
/// </summary>
public sealed class PowerBatteryIntegration : IBatteryProvider
{
    private const string ActivityId = "battery-power-status";

    private readonly IActivityEventBus _eventBus;
    private readonly ISettingsStore _settingsStore;
    private readonly ILogger<PowerBatteryIntegration> _logger;
    private Timer? _timer;
    private bool _lastCharging;
    private bool _hasLastSample;
    private bool _disposed;

    public string Name => "Windows Power & Battery";

    public BatteryActivityData LatestSnapshot { get; private set; } = new(100, false, true, false, false, null, false);

    public PowerBatteryIntegration(
        IActivityEventBus eventBus,
        ISettingsStore settingsStore,
        ILogger<PowerBatteryIntegration> logger)
    {
        _eventBus = eventBus;
        _settingsStore = settingsStore;
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        RefreshNow();
        int interval = _settingsStore.Current.Activities.BatteryPollIntervalMs;
        _timer = new Timer(_ => RefreshNow(), null, interval, interval);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        _timer?.Dispose();
        _timer = null;
        _eventBus.TryPublish(new ActivityEvent(ActivityEventKind.Remove, null, ActivityId, Name));
        return Task.CompletedTask;
    }

    public void RefreshNow()
    {
        if (_disposed || !_settingsStore.Current.Activities.EnableBattery) return;

        try
        {
            if (!GetSystemPowerStatus(out var status))
            {
                return;
            }

            bool noBattery = status.BatteryLifePercent == 255 || (status.BatteryFlag & 128) != 0;
            if (noBattery)
            {
                LatestSnapshot = new BatteryActivityData(100, false, status.ACLineStatus == 1, false, false, null, false);
                return;
            }

            int percent = Math.Clamp((int)status.BatteryLifePercent, 0, 100);
            bool isCharging = (status.BatteryFlag & 8) != 0 || status.ACLineStatus == 1;
            bool isAcConnected = status.ACLineStatus == 1;
            int lowThreshold = _settingsStore.Current.Activities.LowBatteryWarningThreshold;
            bool isLow = !isCharging && percent <= lowThreshold;
            bool isCritical = !isCharging && percent <= 10;
            TimeSpan? remaining = status.BatteryLifeTime != 0xFFFFFFFF && status.BatteryLifeTime > 0
                ? TimeSpan.FromSeconds(status.BatteryLifeTime)
                : null;

            LatestSnapshot = new BatteryActivityData(percent, isCharging, isAcConnected, isLow, isCritical, remaining, true);

            bool chargingChanged = _hasLastSample && _lastCharging != isCharging;
            _hasLastSample = true;
            _lastCharging = isCharging;

            var subtitle = isCharging
                ? (percent >= 100 ? "Fully charged" : "Charging")
                : (remaining.HasValue ? $"{(int)remaining.Value.TotalHours}h {remaining.Value.Minutes}m remaining" : "On battery");

            int priority = isCritical ? 90 : (isLow ? 82 : (chargingChanged ? 78 : 25));

            var model = new ActivityModel
            {
                Id = ActivityId,
                Type = ActivityType.Battery,
                Title = $"Battery {percent}%",
                Subtitle = subtitle,
                IconKey = isCharging ? "battery-charging" : (isLow ? "battery-low" : "battery"),
                Glyph = isCharging ? "\uEBAB" : "\uE83F",
                Progress = percent / 100.0,
                Priority = priority,
                Status = ActivityStatus.Active,
                IsPersistent = true,
                IsExpandable = true,
                ActivityData = LatestSnapshot
            };

            _eventBus.TryPublish(new ActivityEvent(ActivityEventKind.Upsert, model, ActivityId, Name));

            if (chargingChanged)
            {
                _eventBus.TryPublish(new ActivityEvent(
                    ActivityEventKind.Upsert,
                    new ActivityModel
                    {
                        Id = "notif-power-" + Guid.NewGuid().ToString("N")[..8],
                        Type = ActivityType.Notification,
                        Title = isCharging ? "Power Connected" : "On Battery Power",
                        Subtitle = $"{percent}% · {subtitle}",
                        IconKey = "battery",
                        Glyph = isCharging ? "\uEBAB" : "\uE83F",
                        Priority = 86,
                        Status = ActivityStatus.Active,
                        ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(4),
                        DeduplicationKey = "power-state-transition",
                        ActivityData = new NotificationActivityData("Windows.Power", "Power", isCharging ? "Charging" : "On Battery", $"{percent}%", "power", 1)
                    },
                    Source: Name));
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Battery status polling failed.");
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public uint BatteryLifeTime;
        public uint BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus lpSystemPowerStatus);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer?.Dispose();
    }
}
