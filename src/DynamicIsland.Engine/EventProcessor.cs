using DynamicIsland.Core.Interfaces;
using DynamicIsland.Core.Models;
using Microsoft.Extensions.Logging;

namespace DynamicIsland.Engine;

/// <summary>
/// Consumes normalized platform events from ChannelEventBus and routes them to ActivityManager.
/// </summary>
public sealed class EventProcessor : IDisposable
{
    private readonly IActivityEventBus _bus;
    private readonly IActivityManager _activityManager;
    private readonly ILogger<EventProcessor> _logger;
    private CancellationTokenSource? _cts;
    private Task? _pumpTask;
    private Timer? _sweepTimer;

    public EventProcessor(
        IActivityEventBus bus,
        IActivityManager activityManager,
        ILogger<EventProcessor> logger)
    {
        _bus = bus;
        _activityManager = activityManager;
        _logger = logger;
    }

    public void Start()
    {
        if (_pumpTask is not null) return;
        _cts = new CancellationTokenSource();
        _pumpTask = Task.Run(() => ProcessLoopAsync(_cts.Token));
        _sweepTimer = new Timer(_ => _bus.TryPublish(new ActivityEvent(ActivityEventKind.ExpireSweep, null)), null, 1000, 1000);
    }

    private async Task ProcessLoopAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var evt in _bus.ReadAllAsync(ct).ConfigureAwait(false))
            {
                try
                {
                    Dispatch(evt);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error processing activity event {Kind} for {TargetId}", evt.Kind, evt.TargetActivityId);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Expected during shutdown.
        }
    }

    private void Dispatch(ActivityEvent evt)
    {
        switch (evt.Kind)
        {
            case ActivityEventKind.Upsert when evt.Activity is not null:
                _activityManager.Upsert(evt.Activity);
                break;
            case ActivityEventKind.Complete when !string.IsNullOrEmpty(evt.TargetActivityId):
                _activityManager.Complete(evt.TargetActivityId);
                break;
            case ActivityEventKind.Suspend when !string.IsNullOrEmpty(evt.TargetActivityId):
                _activityManager.Suspend(evt.TargetActivityId);
                break;
            case ActivityEventKind.Restore when !string.IsNullOrEmpty(evt.TargetActivityId):
                _activityManager.Restore(evt.TargetActivityId);
                break;
            case ActivityEventKind.Dismiss when !string.IsNullOrEmpty(evt.TargetActivityId):
                _activityManager.Dismiss(evt.TargetActivityId);
                break;
            case ActivityEventKind.Remove when !string.IsNullOrEmpty(evt.TargetActivityId):
                _activityManager.Remove(evt.TargetActivityId);
                break;
            case ActivityEventKind.ExpireSweep:
                _activityManager.SweepExpired(DateTimeOffset.UtcNow);
                break;
        }
    }

    public void Dispose()
    {
        _sweepTimer?.Dispose();
        _cts?.Cancel();
        try
        {
            _pumpTask?.Wait(TimeSpan.FromSeconds(1));
        }
        catch
        {
            // Ignore shutdown wait issues.
        }
        _cts?.Dispose();
    }
}
