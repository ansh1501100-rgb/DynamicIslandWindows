using DynamicIsland.Core.Interfaces;
using DynamicIsland.Core.Models;
using Microsoft.Extensions.Logging;
using Windows.Media.Control;

namespace DynamicIsland.Integrations;

/// <summary>
/// Integrates with Windows Global System Media Transport Controls (GSMTC) for media metadata,
/// artwork caching, timeline progress, multi-session selection, and transport controls.
/// </summary>
public sealed class GsmtcMediaIntegration : IMediaController
{
    private const string ActivityId = "media-gsmtc-active";

    private readonly IActivityEventBus _eventBus;
    private readonly ISettingsStore _settingsStore;
    private readonly ILogger<GsmtcMediaIntegration> _logger;
    private readonly ArtworkCache _artworkCache = new(24);
    private readonly SemaphoreSlim _refreshGate = new(1, 1);

    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _hookedSession;
    private CancellationTokenSource? _cts;
    private Timer? _timelineTimer;
    private bool _isPlaying;
    private bool _disposed;

    public string Name => "Windows GSMTC Media";

    public GsmtcMediaIntegration(
        IActivityEventBus eventBus,
        ISettingsStore settingsStore,
        ILogger<GsmtcMediaIntegration> logger)
    {
        _eventBus = eventBus;
        _settingsStore = settingsStore;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (!_settingsStore.Current.Activities.EnableMusic) return;

        _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        try
        {
            _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask(_cts.Token).ConfigureAwait(false);
            _manager.CurrentSessionChanged += OnSessionsChanged;
            _manager.SessionsChanged += OnSessionsChanged;
            _timelineTimer = new Timer(_ => _ = RefreshAsync(), null, 1000, 1000);
            await RefreshAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "GSMTC media session manager is unavailable on this environment.");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        _timelineTimer?.Dispose();
        _timelineTimer = null;

        if (_manager is not null)
        {
            _manager.CurrentSessionChanged -= OnSessionsChanged;
            _manager.SessionsChanged -= OnSessionsChanged;
        }

        UnhookSession();
        _cts?.Cancel();
        _eventBus.TryPublish(new ActivityEvent(ActivityEventKind.Remove, null, ActivityId, Name));
        return Task.CompletedTask;
    }

    public async Task PlayPauseAsync(CancellationToken cancellationToken = default)
    {
        var session = SelectBestSession();
        if (session is null) return;
        try
        {
            await session.TryTogglePlayPauseAsync().AsTask(cancellationToken).ConfigureAwait(false);
            await RefreshAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Play/Pause command failed.");
        }
    }

    public async Task NextTrackAsync(CancellationToken cancellationToken = default)
    {
        var session = SelectBestSession();
        if (session is null) return;
        try
        {
            await session.TrySkipNextAsync().AsTask(cancellationToken).ConfigureAwait(false);
            await RefreshAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Next track command failed.");
        }
    }

    public async Task PreviousTrackAsync(CancellationToken cancellationToken = default)
    {
        var session = SelectBestSession();
        if (session is null) return;
        try
        {
            await session.TrySkipPreviousAsync().AsTask(cancellationToken).ConfigureAwait(false);
            await RefreshAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Previous track command failed.");
        }
    }

    private void OnSessionsChanged(GlobalSystemMediaTransportControlsSessionManager sender, object args)
    {
        _ = RefreshAsync();
    }

    private void OnSessionUpdated(GlobalSystemMediaTransportControlsSession sender, object args)
    {
        _ = RefreshAsync();
    }

