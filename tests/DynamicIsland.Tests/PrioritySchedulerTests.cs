using DynamicIsland.Core.Models;
using DynamicIsland.Engine;
using Xunit;

namespace DynamicIsland.Tests;

public sealed class PrioritySchedulerTests
{
    [Fact]
    public void Scheduler_PromotesNextActivity_WhenPrimaryEnds_AndHidesIdleSystemTelemetry()
    {
        var scheduler = new PriorityScheduler();
        var settings = new AppSettings();
        settings.Activities.ShowSystemInCompactWhenIdle = false;

        var music = new ActivityModel
        {
            Id = "music-1",
            Type = ActivityType.Music,
            Title = "Song A",
            Status = ActivityStatus.Active,
            Priority = 75,
            ActivityData = new MusicActivityData("Song A", "Artist", "Album", true, TimeSpan.Zero, TimeSpan.FromMinutes(3), null, null, null, true, true, true)
        };
        var timer = new ActivityModel
        {
            Id = "timer-1",
            Type = ActivityType.Timer,
            Title = "Focus",
            Status = ActivityStatus.Active,
            Priority = 92,
            ActivityData = new TimerActivityData("timer-1", "Focus", TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(4), true, false)
        };
        var sys = new ActivityModel
        {
            Id = "sys-1",
            Type = ActivityType.System,
            Title = "CPU 12%",
            Status = ActivityStatus.Active,
            Priority = 20
        };

        var primary = scheduler.SelectPrimary([music, timer, sys], null, settings);
        Assert.Equal("timer-1", primary?.Id);

        var secondary = scheduler.SelectSecondary([music, timer, sys], primary);
        Assert.Single(secondary);
        Assert.Equal("music-1", secondary[0].Id);

        // When timer ends, music promotes to primary.
        var afterTimerEnds = scheduler.SelectPrimary([music, sys], null, settings);
        Assert.Equal("music-1", afterTimerEnds?.Id);

        // With only system telemetry and ShowSystemInCompactWhenIdle=false, primary is null.
        var onlySys = scheduler.SelectPrimary([sys], null, settings);
        Assert.Null(onlySys);
    }

    [Fact]
    public void TemporaryNotification_DoesNotInterruptExpandedPresentation()
    {
        var scheduler = new PriorityScheduler();
        var notif = new ActivityModel
        {
            Id = "notif-1",
            Type = ActivityType.Notification,
            Title = "New Mail",
            Status = ActivityStatus.Active,
            Priority = 85
        };

        Assert.Null(scheduler.SelectTemporaryNotification([notif], PresentationState.Expanded));
        Assert.NotNull(scheduler.SelectTemporaryNotification([notif], PresentationState.Compact));
    }
}
