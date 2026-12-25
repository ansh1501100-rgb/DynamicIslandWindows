using System.Diagnostics;
using System.Numerics;
using DynamicIsland.Core.Interfaces;
using DynamicIsland.Core.Models;
using DynamicIsland.Engine;
using DynamicIsland.Platform.Services;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;

namespace DynamicIsland.UI.Animations;

/// <summary>
/// Coordinates Windows Composition animations and vsync-locked spring geometry transitions.
/// Automatically stops rendering ticks when settled to keep idle CPU near 0%.
/// </summary>
public sealed class CompositionAnimationEngine : IDisposable
{
    private readonly ISettingsStore _settingsStore;
    private readonly SpringGeometryInterpolator _interpolator;
    private readonly Action<CapsuleGeometry, bool> _applyGeometryFrame;

    private Compositor? _compositor;
    private bool _isRenderingHooked;
    private long _lastFrameTimestamp;
    private bool _disposed;

    public CapsuleGeometry CurrentGeometry => _interpolator.Current;

    public CompositionAnimationEngine(
        ISettingsStore settingsStore,
        CapsuleGeometry initialGeometry,
        Action<CapsuleGeometry, bool> applyGeometryFrame)
    {
        _settingsStore = settingsStore;
        _interpolator = new SpringGeometryInterpolator(initialGeometry);
        _applyGeometryFrame = applyGeometryFrame;
    }

    public void AttachCompositor(UIElement rootElement)
    {
        var visual = ElementCompositionPreview.GetElementVisual(rootElement);
        _compositor = visual.Compositor;
    }

    public void TransitionTo(CapsuleGeometry targetGeometry)
    {
        var anim = _settingsStore.Current.Animations;
        bool reduced = !anim.Enabled || anim.ReducedMotion || WindowsVersionInfo.IsOsReducedMotionEnabled();

        if (reduced)
        {
            StopRenderLoop();
            _interpolator.SetTarget(targetGeometry, immediate: true);
            _applyGeometryFrame(targetGeometry, true);
            return;
        }

        _interpolator.SetTarget(targetGeometry, immediate: false);
        StartRenderLoop();
    }

    public void AnimateContentEntrance(UIElement element)
    {
        var anim = _settingsStore.Current.Animations;
        if (_compositor is null || !anim.Enabled || anim.ReducedMotion || WindowsVersionInfo.IsOsReducedMotionEnabled())
        {
            return;
        }

        var visual = ElementCompositionPreview.GetElementVisual(element);
        visual.StopAnimation("Opacity");
        visual.StopAnimation("Scale");

        int ms = Math.Max(80, (int)Math.Round(anim.ContentFadeDurationMs / anim.SpeedMultiplier));
        var fade = _compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0f, 0.0f);
        fade.InsertKeyFrame(1f, 1.0f, _compositor.CreateCubicBezierEasingFunction(new Vector2(0.16f, 1f), new Vector2(0.3f, 1f)));
        fade.Duration = TimeSpan.FromMilliseconds(ms);

        visual.CenterPoint = new Vector3((float)element.RenderSize.Width / 2f, (float)element.RenderSize.Height / 2f, 0f);
        var scale = _compositor.CreateVector3KeyFrameAnimation();
        scale.InsertKeyFrame(0f, new Vector3(0.96f, 0.96f, 1f));
        scale.InsertKeyFrame(1f, new Vector3(1f, 1f, 1f), _compositor.CreateCubicBezierEasingFunction(new Vector2(0.22f, 1f), new Vector2(0.36f, 1f)));
        scale.Duration = TimeSpan.FromMilliseconds(ms + 40);