    private GlobalSystemMediaTransportControlsSession? SelectBestSession()
    {
        if (_manager is null) return null;
        try
        {
            var current = _manager.GetCurrentSession();
            if (current is not null &&
                current.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
            {
                return current;
            }

            var all = _manager.GetSessions();
            var playing = all.FirstOrDefault(s =>
                s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing);
            return playing ?? current ?? all.FirstOrDefault();
        }
        catch
        {
            return null;
        }
    }

    private void HookSession(GlobalSystemMediaTransportControlsSession? session)
    {
        if (ReferenceEquals(_hookedSession, session)) return;
        UnhookSession();
        _hookedSession = session;
        if (_hookedSession is not null)
        {
            _hookedSession.MediaPropertiesChanged += OnSessionUpdated;
            _hookedSession.PlaybackInfoChanged += OnSessionUpdated;
            _hookedSession.TimelinePropertiesChanged += OnSessionUpdated;
        }
    }

    private void UnhookSession()
    {
        if (_hookedSession is null) return;
        _hookedSession.MediaPropertiesChanged -= OnSessionUpdated;
        _hookedSession.PlaybackInfoChanged -= OnSessionUpdated;
        _hookedSession.TimelinePropertiesChanged -= OnSessionUpdated;
        _hookedSession = null;
    }

    private async Task RefreshAsync()
    {
        if (_disposed || !_settingsStore.Current.Activities.EnableMusic || _manager is null)
        {
            return;
        }

        if (!await _refreshGate.WaitAsync(0).ConfigureAwait(false))
        {
            return;
        }

        try
        {
            var session = SelectBestSession();
            HookSession(session);

            if (session is null)
            {
                _isPlaying = false;
                _eventBus.TryPublish(new ActivityEvent(ActivityEventKind.Remove, null, ActivityId, Name));
                return;
            }

            var ct = _cts?.Token ?? CancellationToken.None;
            var props = await session.TryGetMediaPropertiesAsync().AsTask(ct).ConfigureAwait(false);
            var playback = session.GetPlaybackInfo();
            var timeline = session.GetTimelineProperties();

            bool isPlaying = playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            _isPlaying = isPlaying;

            var title = string.IsNullOrWhiteSpace(props.Title) ? "Now Playing" : props.Title.Trim();
            var artist = string.IsNullOrWhiteSpace(props.Artist) ? session.SourceAppUserModelId : props.Artist.Trim();
            var album = props.AlbumTitle ?? string.Empty;

            var cacheKey = $"{session.SourceAppUserModelId}:{title}:{artist}:{album}";
            var (artBytes, artHash) = await _artworkCache.LoadOrGetAsync(cacheKey, props.Thumbnail, ct).ConfigureAwait(false);

            var duration = timeline.EndTime > timeline.StartTime
                ? timeline.EndTime - timeline.StartTime
                : TimeSpan.Zero;

            var position = timeline.Position >= timeline.StartTime
                ? timeline.Position - timeline.StartTime
                : TimeSpan.Zero;

            if (isPlaying && timeline.LastUpdatedTime != default)
            {
                var elapsed = DateTimeOffset.UtcNow - timeline.LastUpdatedTime;
                if (elapsed > TimeSpan.Zero && elapsed < TimeSpan.FromMinutes(15))
                {
                    position += elapsed;
                }
            }

            if (duration > TimeSpan.Zero && position > duration)
            {
                position = duration;
            }

            double? progress = duration.TotalSeconds > 0.5
                ? Math.Clamp(position.TotalSeconds / duration.TotalSeconds, 0.0, 1.0)
                : null;

            var controls = playback.Controls;
            var model = new ActivityModel
            {
                Id = ActivityId,
                Type = ActivityType.Music,
                Title = title,
                Subtitle = string.IsNullOrWhiteSpace(artist) ? album : artist,
                IconKey = "music",
                Glyph = isPlaying ? "\uE769" : "\uE768",
                Priority = isPlaying ? 75 : 55,
                Progress = progress,
                Status = ActivityStatus.Active,
                IsPersistent = true,
                IsExpandable = true,
                ActivityData = new MusicActivityData(
                    TrackTitle: title,
                    Artist: artist,
                    Album: album,
                    IsPlaying: isPlaying,
                    Position: position,
                    Duration: duration,
                    ArtworkBytes: artBytes,
                    ArtworkHash: artHash,
                    SourceAppId: session.SourceAppUserModelId,
                    CanPlayPause: controls.IsPauseEnabled || controls.IsPlayEnabled,
                    CanNext: controls.IsNextEnabled,
                    CanPrevious: controls.IsPreviousEnabled)
            };

            _eventBus.TryPublish(new ActivityEvent(ActivityEventKind.Upsert, model, ActivityId, Name));
        }
        catch (OperationCanceledException)
        {
            // Expected on cancellation.
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed to read GSMTC media properties.");
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _ = StopAsync();
        _cts?.Dispose();
        _refreshGate.Dispose();
    }
}
