using System.Numerics;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Actors;

/// <summary>A live standard timed grenade thrown by a raider.</summary>
/// <param name="index">Index in <see cref="WorldGrenades.All"/>.</param>
/// <param name="owner">Who threw it.</param>
/// <param name="definition">Extracted game data for the grenade.</param>
/// <param name="thrownAt">Raid world time (seconds) when it left the hand.</param>
/// <param name="fuseSeconds">Seconds from throw until detonation (from <see cref="ThrowableDefinition.FuseSeconds"/>).</param>
/// <param name="location">Current world location, in centimetres.</param>
/// <param name="rotation">Current orientation.</param>
/// <param name="velocity">Current velocity, in centimetres per second.</param>
public sealed class RaidGrenade(
    int index,
    RoundShooter owner,
    ThrowableDefinition definition,
    double thrownAt,
    double fuseSeconds,
    Vector3D location,
    Rotator rotation,
    Vector3D velocity)
{
    /// <summary>Index in <see cref="WorldGrenades.All"/>.</summary>
    public int Index { get; } = index;

    /// <summary>Who threw it.</summary>
    public RoundShooter Owner { get; } = owner;

    /// <summary>Extracted game data for the grenade.</summary>
    public ThrowableDefinition Definition { get; } = definition;

    /// <summary>Raid world time (seconds) when it left the hand.</summary>
    public double ThrownAt { get; } = thrownAt;

    /// <summary>Seconds from throw until detonation.</summary>
    public double FuseSeconds { get; } = fuseSeconds;

    /// <summary>Current world location, in centimetres.</summary>
    public Vector3D Location { get; internal set; } = location;

    /// <summary>Current orientation.</summary>
    public Rotator Rotation { get; } = rotation;

    /// <summary>Current velocity, in centimetres per second.</summary>
    public Vector3D Velocity { get; internal set; } = velocity;

    /// <summary>Whether the grenade has detonated.</summary>
    public bool Detonated { get; internal set; }

    /// <summary>Raid world time (seconds) when it detonated, or null while live.</summary>
    public double? DetonatedAt { get; internal set; }

    internal BouncingBall? Ball { get; set; }

    internal double Radius { get; init; }

    internal Vector3D Spin { get; set; }

    internal int Stepped { get; set; }
}

/// <summary>
/// Server-side simulation of standard timed grenades thrown by raiders: reuses <see cref="BouncingBall"/> for
/// fixed-step ballistic flight and bounces, fuse expiration, and detonation callback.
/// </summary>
/// <param name="collision">The raid's collision world; null in collision-free synthetic tests.</param>
/// <param name="onDetonate">Invoked once when a grenade's fuse expires.</param>
public sealed class WorldGrenades(CollisionWorld? collision, Action<RaidGrenade> onDetonate)
{
    // Of UThrowableItem: the upward speed added to every throw, in centimetres per second, how far ahead of the hand one starts and
    // how far below it when aiming straight down, in centimetres, and how many seconds of the raider's own way it starts ahead.
    private const double UpwardVelocity = 450;
    private const double Ahead = 80;
    private const double Below = 40;
    private const double LeadSeconds = 0.125;

    // Below this height of the aim (unit) a falling raider throws under themselves.
    private const double StraightDown = -0.97;

    // Of its body: the share of its speed the air takes in a second, and the share of its speed into a surface it bounces back with
    // (its physical material's, the lowest that counts).
    private const double Damping = 0.01;
    private const double Bounciness = 0.1;

    // It is a ball whose material grips every surface (its friction is 500), so it rolls instead of sliding. How far follows from its
    // body: the share of its spin it loses in a second, how fast it may spin at most, in radians per second, and how a solid ball's
    // mass is spread. The most it may spin is Unreal's default and not known for the game: without it, it would roll farther. No throw
    // was compared with the official game's.
    private const double DefaultFuseSeconds = 3.0;
    private const double SpinDamping = 8;
    private const double MaxSpin = 20 * Math.PI;
    private const double SolidBall = 2.0 / 5;

    private readonly Action<RaidGrenade> _onDetonate = onDetonate ?? throw new ArgumentNullException(nameof(onDetonate));
    private readonly List<RaidGrenade> _all = [];

    /// <summary>Every grenade thrown in this raid (live and detonated).</summary>
    public IReadOnlyList<RaidGrenade> All => _all;

