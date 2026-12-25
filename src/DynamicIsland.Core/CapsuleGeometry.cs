namespace DynamicIsland.Core.Models;

/// <summary>
/// Centralized geometry model animated coherently by the Composition animation engine.
/// </summary>
public readonly record struct CapsuleGeometry(
    double Width,
    double Height,
    double PositionX,
    double PositionY,
    double CornerRadius,
    double Opacity,
    double ContentOpacity,
    double ContentScale)
{
    public static CapsuleGeometry Hidden(double centerX, double topY) => new(
        Width: Design.DesignTokens.Dimensions.HiddenWidth,
        Height: Design.DesignTokens.Dimensions.HiddenHeight,
        PositionX: centerX - Design.DesignTokens.Dimensions.HiddenWidth / 2.0,
        PositionY: topY - 12.0,
        CornerRadius: Design.DesignTokens.Radii.CompactCornerRadius,
        Opacity: 0.0,
        ContentOpacity: 0.0,
        ContentScale: 0.90);

    public static CapsuleGeometry Lerp(CapsuleGeometry from, CapsuleGeometry to, double t)
    {
        t = Math.Clamp(t, 0.0, 1.0);
        return new CapsuleGeometry(
            Width: from.Width + (to.Width - from.Width) * t,
            Height: from.Height + (to.Height - from.Height) * t,
            PositionX: from.PositionX + (to.PositionX - from.PositionX) * t,
            PositionY: from.PositionY + (to.PositionY - from.PositionY) * t,
            CornerRadius: from.CornerRadius + (to.CornerRadius - from.CornerRadius) * t,
            Opacity: from.Opacity + (to.Opacity - from.Opacity) * t,
            ContentOpacity: from.ContentOpacity + (to.ContentOpacity - from.ContentOpacity) * t,
            ContentScale: from.ContentScale + (to.ContentScale - from.ContentScale) * t);
    }
}
