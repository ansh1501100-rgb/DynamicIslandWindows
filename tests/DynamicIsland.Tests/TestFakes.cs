using DynamicIsland.Core.Interfaces;
using DynamicIsland.Core.Models;

namespace DynamicIsland.Tests;

internal sealed class InMemorySettingsStore : ISettingsStore
{
    public event EventHandler<AppSettings>? SettingsChanged;
    public AppSettings Current { get; private set; } = new();

    public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(Current.Clone());

    public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        Current = settings.Clone();
        Current.Sanitize();
        SettingsChanged?.Invoke(this, Current.Clone());
        return Task.CompletedTask;
    }

    public Task ResetToDefaultsAsync(CancellationToken cancellationToken = default)
        => SaveAsync(new AppSettings(), cancellationToken);
}

internal sealed class StubDisplayMonitorService : IDisplayMonitorService
{
    private readonly List<DisplayBounds> _displays;

    public StubDisplayMonitorService(params DisplayBounds[] displays)
    {
        _displays = displays.Length > 0
            ? displays.ToList()
            :
            [
                new DisplayBounds("DISPLAY1", "Primary", true, 0, 0, 1920, 1080, 0, 0, 1920, 1032, 96)
            ];
    }

    public IReadOnlyList<DisplayBounds> GetDisplays() => _displays;

    public DisplayBounds GetTargetDisplay(string? preferredDeviceId)
    {
        if (!string.IsNullOrWhiteSpace(preferredDeviceId))
        {
            var found = _displays.FirstOrDefault(d => d.DeviceId == preferredDeviceId);
            if (found is not null) return found;
        }
        return _displays.FirstOrDefault(d => d.IsPrimary) ?? _displays[0];
    }

    public CapsuleGeometry ComputeGeometry(PresentationState presentation, DisplayBounds display, AppSettings settings, int secondaryCount)
    {
        double scale = display.Dpi / 96.0;
        double workW = display.WorkAreaWidth / scale;
        double workX = display.WorkAreaX / scale;
        double workY = display.WorkAreaY / scale;

        double w = presentation switch
        {
            PresentationState.Expanded => settings.Appearance.ExpandedWidth,
            PresentationState.TemporaryNotification => 340,
            PresentationState.Minimal => 144,
            PresentationState.Hidden => 120,
            _ => settings.Appearance.CompactWidth + (secondaryCount * 54)
        };
        double h = presentation switch
        {
            PresentationState.Expanded => settings.Appearance.ExpandedHeight,
            PresentationState.TemporaryNotification => 68,
            PresentationState.Minimal => 40,
            PresentationState.Hidden => 32,
            _ => settings.Appearance.CompactHeight
        };

        return new CapsuleGeometry(w, h, workX + (workW - w) / 2.0, workY + 10, presentation == PresentationState.Expanded ? 28 : 24, presentation == PresentationState.Hidden ? 0 : 1, presentation == PresentationState.Hidden ? 0 : 1, 1);
    }
}
