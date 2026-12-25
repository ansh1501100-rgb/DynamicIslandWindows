using DynamicIsland.Core.Models;

namespace DynamicIsland.Plugins.BuiltIn;

/// <summary>
/// Built-in trusted focus-session plugin demonstrating IIslandActivity extensibility.
/// </summary>
public sealed class FocusSessionPlugin : IIslandActivity
{
    private IIslandPluginContext? _context;
    private bool _active;
    private int _cyclesCompleted;

    public string Id => "builtin.focus-session";
    public string Name => "Focus Session";
    public string Version => "1.0.0";
    public string Author => "DynamicIslandWindows";
    public bool IsTrusted => true;

    public Task InitializeAsync(IIslandPluginContext context, CancellationToken cancellationToken = default)
    {
        _context = context;
        return Task.CompletedTask;
    }

    public Task StartAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task UpdateAsync(CancellationToken cancellationToken = default)
    {
        if (!_active || _context is null) return Task.CompletedTask;

        _context.PublishActivity(new ActivityModel
        {
            Id = Id,
            Type = ActivityType.Custom,
            Title = "Deep Focus",
            Subtitle = $"Session #{_cyclesCompleted + 1} active",
            IconKey = "focus",
            Glyph = "\uE708",
            Priority = 52,
            Status = ActivityStatus.Active,
            IsPersistent = true,
            IsExpandable = true,
            ActivityData = new CustomActivityData(Id, new Dictionary<string, string>
            {
                ["state"] = "active",
                ["cycles"] = _cyclesCompleted.ToString()
            })
        });
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        _active = false;
        _context?.RemoveActivity(Id);
        return Task.CompletedTask;
    }

    public Task InvokeActionAsync(string actionId, CancellationToken cancellationToken = default)
    {
        switch (actionId)
        {
            case "toggle":
                _active = !_active;
                if (_active)
                {
                    return UpdateAsync(cancellationToken);
                }
                _cyclesCompleted++;
                _context?.RemoveActivity(Id);
                break;
            case "stop":
                _active = false;
                _context?.RemoveActivity(Id);
                break;
        }
        return Task.CompletedTask;
    }

    public PluginViewDescriptor GetCompactView() => new(
        Title: _active ? "Deep Focus" : "Focus Ready",
        Subtitle: _active ? $"Cycle #{_cyclesCompleted + 1}" : "Idle",
        Glyph: "\uE708");

    public PluginViewDescriptor GetExpandedView() => new(
        Title: _active ? "Deep Focus Mode" : "Focus Session",
        Subtitle: _active ? "Distraction-minimized work session" : "Start a focus session anytime",
        Glyph: "\uE708",
        Actions:
        [
            new PluginActionDescriptor("toggle", _active ? "End Focus" : "Start Focus", "\uE768")
        ]);
}
