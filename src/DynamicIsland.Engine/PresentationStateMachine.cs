using DynamicIsland.Core.Interfaces;
using DynamicIsland.Core.Models;

namespace DynamicIsland.Engine;

/// <summary>
/// Formal state machine coordinating Activity, Presentation, Window, and Interaction states.
/// </summary>
public sealed class PresentationStateMachine : IPresentationController, IDisposable
{
    private readonly object _gate = new();
    private readonly IActivityManager _activityManager;
    private readonly IPriorityScheduler _scheduler;
    private readonly ISettingsStore _settingsStore;
    private readonly IDisplayMonitorService _displayMonitor;

    private string? _selectedActivityId;
    private DisplayBounds _currentDisplay;
    private IslandStateSnapshot _state;
    private Timer? _autoCollapseTimer;
    private Timer? _notificationDismissTimer;
    private Timer? _transitionTimer;
    private string? _activeNotificationId;

    public event EventHandler<IslandStateSnapshot>? StateChanged;

    public IslandStateSnapshot CurrentState
    {
        get { lock (_gate) return _state; }
    }

    public PresentationStateMachine(
        IActivityManager activityManager,
        IPriorityScheduler scheduler,
        ISettingsStore settingsStore,
        IDisplayMonitorService displayMonitor)
    {
        _activityManager = activityManager;
        _scheduler = scheduler;
        _settingsStore = settingsStore;
        _displayMonitor = displayMonitor;

        _currentDisplay = _displayMonitor.GetTargetDisplay(_settingsStore.Current.General.SelectedDisplayDeviceId);
        var initialGeometry = _displayMonitor.ComputeGeometry(PresentationState.Compact, _currentDisplay, _settingsStore.Current, 0);

        _state = new IslandStateSnapshot(
            Presentation: PresentationState.Compact,
            StableTargetPresentation: PresentationState.Compact,
            WindowState: WindowVisualState.VisiblePassive,
            Interaction: InteractionState.Idle,
            PrimaryActivity: null,
            SecondaryActivities: Array.Empty<ActivityModel>(),
            TemporaryNotification: null,
            TargetGeometry: initialGeometry,
            UpdatedAt: DateTimeOffset.UtcNow);

        _activityManager.Changed += OnActivitiesChanged;
        _settingsStore.SettingsChanged += OnSettingsChanged;
    }

    private void OnActivitiesChanged(object? sender, ActivityChangedEventArgs e)
    {
        RefreshFromActivities();
    }

    private void OnSettingsChanged(object? sender, AppSettings e)
    {
        _currentDisplay = _displayMonitor.GetTargetDisplay(e.General.SelectedDisplayDeviceId);
        RefreshFromActivities();
    }

    public void RefreshFromActivities()
    {
        IslandStateSnapshot snapshotToPublish;
        lock (_gate)
        {
            snapshotToPublish = RecomputeStateLocked();
        }

        StateChanged?.Invoke(this, snapshotToPublish);
    }

    public void ToggleExpand()
    {
        lock (_gate)
        {
            if (_state.StableTargetPresentation == PresentationState.Expanded)
            {
                CollapseLocked();
            }
            else
            {
                ExpandLocked(null, viaHold: false);
            }
        }
        PublishCurrent();
    }

    public void Expand(string? activityId = null, bool viaHold = false)
    {
        lock (_gate)
        {
            ExpandLocked(activityId, viaHold);
        }
        PublishCurrent();
    }

    public void Collapse()
    {
        lock (_gate)
        {
            CollapseLocked();
        }
        PublishCurrent();
    }

    public void SetHover(bool isHovered)
    {
        bool changed = false;
        lock (_gate)
        {
            var interaction = isHovered
                ? (_state.Interaction is InteractionState.ClickExpanded or InteractionState.HoldExpanded
                    ? _state.Interaction
                    : InteractionState.Hovered)
                : (_state.Interaction == InteractionState.Hovered ? InteractionState.Idle : _state.Interaction);

            if (interaction != _state.Interaction)
            {
                _state = _state with { Interaction = interaction, UpdatedAt = DateTimeOffset.UtcNow };
                changed = true;
            }

            if (isHovered && _settingsStore.Current.Behavior.ExpandOnHover && _state.StableTargetPresentation != PresentationState.Expanded)
            {
                ExpandLocked(null, viaHold: false);
                changed = true;
            }
            else if (!isHovered && _settingsStore.Current.Behavior.ExpandOnHover && _state.Interaction == InteractionState.Idle && _state.StableTargetPresentation == PresentationState.Expanded)
            {
                CollapseLocked();
                changed = true;
            }
            else if (_state.StableTargetPresentation == PresentationState.Expanded && _settingsStore.Current.Behavior.AutoCollapse)
            {
                if (isHovered)
                {
                    _autoCollapseTimer?.Dispose();
                    _autoCollapseTimer = null;
                }
                else
                {
                    ResetAutoCollapseLocked();
                }
            }
        }

        if (changed)
        {
            PublishCurrent();
        }
    }

