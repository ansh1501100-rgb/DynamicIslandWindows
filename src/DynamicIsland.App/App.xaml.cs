using DynamicIsland.Activities;
using DynamicIsland.App.Logging;
using DynamicIsland.Core.Interfaces;
using DynamicIsland.Engine;
using DynamicIsland.Integrations;
using DynamicIsland.Platform.Services;
using DynamicIsland.Plugins;
using DynamicIsland.Plugins.BuiltIn;
using DynamicIsland.Storage;
using DynamicIsland.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;

namespace DynamicIsland.App;

public sealed partial class App : Application
{
    private ServiceProvider? _serviceProvider;
    private OverlayWindow? _overlayWindow;
    private ILogger<App>? _logger;
    private bool _shuttingDown;

    public App()
    {
        InitializeComponent();
        UnhandledException += OnUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        var cmdArgs = Environment.GetCommandLineArgs();
        bool startDemo = cmdArgs.Any(a => string.Equals(a, "--demo", StringComparison.OrdinalIgnoreCase));
        bool openSettingsOnLaunch = cmdArgs.Any(a => string.Equals(a, "--settings", StringComparison.OrdinalIgnoreCase));
        bool smokeTestExit = cmdArgs.Any(a => string.Equals(a, "--smoke-test", StringComparison.OrdinalIgnoreCase));

        try
        {
            _serviceProvider = BuildServices();
            _logger = _serviceProvider.GetRequiredService<ILogger<App>>();
            _logger.LogInformation(
                "Starting DynamicIslandWindows on OS {OsVersion} (Win11={IsWin11}, Refresh={Hz}Hz)",
                WindowsVersionInfo.OsVersion,
                WindowsVersionInfo.IsWindows11,
                WindowsVersionInfo.GetPrimaryRefreshRateHz());

            var settingsStore = _serviceProvider.GetRequiredService<ISettingsStore>();
            var settings = await settingsStore.LoadAsync();

            var historyStore = _serviceProvider.GetRequiredService<IActivityHistoryStore>();
            await historyStore.InitializeAsync();
            await historyStore.PurgeExpiredAsync(settings.Privacy.RetentionDays);

            var eventProcessor = _serviceProvider.GetRequiredService<EventProcessor>();
            eventProcessor.Start();

            var pluginHost = _serviceProvider.GetRequiredService<PluginHost>();
            pluginHost.TryRegister(new FocusSessionPlugin(), out _);
            await pluginHost.InitializeAndStartAllAsync();

            _overlayWindow = new OverlayWindow(_serviceProvider);
            _overlayWindow.ExitRequested += async (_, _) => await ShutdownAsync();
            _overlayWindow.Activate();

            await StartIntegrationsAsync(_serviceProvider);

            if (startDemo)
            {
                _serviceProvider.GetRequiredService<IDemoModeService>().Start();
            }

            if (openSettingsOnLaunch)
            {
                _overlayWindow.OpenSettingsWindow();
            }

            if (smokeTestExit)
            {
                await Task.Delay(1500);
                await ShutdownAsync();
            }
        }
        catch (Exception ex)
        {
            _logger?.LogCritical(ex, "Fatal failure during DynamicIslandWindows startup.");
            await ShutdownAsync();
        }
    }

    private static async Task StartIntegrationsAsync(IServiceProvider sp)
    {
        var integrations = sp.GetServices<IPlatformIntegration>();
        foreach (var integration in integrations)
        {
            try
            {
                await integration.StartAsync();
            }
            catch (Exception ex)
            {
                sp.GetRequiredService<ILogger<App>>().LogWarning(ex, "Integration {Name} failed to start; continuing.", integration.Name);
            }
        }
    }

    private static ServiceProvider BuildServices()
    {
        var services = new ServiceCollection();

        services.AddLogging(builder =>
        {
            builder.SetMinimumLevel(LogLevel.Information);
            builder.AddProvider(new FileLoggerProvider());
        });

        // Storage
        services.AddSingleton<ISettingsStore, JsonSettingsStore>();
        services.AddSingleton<IActivityHistoryStore, SqliteActivityHistoryStore>();

        // Platform
        services.AddSingleton<IDisplayMonitorService, DisplayMonitorService>();
        services.AddSingleton<IStartupRegistrationService, StartupRegistrationService>();

        // Engine
        services.AddSingleton<IActivityEventBus, ChannelEventBus>();
        services.AddSingleton<IActivityManager, ActivityManager>();
        services.AddSingleton<IPriorityScheduler, PriorityScheduler>();
        services.AddSingleton<IPresentationController, PresentationStateMachine>();
        services.AddSingleton<EventProcessor>();

        // Activities & Plugins
        services.AddSingleton<ITimerService, TimerService>();
        services.AddSingleton<IDownloadService, DownloadService>();
        services.AddSingleton<IDemoModeService, DemoActivityService>();
        services.AddSingleton<PluginHost>();

        // Platform Integrations
        services.AddSingleton<GsmtcMediaIntegration>();
        services.AddSingleton<IMediaController>(sp => sp.GetRequiredService<GsmtcMediaIntegration>());
        services.AddSingleton<IPlatformIntegration>(sp => sp.GetRequiredService<GsmtcMediaIntegration>());

        services.AddSingleton<PowerBatteryIntegration>();
        services.AddSingleton<IBatteryProvider>(sp => sp.GetRequiredService<PowerBatteryIntegration>());
        services.AddSingleton<IPlatformIntegration>(sp => sp.GetRequiredService<PowerBatteryIntegration>());

        services.AddSingleton<SystemTelemetryIntegration>();
        services.AddSingleton<ISystemMonitorProvider>(sp => sp.GetRequiredService<SystemTelemetryIntegration>());
        services.AddSingleton<IPlatformIntegration>(sp => sp.GetRequiredService<SystemTelemetryIntegration>());

        services.AddSingleton<WindowsNotificationIntegration>();
        services.AddSingleton<INotificationAdapter>(sp => sp.GetRequiredService<WindowsNotificationIntegration>());
        services.AddSingleton<IPlatformIntegration>(sp => sp.GetRequiredService<WindowsNotificationIntegration>());

        // UI ViewModels
        services.AddTransient<IslandViewModel>();
        services.AddTransient<SettingsViewModel>();

        return services.BuildServiceProvider();
    }

    private async Task ShutdownAsync()
    {
        if (_shuttingDown) return;
        _shuttingDown = true;

        try
        {
            if (_serviceProvider is not null)
            {
                foreach (var integration in _serviceProvider.GetServices<IPlatformIntegration>())
                {
                    await integration.StopAsync();
                }

                await _serviceProvider.GetRequiredService<PluginHost>().DisposeAsync();
            }
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Error during integration shutdown.");
        }
        finally
        {
            _overlayWindow?.Dispose();
            _overlayWindow?.Close();
            if (_serviceProvider is not null)
            {
                await _serviceProvider.DisposeAsync();
                _serviceProvider = null;
            }
            Exit();
        }
    }

    private void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        _logger?.LogError(e.Exception, "Unhandled UI exception: {Message}", e.Message);
        e.Handled = true;
    }

    private void OnDomainUnhandledException(object sender, System.UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            _logger?.LogCritical(ex, "Unhandled AppDomain exception.");
        }
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        _logger?.LogError(e.Exception, "Unobserved background task exception.");
        e.SetObserved();
    }
}
