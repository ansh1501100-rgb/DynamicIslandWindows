using DynamicIsland.Core.Design;

namespace DynamicIsland.Core.Models;

public sealed class AppSettings
{
    public GeneralSettings General { get; set; } = new();
    public AppearanceSettings Appearance { get; set; } = new();
    public AnimationSettings Animations { get; set; } = new();
    public ActivitySettings Activities { get; set; } = new();
    public BehaviorSettings Behavior { get; set; } = new();
    public PrivacySettings Privacy { get; set; } = new();

    public void Sanitize()
    {
        General.Sanitize();
        Appearance.Sanitize();
        Animations.Sanitize();
        Activities.Sanitize();
        Behavior.Sanitize();
        Privacy.Sanitize();
    }

    public AppSettings Clone()
    {
        var json = System.Text.Json.JsonSerializer.Serialize(this);
        return System.Text.Json.JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
    }
}

public sealed class GeneralSettings
{
    public bool LaunchAtStartup { get; set; } = false;
    public bool OverlayEnabled { get; set; } = true;
    public IslandPositionPreset PositionPreset { get; set; } = IslandPositionPreset.TopCenter;
    public bool AlwaysOnTop { get; set; } = true;
    public string? SelectedDisplayDeviceId { get; set; }
    public double CustomOffsetX { get; set; } = 0;
    public double CustomOffsetY { get; set; } = DesignTokens.Spacing.ScreenTopMargin;

    public void Sanitize()
    {
        CustomOffsetX = Math.Clamp(CustomOffsetX, -4000, 4000);
        CustomOffsetY = Math.Clamp(CustomOffsetY, 0, 2000);
    }
}

public sealed class AppearanceSettings
{
    public double CompactWidth { get; set; } = DesignTokens.Dimensions.CompactWidth;
    public double CompactHeight { get; set; } = DesignTokens.Dimensions.CompactHeight;
    public double ExpandedWidth { get; set; } = DesignTokens.Dimensions.ExpandedWidth;
    public double ExpandedHeight { get; set; } = DesignTokens.Dimensions.ExpandedHeight;
    public ThemeMode Theme { get; set; } = ThemeMode.ObsidianDark;
    public double Opacity { get; set; } = 0.96;
    public string AccentColorHex { get; set; } = DesignTokens.Colors.DefaultAccentHex;
    public double FontScale { get; set; } = 1.0;
    public double ExpandedCornerRadius { get; set; } = DesignTokens.Radii.ExpandedCornerRadius;

    public void Sanitize()
    {
        CompactWidth = Math.Clamp(CompactWidth, 170, 320);
        CompactHeight = Math.Clamp(CompactHeight, 40, 64);
        ExpandedWidth = Math.Clamp(ExpandedWidth, 330, 540);
        ExpandedHeight = Math.Clamp(ExpandedHeight, 120, 240);
        Opacity = Math.Clamp(Opacity, 0.55, 1.0);
        FontScale = Math.Clamp(FontScale, 0.85, 1.35);
        ExpandedCornerRadius = Math.Clamp(ExpandedCornerRadius, 16, 40);
        if (string.IsNullOrWhiteSpace(AccentColorHex) || !AccentColorHex.StartsWith('#'))
        {
            AccentColorHex = DesignTokens.Colors.DefaultAccentHex;
        }
    }
}

public sealed class AnimationSettings
{
    public bool Enabled { get; set; } = true;
    public double SpeedMultiplier { get; set; } = 1.0;
    public double SpringIntensity { get; set; } = 0.68;
    public TransitionStyle TransitionStyle { get; set; } = TransitionStyle.Spring;
    public bool ReducedMotion { get; set; } = false;
    public int ExpansionDurationMs { get; set; } = DesignTokens.Timings.ExpansionMs;
    public int CollapseDurationMs { get; set; } = DesignTokens.Timings.CollapseMs;
    public int ContentFadeDurationMs { get; set; } = DesignTokens.Timings.ContentFadeMs;
    public int IconTransitionDurationMs { get; set; } = DesignTokens.Timings.IconTransitionMs;
    public int NotificationEntranceDurationMs { get; set; } = DesignTokens.Timings.NotificationEntranceMs;

    public void Sanitize()
    {
        SpeedMultiplier = Math.Clamp(SpeedMultiplier, 0.4, 2.5);
        SpringIntensity = Math.Clamp(SpringIntensity, 0.1, 1.0);
        ExpansionDurationMs = Math.Clamp(ExpansionDurationMs, 100, 1000);
        CollapseDurationMs = Math.Clamp(CollapseDurationMs, 100, 1000);
        ContentFadeDurationMs = Math.Clamp(ContentFadeDurationMs, 60, 600);
        IconTransitionDurationMs = Math.Clamp(IconTransitionDurationMs, 60, 600);
        NotificationEntranceDurationMs = Math.Clamp(NotificationEntranceDurationMs, 100, 800);
    }
}

public sealed class ActivitySettings
{
    public bool EnableMusic { get; set; } = true;
    public bool EnableNotifications { get; set; } = true;
    public bool EnableTimers { get; set; } = true;
    public bool EnableDownloads { get; set; } = true;
    public bool EnableBattery { get; set; } = true;
    public bool EnableSystemMonitoring { get; set; } = true;
    public bool ShowSystemInCompactWhenIdle { get; set; } = false;
    public int SystemPollIntervalMs { get; set; } = 1500;
    public int BatteryPollIntervalMs { get; set; } = 15000;
    public int LowBatteryWarningThreshold { get; set; } = 20;

    public void Sanitize()
    {
        SystemPollIntervalMs = Math.Clamp(SystemPollIntervalMs, 500, 10000);
        BatteryPollIntervalMs = Math.Clamp(BatteryPollIntervalMs, 3000, 60000);
        LowBatteryWarningThreshold = Math.Clamp(LowBatteryWarningThreshold, 5, 40);
    }
}

public sealed class BehaviorSettings
{
    public bool AutoCollapse { get; set; } = true;
    public int AutoCollapseDelaySeconds { get; set; } = 8;
    public int NotificationDurationSeconds { get; set; } = 6;
    public bool ExpandOnHover { get; set; } = false;
    public bool HoldToExpand { get; set; } = true;
    public bool AllowDragPositioning { get; set; } = true;
    public bool HideWhenIdle { get; set; } = false;
    public Dictionary<ActivityType, int> ActivityPriorities { get; set; } = new()
    {
        [ActivityType.Timer] = 95,
        [ActivityType.Notification] = 85,
        [ActivityType.Battery] = 75,
        [ActivityType.Music] = 70,
        [ActivityType.Download] = 60,
        [ActivityType.Custom] = 50,
        [ActivityType.System] = 20
    };

    public void Sanitize()
    {
        AutoCollapseDelaySeconds = Math.Clamp(AutoCollapseDelaySeconds, 2, 60);
        NotificationDurationSeconds = Math.Clamp(NotificationDurationSeconds, 2, 30);
        ActivityPriorities ??= new();
        foreach (ActivityType type in Enum.GetValues<ActivityType>())
        {
            if (!ActivityPriorities.ContainsKey(type))
            {
                ActivityPriorities[type] = 30;
            }
            else
            {
                ActivityPriorities[type] = Math.Clamp(ActivityPriorities[type], 1, 100);
            }
        }
    }
}

public sealed class PrivacySettings
{
    public bool AllowWindowsNotificationListener { get; set; } = false;
    public int RetentionDays { get; set; } = 14;
    public bool PersistHistory { get; set; } = true;

    public void Sanitize()
    {
        RetentionDays = Math.Clamp(RetentionDays, 1, 365);
    }
}