        visual.StartAnimation("Opacity", fade);
        visual.StartAnimation("Scale", scale);
    }

    public void AnimateIconPulse(UIElement iconElement)
    {
        var anim = _settingsStore.Current.Animations;
        if (_compositor is null || !anim.Enabled || anim.ReducedMotion)
        {
            return;
        }

        var visual = ElementCompositionPreview.GetElementVisual(iconElement);
        visual.StopAnimation("Scale");
        visual.CenterPoint = new Vector3(12f, 12f, 0f);

        if (anim.TransitionStyle == TransitionStyle.Spring)
        {
            var spring = _compositor.CreateSpringVector3Animation();
            spring.InitialValue = new Vector3(0.82f, 0.82f, 1f);
            spring.FinalValue = new Vector3(1f, 1f, 1f);
            spring.DampingRatio = 0.62f;
            spring.Period = TimeSpan.FromMilliseconds(Math.Max(140, (int)(anim.IconTransitionDurationMs / anim.SpeedMultiplier)));
            visual.StartAnimation("Scale", spring);
        }
        else
        {
            var kf = _compositor.CreateVector3KeyFrameAnimation();
            kf.InsertKeyFrame(0f, new Vector3(0.85f, 0.85f, 1f));
            kf.InsertKeyFrame(1f, new Vector3(1f, 1f, 1f));
            kf.Duration = TimeSpan.FromMilliseconds(anim.IconTransitionDurationMs);
            visual.StartAnimation("Scale", kf);
        }
    }

    public void AnimateHoverScale(UIElement capsuleElement, bool isHovered)
    {
        var anim = _settingsStore.Current.Animations;
        if (_compositor is null || !anim.Enabled || anim.ReducedMotion)
        {
            return;
        }

        var visual = ElementCompositionPreview.GetElementVisual(capsuleElement);
        visual.StopAnimation("Scale");
        visual.CenterPoint = new Vector3((float)capsuleElement.RenderSize.Width / 2f, (float)capsuleElement.RenderSize.Height / 2f, 0f);

        var target = isHovered ? new Vector3(1.018f, 1.018f, 1f) : new Vector3(1f, 1f, 1f);
        var spring = _compositor.CreateSpringVector3Animation();
        spring.FinalValue = target;
        spring.DampingRatio = 0.78f;
        spring.Period = TimeSpan.FromMilliseconds(150);
        visual.StartAnimation("Scale", spring);
    }

    public void AnimateWaveformBar(UIElement bar, int barIndex, bool active)
    {
        if (_compositor is null) return;
        var visual = ElementCompositionPreview.GetElementVisual(bar);
        visual.StopAnimation("Scale");
        visual.CenterPoint = new Vector3(1.5f, 14f, 0f);

        if (!active || !_settingsStore.Current.Animations.Enabled || _settingsStore.Current.Animations.ReducedMotion)
        {
            visual.Scale = new Vector3(1f, 0.28f, 1f);
            return;
        }

        var anim = _compositor.CreateVector3KeyFrameAnimation();
        float peak1 = 0.75f + (barIndex % 3) * 0.12f;
        float low = 0.22f + (barIndex % 2) * 0.08f;
        anim.InsertKeyFrame(0.0f, new Vector3(1f, low, 1f));
        anim.InsertKeyFrame(0.35f, new Vector3(1f, peak1, 1f));
        anim.InsertKeyFrame(0.70f, new Vector3(1f, low + 0.15f, 1f));
        anim.InsertKeyFrame(1.0f, new Vector3(1f, low, 1f));
        anim.Duration = TimeSpan.FromMilliseconds(560 + barIndex * 110);
        anim.IterationBehavior = AnimationIterationBehavior.Forever;
        visual.StartAnimation("Scale", anim);
    }

    private void StartRenderLoop()
    {
        if (_isRenderingHooked) return;
        _isRenderingHooked = true;
        _lastFrameTimestamp = Stopwatch.GetTimestamp();
        CompositionTarget.Rendering += OnCompositionRendering;
    }

    private void StopRenderLoop()
    {
        if (!_isRenderingHooked) return;
        _isRenderingHooked = false;
        CompositionTarget.Rendering -= OnCompositionRendering;
    }

    private void OnCompositionRendering(object? sender, object e)
    {
        if (_disposed)
        {
            StopRenderLoop();
            return;
        }

        long now = Stopwatch.GetTimestamp();
        double dt = (now - _lastFrameTimestamp) / (double)Stopwatch.Frequency;
        _lastFrameTimestamp = now;

        var anim = _settingsStore.Current.Animations;
        double speed = anim.SpeedMultiplier;
        double stiffness = anim.TransitionStyle switch
        {
            TransitionStyle.Snappy => 420.0 * speed,
            TransitionStyle.SmoothEase => 240.0 * speed,
            _ => (250.0 + anim.SpringIntensity * 140.0) * speed
        };

        double damping = anim.TransitionStyle switch
        {
            TransitionStyle.SmoothEase => 1.0,
            TransitionStyle.Snappy => 0.86,
            _ => 0.92 - (anim.SpringIntensity * 0.18)
        };

        var frame = _interpolator.Step(dt, stiffness, damping);
        bool settled = _interpolator.IsSettled;
        _applyGeometryFrame(frame, settled);

        if (settled)
        {
            StopRenderLoop();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        StopRenderLoop();
    }
}