    /// <summary>Whether a throwable definition is a supported standard timed blast grenade.</summary>
    /// <param name="definition">Extracted definition.</param>
    /// <returns>True when it has a timed <c>Start</c> trigger, positive fuse, positive launch speed, and blast damage.</returns>
    public static bool IsStandardTimed(ThrowableDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return string.Equals(definition.TriggerType, "Start", StringComparison.Ordinal)
            && definition is { FuseSeconds: > 0, MaxLaunchVelocity: > 0, Blast.Damage: not null };
    }

    /// <summary>
    /// How far from the raider's hand a throwable starts (<c>UThrowableItem.GetThrowableOffset_Shared</c>): ahead along the
    /// aim, or level and a little down when aiming down, and farther ahead the faster the raider moves.
    /// </summary>
    /// <param name="aim">Aim direction (unit).</param>
    /// <param name="heading">The raider's heading in radians, which counts when the aim is straight up or down.</param>
    /// <param name="velocity">The raider's velocity, in centimetres per second.</param>
    /// <returns>The offset, in world centimetres.</returns>
    public static Vector3D ThrowOffset(Vector3D aim, double heading, Vector3D velocity)
    {
        double level = Math.Sqrt((aim.X * aim.X) + (aim.Y * aim.Y));
        (double sin, double cos) = Math.SinCos(heading);
        (double x, double y) = level > 1e-4 ? (aim.X / level, aim.Y / level) : (cos, sin);
        double lead = Math.Sqrt((velocity.X * velocity.X) + (velocity.Y * velocity.Y)) * LeadSeconds;
        return aim.Z > 0
            ? new Vector3D((x * lead) + (aim.X * Ahead), (y * lead) + (aim.Y * Ahead), aim.Z * Ahead)
            : new Vector3D(x * (lead + Ahead), y * (lead + Ahead), aim.Z * Below);
    }

    /// <summary>
    /// What a throw takes along of the raider's own velocity (<c>UThrowableItem.CalculateLaunchVelocity</c>): all of it for one
    /// who falls and throws straight down, so that it lands under them, otherwise nothing. The game also adds a ground velocity,
    /// which seems to be that of a moving ground and which the raid does not know.
    /// </summary>
    /// <param name="aim">Aim direction (unit).</param>
    /// <param name="inAir">Whether the raider is in the air.</param>
    /// <param name="velocity">The raider's velocity, in centimetres per second.</param>
    /// <returns>The velocity added to the throw.</returns>
    public static Vector3D TakenAlong(Vector3D aim, bool inAir, Vector3D velocity) => inAir && velocity.Z < 0 && aim.Z < StraightDown ? velocity : default;

    /// <summary>
    /// Throws a standard timed grenade from <paramref name="origin"/> along <paramref name="direction"/>, at the speed of
    /// <c>UThrowableItem.CalculateLaunchVelocity</c>.
    /// </summary>
    /// <param name="owner">Who threw it.</param>
    /// <param name="definition">Extracted grenade definition (must satisfy <see cref="IsStandardTimed"/>).</param>
    /// <param name="origin">World start location in centimetres.</param>
    /// <param name="direction">Aim direction (normalized internally).</param>
    /// <param name="radius">Its radius, in centimetres.</param>
    /// <param name="now">Current raid world time in seconds.</param>
    /// <param name="chargeFactor">Share of the highest launch speed it is thrown with.</param>
    /// <param name="takenAlong">What it takes along of the raider's own velocity (<see cref="TakenAlong"/>).</param>
    /// <returns>The spawned grenade.</returns>
    public RaidGrenade Throw(RoundShooter owner, ThrowableDefinition definition, Vector3D origin, Vector3D direction, double radius, double now, double chargeFactor = 1, Vector3D takenAlong = default)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (!IsStandardTimed(definition))
        {
            throw new ArgumentException($"{definition.TechnicalName} is not a standard timed blast grenade.", nameof(definition));
        }