    public void SetPressed(bool isPressed)
    {
        lock (_gate)
        {
            var nextInteraction = isPressed
                ? InteractionState.Pressed
                : (_state.Interaction == InteractionState.HoldExpanded ? InteractionState.Idle : _state.Interaction);

            _state = _state with { Interaction = nextInteraction, UpdatedAt = DateTimeOffset.UtcNow };

            if (!isPressed && _state.Interaction == InteractionState.Idle && _state.StableTargetPresentation == PresentationState.Expanded)
            {
                CollapseLocked();
            }
        }
        PublishCurrent();
    }

    public void SetKeyboardFocus(bool hasFocus)
    {
        lock (_gate)
        {
            var interaction = hasFocus
                ? InteractionState.KeyboardFocused
                : (_state.Interaction == InteractionState.KeyboardFocused ? InteractionState.Idle : _state.Interaction);
            _state = _state with { Interaction = interaction, UpdatedAt = DateTimeOffset.UtcNow };
            _state = RecomputeStateLocked();
        }
        PublishCurrent();
    }

    public void SelectActivity(string activityId)
    {
        lock (_gate)
        {
            _selectedActivityId = activityId;
            _state = RecomputeStateLocked();
        }
        PublishCurrent();
    }

    public void DismissCurrentNotification()
    {
        string? notifId;
        lock (_gate)
        {
            notifId = _activeNotificationId;
            _activeNotificationId = null;
            _notificationDismissTimer?.Dispose();
            _notificationDismissTimer = null;
        }

        if (!string.IsNullOrEmpty(notifId))
        {
            _activityManager.Dismiss(notifId);
        }
        else
        {
            RefreshFromActivities();
        }
    }

    public void UpdateGeometryTarget(DisplayBounds displayBounds)
    {
        lock (_gate)
        {
            _currentDisplay = displayBounds;
            _state = RecomputeStateLocked();
        }
        PublishCurrent();
    }

    public void BeginTransition()
    {
        lock (_gate)
        {
            if (_state.Presentation != PresentationState.Transitioning)
            {
                _state = _state with { Presentation = PresentationState.Transitioning, UpdatedAt = DateTimeOffset.UtcNow };
            }
        }
    }

    public void CompleteTransition()
    {
        lock (_gate)
        {
            if (_state.Presentation == PresentationState.Transitioning)
            {
                _state = _state with { Presentation = _state.StableTargetPresentation, UpdatedAt = DateTimeOffset.UtcNow };
            }
        }
        PublishCurrent();
    }

    private void ExpandLocked(string? activityId, bool viaHold)
    {
        if (!string.IsNullOrWhiteSpace(activityId))
        {
            _selectedActivityId = activityId;
        }

        _state = _state with
        {
            StableTargetPresentation = PresentationState.Expanded,
            Presentation = PresentationState.Transitioning,
            Interaction = viaHold ? InteractionState.HoldExpanded : InteractionState.ClickExpanded,
            UpdatedAt = DateTimeOffset.UtcNow
        };

        ScheduleTransitionCompletionLocked();
        if (!viaHold && _settingsStore.Current.Behavior.AutoCollapse)
        {
            ResetAutoCollapseLocked();
        }
        _state = RecomputeStateLocked();
    }

    private void CollapseLocked()
    {
        _autoCollapseTimer?.Dispose();
        _autoCollapseTimer = null;

        _state = _state with
        {
            StableTargetPresentation = PresentationState.Compact,
            Presentation = PresentationState.Transitioning,
            Interaction = InteractionState.Idle,
            UpdatedAt = DateTimeOffset.UtcNow
        };

        ScheduleTransitionCompletionLocked();
        _state = RecomputeStateLocked();
    }

