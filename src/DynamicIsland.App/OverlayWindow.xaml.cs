using DynamicIsland.Core.Interfaces;
using DynamicIsland.Core.Models;
using DynamicIsland.Platform.Services;
using DynamicIsland.UI.Animations;
using DynamicIsland.UI.ViewModels;
using DynamicIsland.UI.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using WinRT.Interop;

namespace DynamicIsland.App;

public sealed partial class OverlayWindow : Window, IDisposable
{
    private readonly IServiceProvider _services;
    private readonly IPresentationController _presentationController;
    private readonly ISettingsStore _settingsStore;
    private readonly IDisplayMonitorService _displayMonitor;
    private readonly IDemoModeService _demoMode;
    private readonly ITimerService _timerService;
    private readonly OverlayWindowController _windowController = new();
    private readonly TrayIconController _trayController = new();
    private readonly CompositionAnimationEngine _animationEngine;
    private readonly IslandViewModel _viewModel;

    private SettingsWindow? _settingsWindow;
    private nint _hwnd;
    private bool _disposed;

    public event EventHandler? ExitRequested;

    public OverlayWindow(IServiceProvider services)
    {
        _services = services;
        _presentationController = services.GetRequiredService<IPresentationController>();
        _settingsStore = services.GetRequiredService<ISettingsStore>();
        _displayMonitor = services.GetRequiredService<IDisplayMonitorService>();
        _demoMode = services.GetRequiredService<IDemoModeService>();
        _timerService = services.GetRequiredService<ITimerService>();
        _viewModel = services.GetRequiredService<IslandViewModel>();

        InitializeComponent();

        _animationEngine = new CompositionAnimationEngine(
            _settingsStore,
            _presentationController.CurrentState.TargetGeometry,
            ApplyAnimatedGeometryFrame);

        CapsuleView.Initialize(_viewModel, _presentationController, _settingsStore, _animationEngine);
        CapsuleView.SettingsRequested += (_, _) => OpenSettingsWindow();

        ConfigureHostWindow();

        _presentationController.StateChanged += OnPresentationStateChanged;
        _settingsStore.SettingsChanged += OnSettingsChanged;
        Activated += OnWindowActivated;
    }

    private void ConfigureHostWindow()
    {
        _hwnd = WindowNative.GetWindowHandle(this);

        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(false, false);
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.IsAlwaysOnTop = _settingsStore.Current.General.AlwaysOnTop;
        }

        try
        {
            AppWindow.IsShownInSwitchers = false;
        }
        catch (NotImplementedException)
        {
            // Unpackaged WinUI 3 apps rely on WS_EX_TOOLWINDOW set in OverlayWindowController.Attach.
        }

        _windowController.Attach(_hwnd);
        _windowController.DisplayOrDpiChanged += (_, _) => DispatcherQueue.TryEnqueue(RecoverDisplayGeometry);

        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "DynamicIsland.ico");
        _trayController.Initialize(_hwnd, "Dynamic Island for Windows", iconPath);
        _trayController.PrimaryActionInvoked += (_, _) => DispatcherQueue.TryEnqueue(OpenSettingsWindow);
        _trayController.CommandInvoked += (_, cmd) => DispatcherQueue.TryEnqueue(() => HandleTrayCommand(cmd));

        ApplyAnimatedGeometryFrame(_presentationController.CurrentState.TargetGeometry, settled: true);
    }

    private void ApplyAnimatedGeometryFrame(CapsuleGeometry geometry, bool settled)
    {
        if (_disposed) return;

        CapsuleView.ApplyFrame(geometry);

        var state = _presentationController.CurrentState;
        bool isHidden = state.StableTargetPresentation == PresentationState.Hidden && settled;
        uint dpi = _windowController.GetCurrentDpi();

        _windowController.ApplyCapsuleHostBounds(
            geometry,
            dpi,
            _settingsStore.Current.General.AlwaysOnTop,
            isHidden);
    }

    private void OnPresentationStateChanged(object? sender, IslandStateSnapshot snapshot)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_disposed) return;
            bool passive = snapshot.WindowState != WindowVisualState.VisibleInteractive;
            _windowController.SetPassiveMode(passive);
            _windowController.SetVisible(snapshot.StableTargetPresentation != PresentationState.Hidden || snapshot.Presentation == PresentationState.Transitioning);
        });
    }

    private void OnSettingsChanged(object? sender, AppSettings settings)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_disposed) return;
            _windowController.SetTopMost(settings.General.AlwaysOnTop);
            RecoverDisplayGeometry();
        });
    }

    private void OnWindowActivated(object sender, WindowActivatedEventArgs args)
    {
        // Outside-click collapse when user clicks away from an expanded Island.
        if (args.WindowActivationState == WindowActivationState.Deactivated &&
            _presentationController.CurrentState.StableTargetPresentation == PresentationState.Expanded)
        {
            _presentationController.Collapse();
        }
    }

    private void RecoverDisplayGeometry()
    {
        var display = _displayMonitor.GetTargetDisplay(_settingsStore.Current.General.SelectedDisplayDeviceId);
        _presentationController.UpdateGeometryTarget(display);
    }

    private void HandleTrayCommand(TrayMenuCommand command)
    {
        switch (command)
        {
            case TrayMenuCommand.ToggleExpand:
                _presentationController.ToggleExpand();
                break;

            case TrayMenuCommand.ToggleVisibility:
                var next = _settingsStore.Current.Clone();
                next.General.OverlayEnabled = !next.General.OverlayEnabled;
                _ = _settingsStore.SaveAsync(next);
                break;

            case TrayMenuCommand.StartQuickTimer:
                _timerService.Start(TimeSpan.FromMinutes(5), "Focus Timer");
                break;

            case TrayMenuCommand.StartDemoMode:
                if (_demoMode.IsRunning) _demoMode.Stop();
                else _demoMode.Start();
                break;

            case TrayMenuCommand.OpenSettings:
                OpenSettingsWindow();
                break;

            case TrayMenuCommand.Exit:
                ExitRequested?.Invoke(this, EventArgs.Empty);
                break;
        }
    }

    public void OpenSettingsWindow()
    {
        if (_settingsWindow is not null)
        {
            _settingsWindow.Activate();
            return;
        }

        var vm = _services.GetRequiredService<SettingsViewModel>();
        _settingsWindow = new SettingsWindow(vm);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Activate();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _presentationController.StateChanged -= OnPresentationStateChanged;
        _settingsStore.SettingsChanged -= OnSettingsChanged;
        Activated -= OnWindowActivated;

        _settingsWindow?.Close();
        _animationEngine.Dispose();
        _trayController.Dispose();
        _windowController.Dispose();
        _viewModel.Dispose();
    }
}
