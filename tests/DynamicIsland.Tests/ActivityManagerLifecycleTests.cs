using DynamicIsland.Core.Models;
using DynamicIsland.Engine;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace DynamicIsland.Tests;

public sealed class ActivityManagerLifecycleTests
{
    [Fact]
    public void Lifecycle_Transitions_And_Deduplication_Work()
    {
        var settings = new InMemorySettingsStore();
        var manager = new ActivityManager(settings, NullLogger<ActivityManager>.Instance);

        var first = new ActivityModel
        {
            Id = "dl-1",
            Type = ActivityType.Download,
            Title = "file.zip",
            DeduplicationKey = "dl:file.zip",
            Priority = 60
        };

        manager.Upsert(first);
        Assert.Equal(ActivityStatus.Active, manager.GetById("dl-1")!.Status);

        // Duplicate key updates existing entry instead of creating a second activity.
        manager.Upsert(new ActivityModel
        {
            Id = "dl-2",
            Type = ActivityType.Download,
            Title = "file.zip (50%)",
            DeduplicationKey = "dl:file.zip",
            Progress = 0.5,
            Priority = 60
        });

        Assert.Single(manager.GetAll());
        Assert.Equal("file.zip (50%)", manager.GetById("dl-1")!.Title);

        manager.Suspend("dl-1");
        Assert.Equal(ActivityStatus.Suspended, manager.GetById("dl-1")!.Status);

        manager.Restore("dl-1");
        Assert.Equal(ActivityStatus.Active, manager.GetById("dl-1")!.Status);

        manager.Complete("dl-1");
        Assert.Equal(ActivityStatus.Completed, manager.GetById("dl-1")!.Status);

        manager.Dismiss("dl-1");
        Assert.Null(manager.GetById("dl-1"));
        Assert.Empty(manager.GetAll());
    }

    [Fact]
    public void ExpirationSweep_RemovesExpiredActivities()
    {
        var settings = new InMemorySettingsStore();
        var manager = new ActivityManager(settings, NullLogger<ActivityManager>.Instance);
        var now = DateTimeOffset.UtcNow;

        manager.Upsert(new ActivityModel
        {
            Id = "n-1",
            Type = ActivityType.Notification,
            Title = "Alert",
            ExpiresAt = now.AddSeconds(5)
        });
        manager.Upsert(new ActivityModel
        {
            Id = "m-1",
            Type = ActivityType.Music,
            Title = "Track",
            IsPersistent = true
        });

        manager.SweepExpired(now.AddSeconds(10));

        Assert.Null(manager.GetById("n-1"));
        Assert.NotNull(manager.GetById("m-1"));
    }
}
