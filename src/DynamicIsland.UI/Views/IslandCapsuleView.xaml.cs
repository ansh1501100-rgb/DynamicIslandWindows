using DynamicIsland.Core.Interfaces;
using DynamicIsland.Core.Models;
using DynamicIsland.UI.Animations;
using DynamicIsland.UI.ViewModels;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace DynamicIsland.UI.Views;

public sealed partial class IslandCapsuleView : UserControl
{
    private IPresentationController? _controller;
    private ISettingsStore? _settingsStore;
    private CompositionAnimationEngine? _animationEngine;

    private DispatcherTimer? _holdTimer;
    private bool _isPointerDown;
    private bool _holdTriggered;
    private bool _isDragging;
    private Windows.Foundation.Point _dragStartPoint;
    private double _dragStartOffsetX;
    private double _dragStartOffsetY;
    private PresentationState _lastContentPresentation = PresentationState.Compact;

    public event EventHandler? SettingsRequested;

    public IslandCapsuleView()
    {
        InitializeComponent();
    }

    public void Initialize(
        IslandViewModel viewModel,
        IPresentationController controller,
        ISettingsStore settingsStore,
        CompositionAnimationEngine animationEngine)
    {
        DataContext = viewModel;
        _controller = controller;
        _settingsStore = settingsStore;
        _animationEngine = animationEngine;

        Loaded += (_, _) =>
        {
            _animationEngine.AttachCompositor(CapsuleBorder);
            CompactWaveform.AttachAnimationEngine(_animationEngine);
            ApplyFrame(_animationEngine.CurrentGeometry);
        };

        viewModel.SnapshotApplied += (_, snapshot) =>
        {
            UpdateLayerVisibility(snapshot.StableTargetPresentation);
            _animationEngine.TransitionTo(snapshot.TargetGeometry);
        };
    }

    public void ApplyFrame(CapsuleGeometry geometry)
    {
        CapsuleBorder.Width = geometry.Width;
        CapsuleBorder.Height = geometry.Height;
        CapsuleBorder.CornerRadius = new CornerRadius(geometry.CornerRadius);
        CapsuleBorder.Opacity = geometry.Opacity;
        ContentStage.Opacity = geometry.ContentOpacity;
    }

    private void UpdateLayerVisibility(PresentationState target)
    {
        if (target == _lastContentPresentation) return;
        _lastContentPresentation = target;

        CompactLayer.Visibility = target is PresentationState.Compact or PresentationState.Minimal
            ? Visibility.Visible
            : Visibility.Collapsed;
        NotificationLayer.Visibility = target == PresentationState.TemporaryNotification
            ? Visibility.Visible
            : Visibility.Collapsed;
        ExpandedLayer.Visibility = target == PresentationState.Expanded
            ? Visibility.Visible
            : Visibility.Collapsed;

        UIElement activeLayer = target switch
        {
            PresentationState.Expanded => ExpandedLayer,
            PresentationState.TemporaryNotification => NotificationLayer,
            _ => CompactLayer
        };

        _animationEngine?.AnimateContentEntrance(activeLayer);
    }

    private void OnCapsulePointerEntered(object sender, PointerRoutedEventArgs e)
    {
        _controller?.SetHover(true);
        _animationEngine?.AnimateHoverScale(CapsuleBorder, isHovered: true);
    }

    private void OnCapsulePointerExited(object sender, PointerRoutedEventArgs e)
    {
        _controller?.SetHover(false);
        _animationEngine?.AnimateHoverScale(CapsuleBorder, isHovered: false);
    }

    private void OnCapsulePointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var props = e.GetCurrentPoint(CapsuleBorder).Properties;
        if (!props.IsLeftButtonPressed) return;

        CapsuleBorder.CapturePointer(e.Pointer);
        _isPointerDown = true;
        _holdTriggered = false;
        _isDragging = false;
        _dragStartPoint = e.GetCurrentPoint(null).Position;

        if (_settingsStore is not null)
        {
            _dragStartOffsetX = _settingsStore.Current.General.CustomOffsetX;
            _dragStartOffsetY = _settingsStore.Current.General.CustomOffsetY;
        }

        _controller?.SetPressed(true);

        if (_settingsStore?.Current.Behavior.HoldToExpand == true &&
            _controller?.CurrentState.StableTargetPresentation != PresentationState.Expanded)
        {
            _holdTimer?.Stop();
            _holdTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(280) };
            _holdTimer.Tick += (_, _) =>
            {
                _holdTimer?.Stop();
                if (_isPointerDown && !_isDragging)
                {
                    _holdTriggered = true;
                    _controller?.Expand(viaHold: true);
                }
            };
            _holdTimer.Start();
        }
    }

    private void OnCapsulePointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_isPointerDown || _settingsStore is null || !_settingsStore.Current.Behavior.AllowDragPositioning)
        {
            return;
        }

        var current = e.GetCurrentPoint(null).Position;
        double dx = current.X - _dragStartPoint.X;
        double dy = current.Y - _dragStartPoint.Y;

        if (!_isDragging && (Math.Abs(dx) > 10 || Math.Abs(dy) > 10))
        {
            // Only drag when Alt key is held or while in compact mode with significant drag.
            bool altHeld = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Menu).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
            if (altHeld || Math.Abs(dx) > 18)
            {
                _isDragging = true;
                _holdTimer?.Stop();
            }
        }

        if (_isDragging)
        {
            var updated = _settingsStore.Current.Clone();
            updated.General.PositionPreset = IslandPositionPreset.Custom;
            updated.General.CustomOffsetX = _dragStartOffsetX + dx;
            updated.General.CustomOffsetY = Math.Max(4, _dragStartOffsetY + dy);
            _ = _settingsStore.SaveAsync(updated);
        }
    }

    private void OnCapsulePointerReleased(object sender, PointerRoutedEventArgs e)
    {
        _holdTimer?.Stop();
        CapsuleBorder.ReleasePointerCapture(e.Pointer);

        if (!_isPointerDown) return;
        _isPointerDown = false;

        if (_isDragging)
        {
            _isDragging = false;
            _controller?.SetPressed(false);
            return;
        }

        if (_holdTriggered)
        {
            _holdTriggered = false;
            _controller?.SetPressed(false);
            return;
        }

        _controller?.SetPressed(false);
        _controller?.ToggleExpand();
        Focus(FocusState.Programmatic);
    }

    private void OnCapsuleDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (DataContext is IslandViewModel vm && vm.IsMusicActive && vm.PlayPauseCommand.CanExecute(null))
        {
            vm.PlayPauseCommand.Execute(null);
            _animationEngine?.AnimateIconPulse(CompactGlyphIcon);
            e.Handled = true;
        }
    }

    private void OnCapsuleRightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        SettingsRequested?.Invoke(this, EventArgs.Empty);
        e.Handled = true;
    }

    private void OnSecondaryBadgeClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id } && DataContext is IslandViewModel vm)
        {
            vm.SelectSecondaryCommand.Execute(id);
        }
    }

    private void OnRootKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape)
        {
            _controller?.Collapse();
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Space || e.Key == VirtualKey.Enter)
        {
            _controller?.ToggleExpand();
            e.Handled = true;
        }
    }
}
