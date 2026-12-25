using System.Runtime.InteropServices;
using DynamicIsland.Platform.Interop;
using Microsoft.Win32;

namespace DynamicIsland.Platform.Services;

/// <summary>
/// Detects Windows 10 vs Windows 11 capabilities, display refresh rate, and OS animation/theme preferences.
/// </summary>
public static class WindowsVersionInfo
{
    public static Version OsVersion => Environment.OSVersion.Version;

    public static int BuildNumber => OsVersion.Build;

    public static bool IsWindows11 => BuildNumber >= 22000;

    public static bool IsWindows10Supported => BuildNumber >= 19041;

    public static bool SupportsDwmRoundedCorners => BuildNumber >= 22000;

    public static bool SupportsImmersiveDarkMode => BuildNumber >= 19041;

    public static bool IsOsReducedMotionEnabled()
    {
        try
        {
            if (NativeMethods.SystemParametersInfo(NativeMethods.SPI_GETCLIENTAREAANIMATION, 0, out bool enabled, 0))
            {
                return !enabled;
            }
        }
        catch
        {
            // Ignore platform query failure.
        }
        return false;
    }

    public static int GetPrimaryRefreshRateHz()
    {
        try
        {
            var devMode = new NativeMethods.DEVMODE
            {
                dmSize = (short)Marshal.SizeOf<NativeMethods.DEVMODE>()
            };
            if (NativeMethods.EnumDisplaySettings(null, NativeMethods.ENUM_CURRENT_SETTINGS, ref devMode) &&
                devMode.dmDisplayFrequency > 0)
            {
                return devMode.dmDisplayFrequency;
            }
        }
        catch
        {
            // Fallback to standard 60Hz.
        }
        return 60;
    }

    public static bool IsAppsLightThemeEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int value)
            {
                return value == 1;
            }
        }
        catch
        {
            // Default to dark.
        }
        return false;
    }
}