        double length = Math.Sqrt((direction.X * direction.X) + (direction.Y * direction.Y) + (direction.Z * direction.Z));
        Vector3D unit = length > 1e-6
            ? new Vector3D(direction.X / length, direction.Y / length, direction.Z / length)
            : new Vector3D(1, 0, 0);
        double speed = definition.MaxLaunchVelocity * chargeFactor;
        Vector3D velocity = new((unit.X * speed) + takenAlong.X, (unit.Y * speed) + takenAlong.Y, (unit.Z * speed) + UpwardVelocity + takenAlong.Z);
        Rotator rotation = new(0, Math.Atan2(unit.Y, unit.X) * (180.0 / Math.PI), 0);

        RaidGrenade grenade = new(_all.Count, owner, definition, now, definition.FuseSeconds is > 0 ? definition.FuseSeconds.Value : DefaultFuseSeconds, origin, rotation, velocity)
        {
            Ball = new BouncingBall(origin, velocity, radius, collision, Damping),
            Radius = radius,
        };
        _all.Add(grenade);
        return grenade;
    }

    /// <summary>What a surface that a ball grips does to it: the point that touches stops sliding, which turns speed into spin or back.</summary>
    /// <param name="velocity">The ball's velocity, in centimetres per second.</param>
    /// <param name="spin">Its spin, in radians per second about each axis.</param>
    /// <param name="normal">The surface's normal (unit), towards the ball.</param>
    /// <param name="radius">Its radius, in centimetres.</param>
    /// <returns>Its velocity and spin afterwards.</returns>
    internal static (Vector3D Velocity, Vector3D Spin) Rolled(Vector3D velocity, Vector3D spin, Vector3 normal, double radius)
    {
        Vector3D up = new(normal.X, normal.Y, normal.Z);
        Vector3D turning = Cross(spin, up);
        double into = (velocity.X * up.X) + (velocity.Y * up.Y) + (velocity.Z * up.Z);
        Vector3D sliding = new(velocity.X - (up.X * into) - (turning.X * radius), velocity.Y - (up.Y * into) - (turning.Y * radius), velocity.Z - (up.Z * into) - (turning.Z * radius));

        const double Lost = SolidBall / (1 + SolidBall);
        Vector3D gained = Cross(up, sliding);
        double turned = (1 - Lost) / radius;
        return (new Vector3D(velocity.X - (sliding.X * Lost), velocity.Y - (sliding.Y * Lost), velocity.Z - (sliding.Z * Lost)),
            new Vector3D(spin.X + (gained.X * turned), spin.Y + (gained.Y * turned), spin.Z + (gained.Z * turned)));
    }

    private static Vector3D Cross(Vector3D a, Vector3D b) => new((a.Y * b.Z) - (a.Z * b.Y), (a.Z * b.X) - (a.X * b.Z), (a.X * b.Y) - (a.Y * b.X));

    // A step's loss of spin, and the most there can be.
    private static Vector3D Slowed(Vector3D spin)
    {
        double speed = ArcRoutes.Distance(spin, default);
        double kept = 1 - (SpinDamping * BouncingBall.StepSeconds);
        if (speed * kept > MaxSpin)
        {
            kept = MaxSpin / speed;
        }

        return new Vector3D(spin.X * kept, spin.Y * kept, spin.Z * kept);
    }

    /// <summary>Advances live grenades to <paramref name="now"/> using fixed-step <see cref="BouncingBall"/> motion and detonates expired fuses.</summary>
    /// <param name="now">Current raid world time in seconds.</param>
    public void Tick(double now)
    {
        foreach (RaidGrenade grenade in _all.Where(grenade => !grenade.Detonated))
        {
            if (grenade.Ball is { } ball)
            {
                int target = BouncingBall.Steps(Math.Max(0, now - grenade.ThrownAt));
                while (grenade.Stepped < target)
                {
                    grenade.Spin = Slowed(grenade.Spin);
                    ball.Step(normal =>
                    {
                        (Vector3D velocity, grenade.Spin) = Rolled(BouncingBall.Bounced(ball.Velocity, normal, Bounciness), grenade.Spin, normal, grenade.Radius);
                        return velocity;
                    });
                    grenade.Stepped++;
                }

                grenade.Location = ball.Location;
                grenade.Velocity = ball.Velocity;
            }

            if (now - grenade.ThrownAt < grenade.FuseSeconds)
            {
                continue;
            }

            grenade.Detonated = true;
            grenade.DetonatedAt = now;
            grenade.Velocity = default;
            grenade.Ball = null;
            _onDetonate(grenade);
        }
    }
}
