using System.Threading.Channels;
using DynamicIsland.Core.Interfaces;
using DynamicIsland.Core.Models;

namespace DynamicIsland.Engine;

/// <summary>
/// High-throughput, backpressure-safe event bus backed by System.Threading.Channels.
/// </summary>
public sealed class ChannelEventBus : IActivityEventBus
{
    private readonly Channel<ActivityEvent> _channel;

    public ChannelEventBus(int capacity = 512)
    {
        _channel = Channel.CreateBounded<ActivityEvent>(new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false
        });
    }

    public ValueTask PublishAsync(ActivityEvent activityEvent, CancellationToken cancellationToken = default)
        => _channel.Writer.WriteAsync(activityEvent, cancellationToken);

    public bool TryPublish(ActivityEvent activityEvent)
        => _channel.Writer.TryWrite(activityEvent);

    public IAsyncEnumerable<ActivityEvent> ReadAllAsync(CancellationToken cancellationToken)
        => _channel.Reader.ReadAllAsync(cancellationToken);
}
