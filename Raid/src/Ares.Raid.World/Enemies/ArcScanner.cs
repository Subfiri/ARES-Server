using Ares.Common.Game.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Enemies;

/// <summary>
/// Where an ARC's scanner points: with nobody to look at, at a point that circles over the ground ahead of the ARC
/// (<see cref="ArcScanProfile"/>), else at whom it looks at. It is updated once per distinct time.
/// </summary>
/// <param name="profile">How it sweeps.</param>
/// <param name="height">Height it takes the ARC to be over the ground until it is told.</param>
public sealed class ArcScanner(ArcScanProfile profile, double height)
{
    // Horizontal speed (centimetres per second) under which the circles go around the point straight below the ARC.
    private const double MinSpeed = 1;

    private double? _last;
    private double _height = height;
    private double _circle = 1;
    private double _angle;

    /// <summary>The point it is aimed at, in world centimetres; null before the first update.</summary>
    public Vector3D? Gaze { get; private set; }

    /// <summary>The point its aim is held on for clients: it stays where it was while the scanner follows a target.</summary>
    public Vector3D AimPoint { get; private set; }

    /// <summary>Moves it on to a time.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="pose">Where the ARC is and how it moves.</param>
    /// <param name="height">Its height over the ground, in centimetres; null when unknown.</param>
    /// <param name="focus">What it looks at, in world centimetres, or null to sweep the ground.</param>
    /// <param name="follows">Whether clients turn it after its target themselves.</param>
    public void Update(double now, ArcPose pose, double? height, Vector3D? focus, bool follows)
    {
        if (!double.IsFinite(now) || now <= _last)
        {
            return;
        }

        double elapsed = _last is { } last ? now - last : 0;
        _last = now;
        double share = double.IsFinite(profile.Response) ? Math.Clamp(elapsed * profile.Response, 0, 1) : 0;
        if (height is { } nextHeight && double.IsFinite(nextHeight))
        {
            _height += (nextHeight - _height) * share;
        }

        _circle += (Math.Floor(_angle / 360 % profile.Circles) - _circle) * share;
        _angle += elapsed * profile.DegreesPerSecond;
        Vector3D wanted = focus is { } target && double.IsFinite(target.X) && double.IsFinite(target.Y) && double.IsFinite(target.Z)
            ? target
            : Sweep(pose);
        Gaze = Gaze is { } gaze
            ? new Vector3D(gaze.X + ((wanted.X - gaze.X) * share), gaze.Y + ((wanted.Y - gaze.Y) * share), gaze.Z + ((wanted.Z - gaze.Z) * share))
            : wanted;
        if (!follows)
        {
            AimPoint = Gaze.Value;
        }
    }

    // A point on the circle around the point ahead of it, on the ground.
    private Vector3D Sweep(ArcPose pose)
    {
        double ahead = Math.Tan(profile.ConeAngle * Math.PI / 180) * _height;
        double speed = Math.Sqrt((pose.Velocity.X * pose.Velocity.X) + (pose.Velocity.Y * pose.Velocity.Y));
        (double x, double y) = speed > MinSpeed ? (pose.Velocity.X / speed, pose.Velocity.Y / speed) : (0, 0);
        double radius = ahead * (1 + _circle) * profile.CircleSize;
        double turn = _angle * Math.PI / 180;
        return new Vector3D(pose.Location.X + (x * ahead) + (Math.Cos(turn) * radius), pose.Location.Y + (y * ahead) + (Math.Sin(turn) * radius), pose.Location.Z - _height);
    }
}
