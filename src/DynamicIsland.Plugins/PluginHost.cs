using System.Collections.Concurrent;
using DynamicIsland.Core.Interfaces;
using DynamicIsland.Core.Models;
using Microsoft.Extensions.Logging;

namespace DynamicIsland.Plugins;

/// <summary>
/// Validates, hosts, and isolates activity plugins so untrusted or faulting plugins cannot crash the Island.
/// </summary>
public sealed class PluginHost : IAsyncDisposable, IDisposable
{
    private sealed class PluginContextAdapter(IActivityEventBus eventBus) : IIslandPluginContext
    {
        public void PublishActivity(ActivityModel activity)
        {
            eventBus.TryPublish(new ActivityEvent(ActivityEventKind.Upsert, activity, activity.Id, "Plugin"));
        }

        public void RemoveActivity(string activityId)
        {
            eventBus.TryPublish(new ActivityEvent(ActivityEventKind.Remove, null, activityId, "Plugin"));
        }
    }

    private readonly ConcurrentDictionary<string, IIslandActivity> _plugins = new(StringComparer.OrdinalIgnoreCase);
    private readonly IIslandPluginContext _context;
    private readonly ILogger<PluginHost> _logger;

    public PluginHost(IActivityEventBus eventBus, ILogger<PluginHost> logger)
    {
        _context = new PluginContextAdapter(eventBus);
        _logger = logger;
    }

    public IReadOnlyCollection<IIslandActivity> RegisteredPlugins => _plugins.Values.ToArray();

    public bool TryRegister(IIslandActivity plugin, out string? validationError)
    {
        if (plugin is null)
        {
            validationError = "Plugin instance cannot be null.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(plugin.Id) || plugin.Id.Length > 64 || plugin.Id.Any(c => !char.IsLetterOrDigit(c) && c is not '.' and not '-' and not '_'))
        {
            validationError = "Plugin Id must be 1-64 alphanumeric, '.', '-', or '_' characters.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(plugin.Name))
        {
            validationError = "Plugin Name is required.";
            return false;
        }

        if (!System.Version.TryParse(plugin.Version, out _))
        {
            validationError = "Plugin Version must be a valid semantic/numeric version string.";
            return false;
        }

        if (!plugin.IsTrusted)
        {
            validationError = $"Untrusted plugin '{plugin.Id}' was blocked by security policy.";
            _logger.LogWarning("Blocked untrusted plugin {PluginId} ({Name})", plugin.Id, plugin.Name);
            return false;
        }

        if (!_plugins.TryAdd(plugin.Id, plugin))
        {
            validationError = $"Plugin '{plugin.Id}' is already registered.";
            return false;
        }

        validationError = null;
        return true;
    }

    public async Task InitializeAndStartAllAsync(CancellationToken cancellationToken = default)
    {
        foreach (var plugin in _plugins.Values)
        {
            try
            {
                await plugin.InitializeAsync(_context, cancellationToken).ConfigureAwait(false);
                await plugin.StartAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Plugin {PluginId} failed during startup and was isolated.", plugin.Id);
            }
        }
    }

    public async Task InvokeActionAsync(string pluginId, string actionId, CancellationToken cancellationToken = default)
    {
        if (!_plugins.TryGetValue(pluginId, out var plugin)) return;
        try
        {
            await plugin.InvokeActionAsync(actionId, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Plugin {PluginId} threw while invoking action {ActionId}.", pluginId, actionId);
        }
    }

    public void Dispose()
    {
        DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var plugin in _plugins.Values)
        {
            try
            {
                await plugin.StopAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Plugin {PluginId} threw during shutdown.", plugin.Id);
            }
        }
    }
}
