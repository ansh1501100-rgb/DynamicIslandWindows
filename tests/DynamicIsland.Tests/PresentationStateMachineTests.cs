using DynamicIsland.Core.Interfaces;
using DynamicIsland.Core.Models;
using DynamicIsland.Engine;
using DynamicIsland.Platform.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DynamicIsland.Tests;

public sealed class PresentationStateMachineTests
{
    [Fact]
    public void StateMachine_Transitions_Expand_Collapse_Notification_And_MultiMonitorFallback()
    {
        var settingsStore = new InMemorySettingsStore();
        var manager = new ActivityManager(settingsStore, NullLogger<ActivityManager>.Instance);
        var scheduler = new PriorityScheduler();
        var primaryDisplay = new DisplayBounds("D1", "Primary", true, 0, 0, 2560, 1440, 0, 0, 2560, 1392, 144);
        var secondaryDisplay = new DisplayBounds("D2", "Secondary", false, 2560, 0, 1920, 1080, 2560, 0, 1920, 1040, 96);
        var monitorService = new StubDisplayMonitorService(primaryDisplay, secondaryDisplay);

        using var sm = new PresentationStateMachine(manager, scheduler, settingsStore, monitorService);

        manager.Upsert(new ActivityModel
        {
            Id = "music",
            Type = ActivityType.Music,
            Title = "Track 1",
            Status = ActivityStatus.Active,
            Priority = 75,
            ActivityData = new MusicActivityData("Track 1", "Artist", "", true, TimeSpan.Zero, TimeSpan.FromMinutes(3), null, null, null, true, true, true)
        });

        Assert.Equal(PresentationState.Compact, sm.CurrentState.StableTargetPresentation);
        Assert.Equal(WindowVisualState.VisiblePassive, sm.CurrentState.WindowState);

        sm.Expand();
        Assert.Equal(PresentationState.Expanded, sm.CurrentState.StableTargetPresentation);
        Assert.Equal(WindowVisualState.VisibleInteractive, sm.CurrentState.WindowState);

        sm.Collapse();
        Assert.Equal(PresentationState.Compact, sm.CurrentState.StableTargetPresentation);

        // Disconnected display ID gracefully falls back to primary display.
        var fallback = monitorService.GetTargetDisplay("MISSING-DISPLAY");
        Assert.Equal("D1", fallback.DeviceId);

        // Verify real DisplayMonitorService computes DPI-scaled centered coordinates.
        var realDisplayService = new DisplayMonitorService();
        var geom150 = realDisplayService.ComputeGeometry(PresentationState.Compact, primaryDisplay, settingsStore.Current, 0);
        double dipWidth = 2560 / (144.0 / 96.0);
        Assert.InRange(geom150.PositionX, (dipWidth - geom150.Width) / 2.0 - 1.0, (dipWidth - geom150.Width) / 2.0 + 1.0);
    }

    [Fact]
    public void SpringInterpolator_SupportsMidFlightInterruption_AndImmediateReducedMotion()
    {
        var start = new CapsuleGeometry(216, 48, 850, 10, 24, 1, 1, 1);
        var expanded = new CapsuleGeometry(420, 164, 748, 10, 28, 1, 1, 1);

        var spring = new SpringGeometryInterpolator(start);
        spring.SetTarget(expanded);

        for (int i = 0; i < 10; i++)
        {
            spring.Step(1.0 / 60.0, 320, 0.78);
        }

        var midWidth = spring.Current.Width;
        Assert.True(midWidth > start.Width && midWidth < expanded.Width);

        // Interrupt mid-flight back to compact without snapping abruptly.
        spring.SetTarget(start);
        spring.Step(1.0 / 60.0, 320, 0.78);
        Assert.False(spring.IsSettled);

        for (int i = 0; i < 120; i++)
        {
            spring.Step(1.0 / 60.0, 320, 0.78);
        }
        Assert.True(spring.IsSettled);
        Assert.Equal(start.Width, spring.Current.Width);

        // Reduced motion immediate snap.
        spring.SetTarget(expanded, immediate: true);
        Assert.True(spring.IsSettled);
        Assert.Equal(expanded.Width, spring.Current.Width);
    }
}
