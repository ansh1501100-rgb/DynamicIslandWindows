using DynamicIsland.Activities;
using DynamicIsland.Core.Models;
using DynamicIsland.Engine;
using DynamicIsland.Integrations;
using DynamicIsland.Plugins;
using DynamicIsland.Plugins.BuiltIn;
using DynamicIsland.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DynamicIsland.Tests;

public sealed class StoragePluginAndIntegrationTests
{
    private sealed class UntrustedPlugin : IIslandActivity
    {
        public string Id => "untrusted.sample";
        public string Name => "Untrusted";
        public string Version => "1.0.0";
        public string Author => "Unknown";
        public bool IsTrusted => false;
        public Task InitializeAsync(IIslandPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task StartAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task UpdateAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task StopAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task InvokeActionAsync(string actionId, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public PluginViewDescriptor GetCompactView() => new("U", "U", "U");
        public PluginViewDescriptor GetExpandedView() => new("U", "U", "U");
    }

    [Fact]
    public async Task JsonSettingsStore_Persists_And_RecoversFromCorruptJson()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "di-test-" + Guid.NewGuid().ToString("N"));
        var settingsFile = Path.Combine(tempDir, "settings.json");
        try
        {
            var store = new JsonSettingsStore(settingsFile);
            var loaded = await store.LoadAsync();
            loaded.Appearance.CompactWidth = 240;
            loaded.Appearance.Theme = ThemeMode.WacOSAqua;
            loaded.Behavior.AutoCollapseDelaySeconds = 12;
            await store.SaveAsync(loaded);

            var store2 = new JsonSettingsStore(settingsFile);
            var reloaded = await store2.LoadAsync();
            Assert.Equal(240, reloaded.Appearance.CompactWidth);
            Assert.Equal(ThemeMode.WacOSAqua, reloaded.Appearance.Theme);
            Assert.Equal(12, reloaded.Behavior.AutoCollapseDelaySeconds);

            // Write corrupt JSON and verify graceful recovery.
            await File.WriteAllTextAsync(settingsFile, "{ not valid json");
            var recovered = await store2.LoadAsync();
            Assert.Equal(216, recovered.Appearance.CompactWidth);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task SqliteActivityHistoryStore_Records_Queries_And_Clears()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "di-db-" + Guid.NewGuid().ToString("N"));
        var dbPath = Path.Combine(tempDir, "history.db");
        try
        {
            using var store = new SqliteActivityHistoryStore(dbPath);
            await store.InitializeAsync();
            await store.RecordAsync(new ActivityModel
            {
                Id = "t-1",
                Type = ActivityType.Timer,
                Title = "Pomodoro",
                Subtitle = "Done",
                Status = ActivityStatus.Completed
            });

            var items = await store.GetRecentAsync(10);
            Assert.Single(items);
            Assert.Equal("Pomodoro", items[0].Title);

            await store.ClearAllAsync();
            Assert.Empty(await store.GetRecentAsync(10));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task PluginHost_RejectsUntrusted_AndRunsTrustedPlugin()
    {
        var bus = new ChannelEventBus();
        await using var host = new PluginHost(bus, NullLogger<PluginHost>.Instance);

        Assert.False(host.TryRegister(new UntrustedPlugin(), out var err));
        Assert.NotNull(err);

        Assert.True(host.TryRegister(new FocusSessionPlugin(), out var okErr));
        Assert.Null(okErr);

        await host.InitializeAndStartAllAsync();
        await host.InvokeActionAsync("builtin.focus-session", "toggle");
    }

    [Fact]
    public async Task Battery_SystemMonitor_Notifications_And_DemoMode_HandleExecutionGracefully()
    {
        var settings = new InMemorySettingsStore();
        var bus = new ChannelEventBus();
        var manager = new ActivityManager(settings, NullLogger<ActivityManager>.Instance);
        using var processor = new EventProcessor(bus, manager, NullLogger<EventProcessor>.Instance);
        processor.Start();

        using var battery = new PowerBatteryIntegration(bus, settings, NullLogger<PowerBatteryIntegration>.Instance);
        await battery.StartAsync();
        battery.RefreshNow();
        await battery.StopAsync();

        using var sys = new SystemTelemetryIntegration(bus, settings, NullLogger<SystemTelemetryIntegration>.Instance);
        await sys.StartAsync();
        sys.RefreshNow();

        using var notif = new WindowsNotificationIntegration(bus, settings, NullLogger<WindowsNotificationIntegration>.Instance);
        notif.PublishAppNotification("Mail", "Hello", "First message", "mail");
        notif.PublishAppNotification("Mail", "Hello", "Second message", "mail");

        using var timers = new TimerService(bus);
        using var downloads = new DownloadService(bus, NullLogger<DownloadService>.Instance);
        using var demo = new DemoActivityService(bus, timers, downloads, notif);
        demo.Start();
        await Task.Delay(150);

        Assert.True(manager.GetAll().Count >= 3);
        demo.Stop();
    }

    [Fact]
    public void DesignTokens_Resolves_All_WacOS_WacMode_Themes()
    {
        foreach (ThemeMode mode in Enum.GetValues<ThemeMode>())
        {
            var palette = DynamicIsland.Core.Design.DesignTokens.ResolveThemePalette(mode, "#FF4F9CFF");
            Assert.StartsWith("#", palette.BackgroundTopHex);
            Assert.StartsWith("#", palette.BackgroundBottomHex);
            Assert.StartsWith("#", palette.BorderHex);
            Assert.StartsWith("#", palette.PrimaryTextHex);
            Assert.StartsWith("#", palette.SecondaryTextHex);
            Assert.StartsWith("#", palette.AccentHex);
        }

        var aqua = DynamicIsland.Core.Design.DesignTokens.ResolveThemePalette(ThemeMode.WacOSAqua, "#FF4F9CFF");
        Assert.True(aqua.SpecularHighlightOpacity > 0.2);

        var classic = DynamicIsland.Core.Design.DesignTokens.ResolveThemePalette(ThemeMode.WacOSClassic, "#FF4F9CFF");
        Assert.Equal("#FF111216", classic.PrimaryTextHex);
    }
}