    private IslandStateSnapshot RecomputeStateLocked()
    {
        var settings = _settingsStore.Current;
        var all = _activityManager.GetAll();

        var primary = _scheduler.SelectPrimary(all, _selectedActivityId, settings);
        if (_selectedActivityId is not null && primary?.Id != _selectedActivityId)
        {
            _selectedActivityId = null;
        }

        var secondary = _scheduler.SelectSecondary(all, primary, maxCount: 3);
        var tempNotification = _scheduler.SelectTemporaryNotification(
            all,
            _state.StableTargetPresentation);

        PresentationState targetPresentation;
        if (!settings.General.OverlayEnabled)
        {
            targetPresentation = PresentationState.Hidden;
        }
        else if (_state.StableTargetPresentation == PresentationState.Expanded)
        {
            targetPresentation = PresentationState.Expanded;
        }
        else if (tempNotification is not null)
        {
            targetPresentation = PresentationState.TemporaryNotification;
            if (_activeNotificationId != tempNotification.Id)
            {
                _activeNotificationId = tempNotification.Id;
                ScheduleNotificationAutoDismissLocked(settings.Behavior.NotificationDurationSeconds);
            }
        }
        else if (primary is null && secondary.Count == 0 && settings.Behavior.HideWhenIdle)
        {
            targetPresentation = PresentationState.Hidden;
        }
        else if (primary is null && secondary.Count > 0)
        {
            targetPresentation = PresentationState.Minimal;
        }
        else
        {
            targetPresentation = PresentationState.Compact;
        }

        var windowState = targetPresentation == PresentationState.Hidden
            ? WindowVisualState.Hidden
            : (_state.Interaction is InteractionState.ClickExpanded or InteractionState.HoldExpanded or InteractionState.KeyboardFocused
                ? WindowVisualState.VisibleInteractive
                : WindowVisualState.VisiblePassive);

        var geometry = _displayMonitor.ComputeGeometry(targetPresentation, _currentDisplay, settings, secondary.Count);

        bool changedPresentation = targetPresentation != _state.StableTargetPresentation;
        var livePresentation = changedPresentation ? PresentationState.Transitioning : _state.Presentation;
        if (!changedPresentation && livePresentation != PresentationState.Transitioning)
        {
            livePresentation = targetPresentation;
        }
        if (changedPresentation)
        {
            ScheduleTransitionCompletionLocked();
        }

        _state = new IslandStateSnapshot(
            Presentation: livePresentation,
            StableTargetPresentation: targetPresentation,
            WindowState: windowState,
            Interaction: _state.Interaction,
            PrimaryActivity: primary,
            SecondaryActivities: secondary,
            TemporaryNotification: tempNotification,
            TargetGeometry: geometry,
            UpdatedAt: DateTimeOffset.UtcNow);

        return _state;
    }

    private void ResetAutoCollapseLocked()
    {
        _autoCollapseTimer?.Dispose();
        int delayMs = _settingsStore.Current.Behavior.AutoCollapseDelaySeconds * 1000;
        _autoCollapseTimer = new Timer(_ => Collapse(), null, delayMs, Timeout.Infinite);
    }

    private void ScheduleNotificationAutoDismissLocked(int seconds)
    {
        _notificationDismissTimer?.Dispose();
        _notificationDismissTimer = new Timer(_ => DismissCurrentNotification(), null, seconds * 1000, Timeout.Infinite);
    }

    private void ScheduleTransitionCompletionLocked()
    {
        _transitionTimer?.Dispose();
        int ms = Math.Max(120, (int)Math.Round(_settingsStore.Current.Animations.ExpansionDurationMs / _settingsStore.Current.Animations.SpeedMultiplier));
        _transitionTimer = new Timer(_ => CompleteTransition(), null, ms, Timeout.Infinite);
    }

    private void PublishCurrent()
    {
        IslandStateSnapshot snapshot;
        lock (_gate) snapshot = _state;
        StateChanged?.Invoke(this, snapshot);
    }

    public void Dispose()
    {
        _activityManager.Changed -= OnActivitiesChanged;
        _settingsStore.SettingsChanged -= OnSettingsChanged;
        _autoCollapseTimer?.Dispose();
        _notificationDismissTimer?.Dispose();
        _transitionTimer?.Dispose();
    }
}
