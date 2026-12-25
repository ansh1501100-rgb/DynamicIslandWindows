using DynamicIsland.Core.Models;

namespace DynamicIsland.Plugins;

public sealed record PluginActionDescriptor(
    string ActionId,
    string Label,
    string IconGlyph);

public sealed record PluginViewDescriptor(
    string Title,
    string Subtitle,
    string Glyph,
    double? Progress = null,
    IReadOnlyList<PluginActionDescriptor>? Actions = null);

public interface IIslandPluginContext
{
    void PublishActivity(ActivityModel activity);
    void RemoveActivity(string activityId);
}

/// <summary>
/// Modular activity plugin contract allowing third-party or built-in extensions
/// without coupling directly to the WinUI rendering engine.
/// </summary>
public interface IIslandActivity
{
    string Id { get; }
    string Name { get; }
    string Version { get; }
    string Author { get; }
    bool IsTrusted { get; }

    Task InitializeAsync(IIslandPluginContext context, CancellationToken cancellationToken = default);
    Task StartAsync(CancellationToken cancellationToken = default);
    Task UpdateAsync(CancellationToken cancellationToken = default);
    Task StopAsync(CancellationToken cancellationToken = default);
    Task InvokeActionAsync(string actionId, CancellationToken cancellationToken = default);

    PluginViewDescriptor GetCompactView();
    PluginViewDescriptor GetExpandedView();
}
