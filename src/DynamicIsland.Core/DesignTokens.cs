namespace DynamicIsland.Core.Design;

/// <summary>
/// Centralized design-token system for colors, typography, spacing, radii, shadows, timings, and dimensions.
/// Avoids scattering hardcoded UI values across views and services.
/// </summary>
public static class DesignTokens
{
    public static class Colors
    {
        public const string CapsuleBackgroundHex = "#FF060608";
        public const string CapsuleElevatedSurfaceHex = "#1AFFFFFF";
        public const string CapsuleSubtleBorderHex = "#1FFFFFFF";
        public const string PrimaryTextHex = "#FFFFFFFF";
        public const string SecondaryTextHex = "#FFB0B3BC";
        public const string MutedTextHex = "#FF7A7E8A";
        public const string DefaultAccentHex = "#FF4F9CFF";
        public const string SuccessHex = "#FF34D399";
        public const string WarningHex = "#FFFBBF24";
        public const string DangerHex = "#FFF87171";
        public const string ProgressTrackHex = "#33FFFFFF";
    }

    public static class Typography
    {
        public const string PrimaryFontFamily = "Segoe UI Variable";
        public const string FallbackFontFamily = "Segoe UI";
        public const double CompactTitleSize = 13.0;
        public const double CompactSubtitleSize = 11.0;
        public const double ExpandedTitleSize = 16.0;
        public const double ExpandedSubtitleSize = 13.0;
        public const double CaptionSize = 11.0;
        public const double BadgeSize = 10.5;
    }

    public static class Spacing
    {
        public const double CompactHorizontalPadding = 14.0;
        public const double CompactVerticalPadding = 8.0;
        public const double CompactElementGap = 10.0;
        public const double ExpandedPadding = 18.0;
        public const double ExpandedSectionGap = 12.0;
        public const double MinimalGap = 6.0;
        public const double ScreenTopMargin = 10.0;
        public const double MultiActivitySplitGap = 8.0;
    }

    public static class Radii
    {
        public const double CapsulePill = 999.0;
        public const double CompactCornerRadius = 24.0;
        public const double ExpandedCornerRadius = 28.0;
        public const double NotificationCornerRadius = 26.0;
        public const double MinimalCornerRadius = 20.0;
        public const double ArtworkSmall = 8.0;
        public const double ArtworkLarge = 14.0;
        public const double ControlPill = 16.0;
    }

    public static class Shadows
    {
        public const double CompactBlurRadius = 18.0;
        public const double ExpandedBlurRadius = 32.0;
        public const double CompactOpacity = 0.42;
        public const double ExpandedOpacity = 0.58;
        public const double OffsetY = 6.0;
    }

    public static class Timings
    {
        public const int ExpansionMs = 350;
        public const int CollapseMs = 280;
        public const int ContentFadeMs = 180;
        public const int IconTransitionMs = 220;
        public const int NotificationEntranceMs = 300;
        public const int ProgressTransitionMs = 350;
        public const int HoverScaleMs = 150;
        public const int WaveformBarCycleMs = 640;
    }

    public static class IconSizes
    {
        public const double Compact = 22.0;
        public const double Minimal = 16.0;
        public const double Expanded = 48.0;
        public const double ActionButton = 18.0;
        public const double Badge = 14.0;
    }

    public static class Dimensions
    {
        public const double HiddenWidth = 120.0;
        public const double HiddenHeight = 32.0;

        public const double CompactWidth = 216.0;
        public const double CompactHeight = 48.0;

        public const double MinimalWidth = 144.0;
        public const double MinimalHeight = 40.0;

        public const double ExpandedWidth = 420.0;
        public const double ExpandedHeight = 164.0;

        public const double NotificationWidth = 340.0;
        public const double NotificationHeight = 68.0;

        public const double SecondaryPillWidth = 46.0;
        public const double SecondaryPillHeight = 46.0;

        // Extra margin around capsule inside overlay host window for smooth spring overshoot & shadows.
        public const double HostWindowPadding = 28.0;
    }

    public sealed record ThemePalette(
        string BackgroundTopHex,
        string BackgroundBottomHex,
        string BorderHex,
        string PrimaryTextHex,
        string SecondaryTextHex,
        string AccentHex,
        string SurfaceButtonHex,
        double SpecularHighlightOpacity);

    public static ThemePalette ResolveThemePalette(Models.ThemeMode theme, string customAccentHex)
    {
        var accent = string.IsNullOrWhiteSpace(customAccentHex) ? Colors.DefaultAccentHex : customAccentHex;
        return theme switch
        {
            Models.ThemeMode.FluentMidnight => new ThemePalette(
                "#FF121622", "#FF0A0D14", "#2E7AA8FF", "#FFFFFFFF", "#FFB7C0D1", accent, "#1FFFFFFF", 0.08),
            Models.ThemeMode.HighContrast => new ThemePalette(
                "#FF000000", "#FF000000", "#FFFFFFFF", "#FFFFFFFF", "#FFE5E7EB", "#FFFFFF00", "#33FFFFFF", 0.0),
            Models.ThemeMode.WacOSAqua => new ThemePalette(
                "#FF102B4D", "#FF081426", "#6682C4FF", "#FFFFFFFF", "#FFC7E0FF", "#FF2E9BFF", "#2E82C4FF", 0.28),
            Models.ThemeMode.WacOSMetal => new ThemePalette(
                "#FF464A52", "#FF25282E", "#55D0D5DD", "#FFFFFFFF", "#FFD1D5DB", "#FF60A5FA", "#28FFFFFF", 0.18),
            Models.ThemeMode.WacOSClassic => new ThemePalette(
                "#FFF3F4F6", "#FFDDE1E8", "#FF22252A", "#FF111216", "#FF4B5563", "#FF2563EB", "#18000000", 0.12),
            Models.ThemeMode.WacOSCosmic => new ThemePalette(
                "#FF1B1035", "#FF0A0716", "#55B388FF", "#FFFFFFFF", "#FFD4C6FF", "#FFA855F7", "#26C084FC", 0.22),
            _ => new ThemePalette(
                Colors.CapsuleBackgroundHex, Colors.CapsuleBackgroundHex, "#24FFFFFF",
                Colors.PrimaryTextHex, Colors.SecondaryTextHex, accent, Colors.CapsuleElevatedSurfaceHex, 0.0)
        };
    }
}
