using DynamicIsland.Activities;
using DynamicIsland.Core.Models;
using DynamicIsland.Engine;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DynamicIsland.Tests;

public sealed class TimerAndDownloadTests
{
    [Fact]
    public async Task TimerService_And_EventProcessor_TrackPauseResumeReset()
    {
        var settings = new InMemorySettingsStore();
        var bus = new ChannelEventBus();
        var manager = new ActivityManager(settings, NullLogger<ActivityManager>.Instance);
        using var processor = new EventProcessor(bus, manager, NullLogger<EventProcessor>.Instance);
        processor.Start();

        using var timers = new TimerService(bus);
        string id = timers.Start(TimeSpan.FromSeconds(30), "Tea");

        await Task.Delay(150);
        var model = manager.GetById(id);
        Assert.NotNull(model);
        Assert.Equal("Tea", model!.Title);

        Assert.True(timers.Pause(id));
        var paused = timers.GetTimers().Single(t => t.TimerId == id);
        Assert.False(paused.IsRunning);

        Assert.True(timers.Resume(id));
        var resumed = timers.GetTimers().Single(t => t.TimerId == id);
        Assert.True(resumed.IsRunning);

        Assert.True(timers.Reset(id));
        Assert.True(timers.Cancel(id));
        await Task.Delay(100);
        Assert.Null(manager.GetById(id));
    }

    [Fact]
    public async Task DownloadService_ReportsProgress_Completion_AndFailure()
    {
        var settings = new InMemorySettingsStore();
        var bus = new ChannelEventBus();
        var manager = new ActivityManager(settings, NullLogger<ActivityManager>.Instance);
        using var processor = new EventProcessor(bus, manager, NullLogger<EventProcessor>.Instance);
        processor.Start();

        using var downloads = new DownloadService(bus, NullLogger<DownloadService>.Instance);
        downloads.ReportExternalProgress("iso", "Win11.iso", 500, 1000, 250, "Test");
        var active = await WaitUntilAsync(() => manager.GetById("download-iso"), a => a is not null && Math.Abs((a.Progress ?? 0) - 0.5) < 0.01);
        Assert.NotNull(active);
        Assert.Equal(0.5, active!.Progress!.Value, 2);

        downloads.ReportExternalProgress("iso", "Win11.iso", 1000, 1000, 250, "Test");
        var completed = await WaitUntilAsync(() => manager.GetById("download-iso"), a => a?.Status == ActivityStatus.Completed);
        Assert.Equal(ActivityStatus.Completed, completed!.Status);

        downloads.ReportFailure("fail-1", "broken.zip", "404 Not Found");
        var failed = await WaitUntilAsync(() => manager.GetById("download-fail-1"), a => a is not null);
        Assert.Equal("broken.zip failed", failed!.Title);
    }

    private static async Task<T?> WaitUntilAsync<T>(Func<T?> getter, Func<T?, bool> predicate, int timeoutMs = 2000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            var value = getter();
            if (predicate(value)) return value;
            await Task.Delay(15);
        }
        return getter();
    }
}
