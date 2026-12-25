using DynamicIsland.Core.Models;

namespace DynamicIsland.Engine;

/// <summary>
/// Critically/lightly underdamped spring integrator for CapsuleGeometry supporting
/// mid-flight interruption, velocity preservation, and reduced-motion snapping.
/// </summary>
public sealed class SpringGeometryInterpolator
{
    private CapsuleGeometry _current;
    private CapsuleGeometry _target;
    private double _vWidth;
    private double _vHeight;
    private double _vX;
    private double _vY;
    private double _vRadius;
    private double _vOpacity;
    private double _vContentOpacity;
    private double _vContentScale;

    public CapsuleGeometry Current => _current;
    public CapsuleGeometry Target => _target;
    public bool IsSettled { get; private set; } = true;

    public SpringGeometryInterpolator(CapsuleGeometry initial)
    {
        _current = initial;
        _target = initial;
    }

    public void SetTarget(CapsuleGeometry nextTarget, bool immediate = false)
    {
        _target = nextTarget;
        if (immediate)
        {
            _current = nextTarget;
            ResetVelocities();
            IsSettled = true;
            return;
        }
        IsSettled = false;
    }

    public CapsuleGeometry Step(double deltaSeconds, double stiffness, double dampingRatio)
    {
        if (IsSettled)
        {
            return _current;
        }

        double dt = Math.Clamp(deltaSeconds, 0.001, 0.05);
        double omega = Math.Sqrt(Math.Max(20.0, stiffness));
        double damping = 2.0 * Math.Clamp(dampingRatio, 0.55, 1.25) * omega;

        double w = StepScalar(_current.Width, _target.Width, ref _vWidth, omega * omega, damping, dt);
        double h = StepScalar(_current.Height, _target.Height, ref _vHeight, omega * omega, damping, dt);
        double x = StepScalar(_current.PositionX, _target.PositionX, ref _vX, omega * omega, damping, dt);
        double y = StepScalar(_current.PositionY, _target.PositionY, ref _vY, omega * omega, damping, dt);
        double r = StepScalar(_current.CornerRadius, _target.CornerRadius, ref _vRadius, omega * omega, damping, dt);
        double op = Math.Clamp(StepScalar(_current.Opacity, _target.Opacity, ref _vOpacity, omega * omega * 1.3, damping * 1.15, dt), 0.0, 1.0);
        double cop = Math.Clamp(StepScalar(_current.ContentOpacity, _target.ContentOpacity, ref _vContentOpacity, omega * omega * 1.6, damping * 1.25, dt), 0.0, 1.0);
        double csc = Math.Clamp(StepScalar(_current.ContentScale, _target.ContentScale, ref _vContentScale, omega * omega, damping, dt), 0.75, 1.12);

        _current = new CapsuleGeometry(
            Math.Max(24.0, w),
            Math.Max(20.0, h),
            x,
            y,
            Math.Max(4.0, r),
            op,
            cop,
            csc);

        if (IsWithinEpsilon(_current, _target))
        {
            _current = _target;
            ResetVelocities();
            IsSettled = true;
        }

        return _current;
    }

    private static double StepScalar(double current, double target, ref double velocity, double stiffness, double damping, double dt)
    {
        double displacement = current - target;
        double accel = (-stiffness * displacement) - (damping * velocity);
        velocity += accel * dt;
        return current + velocity * dt;
    }

    private void ResetVelocities()
    {
        _vWidth = _vHeight = _vX = _vY = _vRadius = _vOpacity = _vContentOpacity = _vContentScale = 0;
    }

    private static bool IsWithinEpsilon(CapsuleGeometry a, CapsuleGeometry b)
    {
        const double eps = 0.25;
        return Math.Abs(a.Width - b.Width) < eps &&
               Math.Abs(a.Height - b.Height) < eps &&
               Math.Abs(a.PositionX - b.PositionX) < eps &&
               Math.Abs(a.PositionY - b.PositionY) < eps &&
               Math.Abs(a.CornerRadius - b.CornerRadius) < eps &&
               Math.Abs(a.Opacity - b.Opacity) < 0.01 &&
               Math.Abs(a.ContentOpacity - b.ContentOpacity) < 0.01 &&
               Math.Abs(a.ContentScale - b.ContentScale) < 0.005;
    }
}
