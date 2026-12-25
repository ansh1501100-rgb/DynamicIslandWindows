using DynamicIsland.Core.Interfaces;
using DynamicIsland.Core.Models;

namespace DynamicIsland.Activities;

/// <summary>
/// Generates realistic simulated activities (music, timer, download progress, notifications)
/// so every Island state and interaction can be demonstrated without external apps running.
/// </summary>
public sealed class DemoActivityService : IDemoModeService
{
    private readonly IActivityEventBus _eventBus;
    private readonly ITimerService _timerService;
    private readonly IDownloadService _downloadService;
    private readonly INotificationAdapter _notificationAdapter;
    private Timer? _tickTimer;
    private int _step;
    private string? _demoTimerId;
    private long _demoDownloadReceived;
    private const long DemoDownloadTotal = 24_000_000;
    private bool _running;

    public bool IsRunning => _running;

    public DemoActivityService(
        IActivityEventBus eventBus,
        ITimerService timerService,
        IDownloadService downloadService,
        INotificationAdapter notificationAdapter)
    {
        _eventBus = eventBus;
        _timerService = timerService;
        _downloadService = downloadService;
        _notificationAdapter = notificationAdapter;
    }

    public void Start()
    {
        if (_running) return;
        _running = true;
        _step = 0;
        _demoDownloadReceived = 2_400_000;
        _demoTimerId = _timerService.Start(TimeSpan.FromMinutes(3), "Demo Focus");
        PublishDemoMusic(TimeSpan.FromSeconds(42));
        _downloadService.ReportExternalProgress("demo-pkg", "WindowsAppSDK-Update.msix", _demoDownloadReceived, DemoDownloadTotal, 2_800_000, "Demo Mode");
        _tickTimer = new Timer(_ => Tick(), null, 1000, 1000);
    }

    public void Stop()
    {
        if (!_running) return;
        _running = false;
        _tickTimer?.Dispose();
        _tickTimer = null;

        _eventBus.TryPublish(new ActivityEvent(ActivityEventKind.Remove, null, "demo-music", nameof(DemoActivityService)));
        _downloadService.Remove("demo-pkg");
        if (!string.IsNullOrEmpty(_demoTimerId))
        {
            _timerService.Cancel(_demoTimerId);
            _demoTimerId = null;
        }
    }

    public void TriggerSampleNotification()
    {
        _notificationAdapter.PublishAppNotification(
            appName: "Teams",
            title: "Design Review Starting",
            body: "Engineering sync starts in 5 minutes",
            groupKey: "calendar");
    }

    public void StartSampleDownload()
    {
        _demoDownloadReceived = 1_200_000;
        _downloadService.ReportExternalProgress("sample-zip", "DynamicIsland-Bundle.zip", _demoDownloadReceived, 18_000_000, 3_200_000, "Demo Download");
    }

    private void Tick()
    {
        if (!_running) return;
        _step++;

        var trackPos = TimeSpan.FromSeconds((42 + _step) % 214);
        PublishDemoMusic(trackPos);

        if (_demoDownloadReceived < DemoDownloadTotal)
        {
            _demoDownloadReceived = Math.Min(DemoDownloadTotal, _demoDownloadReceived + 2_200_000);
            _downloadService.ReportExternalProgress(
                "demo-pkg",
                "WindowsAppSDK-Update.msix",
                _demoDownloadReceived,
                DemoDownloadTotal,
                2_200_000,
                "Demo Mode");
        }

        if (_step % 15 == 5)
        {
            TriggerSampleNotification();
        }
    }

    private void PublishDemoMusic(TimeSpan pos)
    {
        var duration = TimeSpan.FromSeconds(214);
        var model = new ActivityModel
        {
            Id = "demo-music",
            Type = ActivityType.Music,
            Title = "Midnight City (Demo)",
            Subtitle = "M83 · Hurry Up, We're Dreaming",
            IconKey = "music",
            Glyph = "\uE8D6",
            Priority = 72,
            Progress = pos.TotalSeconds / duration.TotalSeconds,
            Status = ActivityStatus.Active,
            IsPersistent = true,
            IsExpandable = true,
            ActivityData = new MusicActivityData(
                TrackTitle: "Midnight City (Demo)",
                Artist: "M83",
                Album: "Hurry Up, We're Dreaming",
                IsPlaying: true,
                Position: pos,
                Duration: duration,
                ArtworkBytes: null,
                ArtworkHash: null,
                SourceAppId: "DemoPlayer",
                CanPlayPause: true,
                CanNext: true,
                CanPrevious: true)
        };
        _eventBus.TryPublish(new ActivityEvent(ActivityEventKind.Upsert, model, model.Id, nameof(DemoActivityService)));
    }

    public void Dispose()
    {
        Stop();
    }
}
