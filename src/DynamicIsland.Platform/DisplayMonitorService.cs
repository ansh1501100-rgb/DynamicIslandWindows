using System.Runtime.InteropServices;
using DynamicIsland.Core.Design;
using DynamicIsland.Core.Interfaces;
using DynamicIsland.Core.Models;
using DynamicIsland.Platform.Interop;

namespace DynamicIsland.Platform.Services;

/// <summary>
/// Enumerates connected displays, queries per-monitor DPI, and calculates DPI-aware capsule geometry.
/// </summary>
public sealed class DisplayMonitorService : IDisplayMonitorService
{
    private const uint MonitorInfoPrimaryFlag = 1;
    private const int MdtEffectiveDpi = 0;

    public IReadOnlyList<DisplayBounds> GetDisplays()
    {
        var list = new List<DisplayBounds>();
        NativeMethods.MonitorEnumProc callback = (nint hMonitor, nint _, ref NativeMethods.RECT _, nint _) =>
        {
            var info = new NativeMethods.MONITORINFOEX
            {
                cbSize = Marshal.SizeOf<NativeMethods.MONITORINFOEX>()
            };

            if (NativeMethods.GetMonitorInfo(hMonitor, ref info))
            {
                uint dpi = 96;
                try
                {
                    if (NativeMethods.GetDpiForMonitor(hMonitor, MdtEffectiveDpi, out uint dpiX, out _) == 0 && dpiX > 0)
                    {
                        dpi = dpiX;
                    }
                }
                catch
                {
                    dpi = 96;
                }

                var isPrimary = (info.dwFlags & MonitorInfoPrimaryFlag) != 0;
                var deviceId = string.IsNullOrWhiteSpace(info.szDevice)
                    ? $"DISPLAY-{list.Count + 1}"
                    : info.szDevice.TrimEnd('\0');

                list.Add(new DisplayBounds(
                    DeviceId: deviceId,
                    FriendlyName: isPrimary ? $"{deviceId} (Primary)" : deviceId,
                    IsPrimary: isPrimary,
                    PixelX: info.rcMonitor.Left,
                    PixelY: info.rcMonitor.Top,
                    PixelWidth: Math.Max(1, info.rcMonitor.Right - info.rcMonitor.Left),
                    PixelHeight: Math.Max(1, info.rcMonitor.Bottom - info.rcMonitor.Top),
                    WorkAreaX: info.rcWork.Left,
                    WorkAreaY: info.rcWork.Top,
                    WorkAreaWidth: Math.Max(1, info.rcWork.Right - info.rcWork.Left),
                    WorkAreaHeight: Math.Max(1, info.rcWork.Bottom - info.rcWork.Top),
                    Dpi: dpi));
            }

            return true;
        };

        NativeMethods.EnumDisplayMonitors(nint.Zero, nint.Zero, callback, nint.Zero);

        if (list.Count == 0)
        {
            list.Add(new DisplayBounds(
                "PRIMARY",
                "Primary Display",
                true,
                0,
                0,
                1920,
                1080,
                0,
                0,
                1920,
                1032,
                96));
        }

        return list;
    }

    public DisplayBounds GetTargetDisplay(string? preferredDeviceId)
    {
        var displays = GetDisplays();
        if (!string.IsNullOrWhiteSpace(preferredDeviceId))
        {
            var match = displays.FirstOrDefault(d =>
                string.Equals(d.DeviceId, preferredDeviceId, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                return match;
            }
        }

        return displays.FirstOrDefault(d => d.IsPrimary) ?? displays[0];
    }

    public CapsuleGeometry ComputeGeometry(
        PresentationState presentation,
        DisplayBounds display,
        AppSettings settings,
        int secondaryCount)
    {
        double scale = display.Dpi / 96.0;
        double dipWorkWidth = display.WorkAreaWidth / scale;
        double dipWorkX = display.WorkAreaX / scale;
        double dipWorkY = display.WorkAreaY / scale;

        var appearance = settings.Appearance;
        var general = settings.General;

        double secondaryExtraWidth = secondaryCount > 0 && presentation == PresentationState.Compact
            ? Math.Min(2, secondaryCount) * (DesignTokens.Dimensions.SecondaryPillWidth + DesignTokens.Spacing.MultiActivitySplitGap)
            : 0;

        (double width, double height, double radius, double opacity, double contentOpacity, double contentScale) =
            presentation switch
            {
                PresentationState.Hidden => (
                    DesignTokens.Dimensions.HiddenWidth,
                    DesignTokens.Dimensions.HiddenHeight,
                    DesignTokens.Radii.CompactCornerRadius,
                    0.0,
                    0.0,
                    0.90),
                PresentationState.Minimal => (
                    Math.Max(DesignTokens.Dimensions.MinimalWidth, 72 + Math.Max(1, secondaryCount) * 34),
                    DesignTokens.Dimensions.MinimalHeight,
                    DesignTokens.Radii.MinimalCornerRadius,
                    appearance.Opacity,
                    1.0,
                    1.0),
                PresentationState.Expanded => (
                    Math.Min(appearance.ExpandedWidth, Math.Max(320, dipWorkWidth - 48)),
                    appearance.ExpandedHeight,
                    appearance.ExpandedCornerRadius,
                    appearance.Opacity,
                    1.0,
                    1.0),
                PresentationState.TemporaryNotification => (
                    Math.Min(DesignTokens.Dimensions.NotificationWidth, Math.Max(280, dipWorkWidth - 48)),
                    DesignTokens.Dimensions.NotificationHeight,
                    DesignTokens.Radii.NotificationCornerRadius,
                    appearance.Opacity,
                    1.0,
                    1.0),
                _ => (
                    Math.Min(appearance.CompactWidth + secondaryExtraWidth, Math.Max(190, dipWorkWidth - 48)),
                    appearance.CompactHeight,
                    DesignTokens.Radii.CompactCornerRadius,
                    appearance.Opacity,
                    1.0,
                    1.0)
            };

        double topY = dipWorkY + Math.Max(4, general.CustomOffsetY);
        if (presentation == PresentationState.Hidden)
        {
            topY -= 10;
        }

        double posX = general.PositionPreset switch
        {
            IslandPositionPreset.TopLeft => dipWorkX + 20,
            IslandPositionPreset.TopRight => dipWorkX + dipWorkWidth - width - 20,
            IslandPositionPreset.Custom => Math.Clamp(
                dipWorkX + (dipWorkWidth - width) / 2.0 + general.CustomOffsetX,
                dipWorkX + 8,
                dipWorkX + dipWorkWidth - width - 8),
            _ => dipWorkX + (dipWorkWidth - width) / 2.0
        };

        return new CapsuleGeometry(
            Width: width,
            Height: height,
            PositionX: posX,
            PositionY: topY,
            CornerRadius: radius,
            Opacity: opacity,
            ContentOpacity: contentOpacity,
            ContentScale: contentScale);
    }
}
