using System;

namespace SpatialGallery.Space;

/// <summary>
/// The viewer. Position and velocity in world units, with exponential friction for momentum,
/// a critically damped glide for programmatic moves, and a slight bank into the direction of travel.
/// </summary>
public sealed class Camera
{
    private const double PanFriction = 3.3;
    private const double FlyFriction = 2.5;
    private const double MaxYaw = 0.056;
    private const double MaxPitch = 0.046;
    private const double ParallaxYaw = 0.022;
    private const double ParallaxPitch = 0.016;
    private const double MaxSpeed = 12000;

    private double _targetX;
    private double _targetY;
    private double _targetZ;
    private double _glideVx;
    private double _glideVy;
    private double _glideVz;
    private double _smoothTime = 0.4;
    private double _bankX;
    private double _bankY;

    public double X { get; set; }

    public double Y { get; set; }

    public double Z { get; set; }

    public double Vx { get; set; }

    public double Vy { get; set; }

    public double Vz { get; set; }

    /// <summary>Rotation about the vertical axis, in radians.</summary>
    public double Yaw { get; private set; }

    /// <summary>Rotation about the horizontal axis, in radians.</summary>
    public double Pitch { get; private set; }

    /// <summary>Pointer position across the view, -1 to 1, for a small look-around.</summary>
    public double ParallaxX { get; set; }

    public double ParallaxY { get; set; }

    /// <summary>Measured velocity, whatever is moving the camera.</summary>
    public double ActualVx { get; private set; }

    public double ActualVy { get; private set; }

    public double ActualVz { get; private set; }

    public bool IsGliding { get; private set; }

    public bool IsDragging { get; set; }

    public void JumpTo(double x, double y, double z)
    {
        X = x;
        Y = y;
        Z = z;
        Vx = Vy = Vz = 0;
        _glideVx = _glideVy = _glideVz = 0;
        IsGliding = false;
    }

    /// <summary>Starts a smooth move to a position, keeping the current momentum.</summary>
    public void GlideTo(double x, double y, double z)
    {
        var dx = x - X;
        var dy = y - Y;
        var dz = z - Z;
        var distance = Math.Sqrt(dx * dx + dy * dy + dz * dz);

        if (!IsGliding)
        {
            _glideVx = Vx;
            _glideVy = Vy;
            _glideVz = Vz;
        }

        _targetX = x;
        _targetY = y;
        _targetZ = z;
        _smoothTime = 0.32 + Math.Min(0.5, distance / 11000);
        Vx = Vy = Vz = 0;
        IsGliding = true;
    }

    /// <summary>Hands control back to momentum, carrying over the glide's speed.</summary>
    public void CancelGlide()
    {
        if (!IsGliding)
            return;

        IsGliding = false;
        Vx = Math.Clamp(_glideVx, -MaxSpeed, MaxSpeed) * 0.35;
        Vy = Math.Clamp(_glideVy, -MaxSpeed, MaxSpeed) * 0.35;
        Vz = Math.Clamp(_glideVz, -MaxSpeed, MaxSpeed) * 0.35;
        _glideVx = _glideVy = _glideVz = 0;
    }

    public void Push(double ax, double ay, double az)
    {
        Vx = Math.Clamp(Vx + ax, -MaxSpeed, MaxSpeed);
        Vy = Math.Clamp(Vy + ay, -MaxSpeed, MaxSpeed);
        Vz = Math.Clamp(Vz + az, -MaxSpeed, MaxSpeed);
    }

    /// <summary>Advances the camera. Returns true if anything visible changed.</summary>
    public bool Step(double dt, double driftSpeed)
    {
        if (dt <= 0)
            return false;

        var previousX = X;
        var previousY = Y;
        var previousZ = Z;

        if (IsGliding)
        {
            X = SmoothDamp(X, _targetX, ref _glideVx, _smoothTime, dt);
            Y = SmoothDamp(Y, _targetY, ref _glideVy, _smoothTime, dt);
            Z = SmoothDamp(Z, _targetZ, ref _glideVz, _smoothTime, dt);

            var remaining = Math.Abs(X - _targetX) + Math.Abs(Y - _targetY) + Math.Abs(Z - _targetZ);
            var speed = Math.Abs(_glideVx) + Math.Abs(_glideVy) + Math.Abs(_glideVz);
            if (remaining < 0.6 && speed < 4)
            {
                X = _targetX;
                Y = _targetY;
                Z = _targetZ;
                _glideVx = _glideVy = _glideVz = 0;
                IsGliding = false;
            }
        }
        else
        {
            X += Vx * dt;
            Y += Vy * dt;
            Z += Vz * dt;

            // Exponential decay is frame-rate independent: the same glide at 30 or 120 fps.
            var pan = Math.Exp(-PanFriction * dt);
            var fly = Math.Exp(-FlyFriction * dt);
            Vx *= pan;
            Vy *= pan;
            Vz = driftSpeed + (Vz - driftSpeed) * fly;

            if (Math.Abs(Vx) < 0.6) Vx = 0;
            if (Math.Abs(Vy) < 0.6) Vy = 0;
            if (Math.Abs(Vz - driftSpeed) < 0.6) Vz = driftSpeed;
        }

        var blend = 1 - Math.Exp(-12 * dt);
        ActualVx += ((X - previousX) / dt - ActualVx) * blend;
        ActualVy += ((Y - previousY) / dt - ActualVy) * blend;
        ActualVz += ((Z - previousZ) / dt - ActualVz) * blend;
        if (Math.Abs(ActualVx) < 0.05) ActualVx = 0;
        if (Math.Abs(ActualVy) < 0.05) ActualVy = 0;
        if (Math.Abs(ActualVz) < 0.05) ActualVz = 0;

        // Bank into the motion, but not while a finger is holding the scene in place.
        var bankBlend = 1 - Math.Exp(-8 * dt);
        _bankX += ((IsDragging ? 0 : ActualVx) - _bankX) * bankBlend;
        _bankY += ((IsDragging ? 0 : ActualVy) - _bankY) * bankBlend;

        var yawTarget = Math.Clamp(_bankX / 2600, -1, 1) * MaxYaw + ParallaxX * ParallaxYaw;
        var pitchTarget = Math.Clamp(_bankY / 2600, -1, 1) * MaxPitch + ParallaxY * ParallaxPitch;
        var tiltBlend = 1 - Math.Exp(-6 * dt);
        var yawStep = (yawTarget - Yaw) * tiltBlend;
        var pitchStep = (pitchTarget - Pitch) * tiltBlend;
        Yaw += yawStep;
        Pitch += pitchStep;

        var moved = Math.Abs(X - previousX) + Math.Abs(Y - previousY) + Math.Abs(Z - previousZ) > 1e-4;
        var tilted = Math.Abs(yawStep) + Math.Abs(pitchStep) > 4e-6;
        var settling = Math.Abs(ActualVx) + Math.Abs(ActualVy) + Math.Abs(ActualVz) > 0.05;
        return moved || tilted || settling;
    }

    private static double SmoothDamp(double current, double target, ref double velocity, double smoothTime, double dt)
    {
        var omega = 2.0 / smoothTime;
        var x = omega * dt;
        var decay = 1.0 / (1.0 + x + 0.48 * x * x + 0.235 * x * x * x);
        var change = current - target;
        var temp = (velocity + omega * change) * dt;
        velocity = (velocity - omega * temp) * decay;
        return target + (change + temp) * decay;
    }
}
