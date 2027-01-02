using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Enemies.Abilities.Hazards;

/// <summary>The pod an ARC throws up: it flies as it falls, bounces off what it meets and bursts into seekers after a while.</summary>
public sealed class ArcPodItem : WorldArcHazard
{
    // How much of its speed it keeps off a wall.
    private const double Bounciness = 0.3;

    private readonly ArcStrikeProfile _profile;
    private readonly BouncingBall _ball;
    private int _steps;

    /// <summary>A pod that is thrown.</summary>
    /// <param name="number">Its number in the raid.</param>
    /// <param name="arc">The ARC that throws it.</param>
    /// <param name="strike">The pods (game data).</param>
    /// <param name="profile">How it flies.</param>
    /// <param name="from">Where from, in world centimetres.</param>
    /// <param name="velocity">Its velocity, in centimetres per second.</param>
    /// <param name="target">The target component of whom it is meant for.</param>
    /// <param name="targetAt">Where they were last known to be.</param>
    /// <param name="collision">The map's collision, or null.</param>
    /// <param name="now">Raid clock.</param>
    internal ArcPodItem(int number, WorldArc arc, ArcTrailStrike strike, ArcStrikeProfile profile, Vector3D from, Vector3D velocity, ulong target, Vector3D targetAt, CollisionWorld? collision,
        double now)
        : base(number, arc, strike.PodClass, now)
    {
        (Strike, _profile, Target, TargetAt) = (strike, profile, target, targetAt);
        _ball = new BouncingBall(from, velocity, profile.PodRadius, collision);
    }

    /// <inheritdoc/>
    public override Vector3D Location => _ball.Location;

    /// <inheritdoc/>
    public override Rotator Rotation => Along(_ball.Velocity);

    /// <inheritdoc/>
    public override Vector3D Velocity => EndedAt is null ? _ball.Velocity : default;

    /// <inheritdoc/>
    public override bool Flies => true;

    /// <summary>What it is part of.</summary>
    internal ArcTrailStrike Strike { get; }

    /// <summary>The target component of whom it is meant for.</summary>
    internal ulong Target { get; }

    /// <summary>Where they were last known to be.</summary>
    internal Vector3D TargetAt { get; }

    /// <summary>Flies it on.</summary>
    /// <param name="now">Raid clock.</param>
    /// <returns>Whether it bursts now.</returns>
    internal bool Fly(double now)
    {
        int due = BouncingBall.Steps(Math.Min(now - Since, Strike.BurstSeconds));
        for (; _steps < due; _steps++)
        {
            _ = _ball.Step(normal => BouncingBall.Bounced(_ball.Velocity, normal, Bounciness));
        }

        return now - Since >= Strike.BurstSeconds;
    }

    /// <summary>The ways its seekers go: the first almost at its target, each other one beside it.</summary>
    /// <param name="random">Draws them.</param>
    /// <param name="targetAt">Where the target is now.</param>
    /// <returns>Each seeker's velocity, and how far beside the target it goes.</returns>
    internal (Vector3D Velocity, Double3 Aside)[] Burst(Random random, Vector3D targetAt)
    {
        (Vector3D Velocity, Double3 Aside)[] seekers = new (Vector3D Velocity, Double3 Aside)[Strike.Seekers];
        Double3 target = Double3.From(targetAt) + (ArcHoverMath.Up * _profile.TargetHeight);
        double turn = random.NextDouble() * Math.Tau;
        for (int index = 0; index < seekers.Length; index++)
        {
            double side = turn + (index * Math.Tau / Math.Max(seekers.Length - 1, 1));
            double away = index == 0 ? 0 : ArcHoverMath.Lerp(Strike.MinAside, Strike.MaxAside, random.NextDouble());
            Double3 aside = new(Math.Cos(side) * away, Math.Sin(side) * away, 0);
            Double3 way = ArcHoverMath.SafeNormal(target + aside - Double3.From(Location));
            way = way == default ? ArcHoverMath.Up : ArcHoverMath.Toward(way, ArcHoverMath.RandomUnit(random), random.NextDouble() * Strike.StartDegrees, ArcHoverMath.Up);
            seekers[index] = ((way * Strike.SeekerSpeed).ToVector3D(), aside);
        }

        return seekers;
    }
}
