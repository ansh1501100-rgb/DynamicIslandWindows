namespace DynamicIsland.Core.Models;

public enum ActivityType
{
    Music,
    Timer,
    Download,
    Notification,
    Battery,
    System,
    Custom
}

public enum ActivityStatus
{
    Created,
    Pending,
    Active,
    Suspended,
    Stale,
    Completed,
    Dismissed
}

public enum PresentationState
{
    Hidden,
    Compact,
    Minimal,
    Expanded,
    TemporaryNotification,
    Transitioning
}

public enum WindowVisualState
{
    Hidden,
    VisiblePassive,
    VisibleInteractive,
    Dragging,
    DisplayRecovering
}

public enum InteractionState
{
    Idle,
    Hovered,
    Pressed,
    HoldExpanded,
    ClickExpanded,
    KeyboardFocused
}

public enum IslandPositionPreset
{
    TopCenter,
    TopLeft,
    TopRight,
    Custom
}

public enum TransitionStyle
{
    Spring,
    SmoothEase,
    Snappy
}

public enum ThemeMode
{
    ObsidianDark,
    FluentMidnight,
    HighContrast,
    WacOSAqua,
    WacOSMetal,
    WacOSClassic,
    WacOSCosmic
}

public sealed record IslandStateSnapshot(
    PresentationState Presentation,
    PresentationState StableTargetPresentation,
    WindowVisualState WindowState,
    InteractionState Interaction,
    ActivityModel? PrimaryActivity,
    IReadOnlyList<ActivityModel> SecondaryActivities,
    ActivityModel? TemporaryNotification,
    CapsuleGeometry TargetGeometry,
    DateTimeOffset UpdatedAt);
