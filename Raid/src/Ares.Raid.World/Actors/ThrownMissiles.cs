using System.Globalization;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>How a missile of a throwable ended.</summary>
public enum ThrownMissileEnding
{
    /// <summary>It still flies.</summary>
    Flying,

    /// <summary>It hit something and exploded.</summary>
    Exploded,

    /// <summary>It hit something before it ever had a target, which does no harm.</summary>
    Dud,

    /// <summary>It was gone without hitting anything: the shield of an ARC took it, or it flew too long.</summary>
    Gone,
}

/// <summary>What a missile flies at.</summary>
/// <param name="Arc">The index of the ARC.</param>
/// <param name="Part">The part of it; null for the ARC as a whole.</param>
public readonly record struct ThrownMissileTarget(int Arc, int? Part);

/// <summary>A missile of a throwable, such as the Seeker Grenade's.</summary>
public sealed class ThrownMissile
{
    private readonly MissileSteering _steering;
    private readonly Rotator _facing;
    private ThrownMissileTarget? _target;

    // Where its target was last.
    private Double3 _known;

    /// <summary>Sends a missile off.</summary>
    /// <param name="index">Index in <see cref="ThrownMissiles.All"/>.</param>
    /// <param name="grenade">The throwable that sends it.</param>
    /// <param name="missiles">What the throwable sends.</param>
    /// <param name="flight">How one flies.</param>
    /// <param name="launch">How this one leaves.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    internal ThrownMissile(int index, RaidGrenade grenade, ThrowableMissiles missiles, MissileFlight flight, ThrownMissileLaunch launch, double now)
    {
        (Index, Grenade, Missiles, LaunchedAt, MovedAt) = (index, grenade, missiles, now, now);
        (Location, _facing, _target, AimsAfter, Armed) = (grenade.Location, grenade.Rotation, launch.Target, launch.AimsAfter, launch.Armed);
        _steering = new MissileSteering(ArcHoverTuning.GravityZ * flight.GravityScale, flight.ReachedDistance)
        {
            Facing = Double3.From(grenade.Rotation.Rotate(new Vector3D(1, 0, 0))),
            Push = missiles.Acceleration,
            Correction = flight.Correction,
            MaxSpeed = launch.MaxSpeed,
        };
        _steering.Launch(Double3.From(launch.Velocity));
    }

    /// <summary>Index in <see cref="ThrownMissiles.All"/>.</summary>
    public int Index { get; }

    /// <summary>The throwable that sent it.</summary>
    public RaidGrenade Grenade { get; }

    /// <summary>What it does where it hits.</summary>
    public ThrowableMissiles Missiles { get; }

    /// <summary>Raid clock when it left.</summary>
    public double LaunchedAt { get; }

    /// <summary>Where it is, in world centimetres; once it ended, where it did.</summary>
    public Vector3D Location { get; private set; }

    /// <summary>Its velocity, in centimetres per second; none once it ended.</summary>
    public Vector3D Velocity => Ending == ThrownMissileEnding.Flying ? _steering.Velocity.ToVector3D() : default;

    /// <summary>The velocity it has, or had when it ended.</summary>
    public Vector3D Flew => _steering.Velocity.ToVector3D();

    /// <summary>The way it points, which is the way it flies.</summary>
    public Rotator Rotation => _steering.Velocity is var flies && flies == default ? _facing : new Rotator(
        double.RadiansToDegrees(Math.Atan2(flies.Z, double.Hypot(flies.X, flies.Y))), double.RadiansToDegrees(Math.Atan2(flies.Y, flies.X)), 0);

    /// <summary>The fastest it flies, in centimetres per second.</summary>
    public double MaxSpeed => _steering.MaxSpeed;

    /// <summary>Whether it explodes where it hits: it got a target, which arms it for good, or needs none.</summary>
    public bool Armed { get; private set; }

    /// <summary>How it ended.</summary>
    public ThrownMissileEnding Ending { get; private set; }

    /// <summary>Raid clock when it ended; null while it flies.</summary>
    public double? EndedAt { get; private set; }

    /// <summary>The normal of what it hit (unit); none before that.</summary>
    public Vector3D HitNormal { get; private set; }

    /// <summary>Raid clock when it was where it is.</summary>
    public double MovedAt { get; private set; }

    // Seconds from when it left until it gets its target.
    private double AimsAfter { get; }

    // Steps it flew so far.
    internal int Stepped { get; private set; }

    // The ARCs it may meet soon, by index, and when that has to be looked up again.
    internal int[] Near { get; set; } = [];

    internal double LooksAt { get; set; } = double.NegativeInfinity;

    /// <summary>Turns it to its target as soon as it gets it, and notes where that is.</summary>
    /// <param name="arcs">The raid's ARCs.</param>
    internal void Aim(WorldArcs arcs)
    {
        if (_target is not { } target || Stepped * MissileSteering.StepSeconds < AimsAfter - 1e-6)
        {
            return;
        }

        if (arcs.Middle(target.Arc, target.Part) is not { } place || (!Armed && arcs.Body(target.Arc) is null))
        {
            // A part that broke off meanwhile is no target any more, and an ARC that was destroyed before it got it never is.
            (_target, _steering.HasTarget) = (null, false);
            return;
        }

        // One that is destroyed is still flown at, where it was.
        if (!Armed || !arcs.All[target.Arc].Destroyed)
        {
            _known = Double3.From(place);
        }

        if (!Armed)
        {
            (Armed, _steering.HasTarget) = (true, true);
        }
    }

    /// <summary>Flies one step.</summary>
    /// <returns>Where it gets to when nothing is in its way.</returns>
    internal Vector3D Steer()
    {
        Double3 at = Double3.From(Location);
        _steering.Step(at, _known);
        Stepped++;
        return (at + (_steering.Velocity * MissileSteering.StepSeconds)).ToVector3D();
    }

    internal void Move(Vector3D to) => (Location, MovedAt) = (to, LaunchedAt + (Stepped * MissileSteering.StepSeconds));

    internal void End(ThrownMissileEnding ending, Vector3D normal, double now) => (Ending, HitNormal, EndedAt) = (ending, normal, now);
}

/// <summary>How a missile leaves its throwable.</summary>
/// <param name="Velocity">Its velocity, in centimetres per second.</param>
/// <param name="MaxSpeed">The fastest it flies, in centimetres per second.</param>
/// <param name="Target">What it flies at; null for nothing, so that it never arms by itself.</param>
/// <param name="AimsAfter">Seconds until it gets its target.</param>
/// <param name="Armed">Whether it explodes without a target.</param>
internal readonly record struct ThrownMissileLaunch(Vector3D Velocity, double MaxSpeed, ThrownMissileTarget? Target, double AimsAfter, bool Armed = false);

/// <summary>
/// The missiles throwables send (<see cref="ThrowableMissiles"/>). The raid flies them: each steers to its ARC by itself and
/// ends at the first thing in its way, which can also be a raider. Once it got its target it explodes there, before that it is a dud.
/// A Comet Igniter's has no target: it flies straight down and always explodes.
/// The dome of an ARC that stops what raiders throw takes them too.
/// </summary>
/// <param name="arcs">The raid's ARCs.</param>
/// <param name="collision">The raid's collision; without, missiles fly through the world.</param>
/// <param name="standing">The capsule of a standing character.</param>
/// <param name="players">The players in the raid.</param>
/// <param name="lifetime">Seconds after which one that hit nothing is gone.</param>
/// <param name="exploded">Invoked once for each missile that explodes, with what it hit; null for the world.</param>
public sealed class ThrownMissiles(WorldArcs arcs, CollisionWorld? collision, PlayerStartCapsule standing, Func<IReadOnlyList<ArcSensedPlayer>> players, double lifetime,
    Action<ThrownMissile, ThrownHit?> exploded)
{
    // How often a missile looks which ARCs are near enough to meet, in seconds, and how fast those may come towards it, in centimetres per second.
    private const double LookInterval = 0.25;
    private const double ArcSpeed = 4000;

    private readonly List<ThrownMissile> _all = [];
    private readonly List<ThrownMissile> _flying = [];

    // The ARCs as they stand while the missiles are moved on, those that were asked for.
    private readonly Dictionary<int, ArcBlastBody?> _bodies = [];

    /// <summary>Every missile of this raid, those that ended too.</summary>
    public IReadOnlyList<ThrownMissile> All => _all;

    /// <summary>The missiles that still fly.</summary>
    public IReadOnlyList<ThrownMissile> Flying => _flying;

    /// <summary>Where each missile ended, and what it hit there.</summary>
    public EventLog<string> Events { get; } = [];

    /// <summary>A throwable sends a missile from where it is.</summary>
    /// <param name="grenade">The throwable.</param>
    /// <param name="launch">How it leaves.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>The missile.</returns>
    /// <exception cref="ArgumentException">The throwable sends none.</exception>
    internal ThrownMissile Launch(RaidGrenade grenade, ThrownMissileLaunch launch, double now)
    {
        if (grenade.Definition.Missiles is not { Flight: { } flight } missiles)
        {
            throw new ArgumentException($"{grenade.Definition.TechnicalName} sends no missiles.", nameof(grenade));
        }

        ThrownMissile missile = new(_all.Count, grenade, missiles, flight, launch, now);
        _all.Add(missile);
        _flying.Add(missile);
        return missile;
    }

    /// <summary>Flies the missiles on; those that meet something end there.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    public void Advance(double now)
    {
        if (_flying.Count == 0)
        {
            return;
        }

        IReadOnlyList<ArcSensedPlayer> targets = players();
        ArcBlastBody[]? all = null;
        _bodies.Clear();
        foreach (ThrownMissile missile in _flying)
        {
            if (now >= missile.LooksAt)
            {
                double way = LookInterval * (missile.MaxSpeed + ArcSpeed);
                missile.Near = [.. (all ??= [.. arcs.Bodies]).Where(body => ArcRoutes.Distance(body.Centre, missile.Location) <= way + (body.Hull?.Reach ?? body.Radius)).Select(body => body.Index)];
                missile.LooksAt = now + LookInterval;
            }

            Fly(missile, targets, now);
        }

        _ = _flying.RemoveAll(missile => missile.EndedAt is not null);
    }

    private void Fly(ThrownMissile missile, IReadOnlyList<ArcSensedPlayer> targets, double now)
    {
        // A dome moves along with its ARC and may have come over the missile since.
        if (missile.Stepped > 0 && arcs.StopsThrown(missile.Location, missile.Location, now))
        {
            End(missile, ThrownMissileEnding.Gone, default, "was taken by a shield dome", now);
            return;
        }

        int due = (int)((Math.Min(now - missile.LaunchedAt, lifetime) / MissileSteering.StepSeconds) + 1e-6);
        while (missile.Stepped < due)
        {
            missile.Aim(arcs);
            Vector3D from = missile.Location;
            Vector3D to = missile.Steer();
            MissileHit? next = Met(missile, from, to, targets);
            missile.Move(next?.Point ?? to);
            if (arcs.StopsThrown(from, missile.Location, now))
            {
                End(missile, ThrownMissileEnding.Gone, default, "was taken by a shield dome", now);
                return;
            }

            if (next is not { } hit)
            {
                continue;
            }

            End(missile, missile.Armed ? ThrownMissileEnding.Exploded : ThrownMissileEnding.Dud, hit.Normal, $"hit {Struck(hit.Body)}", now);
            if (missile.Armed)
            {
                exploded(missile, hit.Body);
            }

            return;
        }

        if (now - missile.LaunchedAt >= lifetime)
        {
            End(missile, ThrownMissileEnding.Gone, default, "met nothing", now);
        }
    }

    // The first ARC, raider or thing of the world on a missile's way. It meets its thrower as well.
    private MissileHit? Met(ThrownMissile missile, Vector3D from, Vector3D to, IReadOnlyList<ArcSensedPlayer> targets)
    {
        Double3 way = Double3.From(to) - Double3.From(from);
        double nearest = way.Length();
        MissileHit? met = null;
        if (nearest > 0 && collision?.Raycast(from, way.ToVector3(), nearest, ArcWeaponDefaults.BulletTraceChannel, CollisionComplexity.Complex) is { } world)
        {
            (nearest, met) = (world.Distance, new MissileHit(world.Point, Double3.From(world.Normal).ToVector3D(), null));
        }

        foreach (ArcBlastBody body in missile.Near.Select(Body).OfType<ArcBlastBody>())
        {
            if (body.Hull is not { } hull)
            {
                Near(ArcGunnery.CapsuleEntry(from, to, body.Centre, body.Radius, body.Radius), 0, body.Index);
            }
            else if (hull.Meet(from, to, 0) is { } part)
            {
                Nearer(part.Point.ToVector3D(), part.Normal.ToVector3D(), new ThrownHit(part.Point.ToVector3D(), 0, body.Index) { PartId = part.PartId });
            }
        }

        foreach (ArcSensedPlayer player in targets.Where(player => player.Status is PlayerStateStatus.Alive or PlayerStateStatus.Dbno))
        {
            double halfHeight = ArcBlast.HalfHeight(standing, player);
            Near(ArcGunnery.CapsuleEntry(from, to, player.Location with { Z = player.Location.Z + halfHeight }, standing.Radius, halfHeight), player.Target, null);
        }

        return met;

        void Near(ArcCapsuleEntry? entry, ulong target, int? arc)
        {
            if (entry is { } touched)
            {
                Nearer(touched.Point, touched.Normal, new ThrownHit(touched.Point, target, arc));
            }
        }

        void Nearer(Vector3D point, Vector3D normal, ThrownHit body)
        {
            if (ArcRoutes.Distance(from, point) is var distance && distance <= nearest)
            {
                (nearest, met) = (distance, new MissileHit(point, normal, body));
            }
        }
    }

    private ArcBlastBody? Body(int index)
    {
        if (!_bodies.TryGetValue(index, out ArcBlastBody? body))
        {
            _bodies[index] = body = arcs.Body(index);
        }

        return body;
    }

    private void End(ThrownMissile missile, ThrownMissileEnding ending, Vector3D normal, string what, double now)
    {
        missile.End(ending, normal, now);
        Events.Add(string.Create(CultureInfo.InvariantCulture,
            $"{missile.Grenade.Item} #{missile.Grenade.Index} of {missile.Grenade.Owner.Id} {what} at ({missile.Location.X:0}, {missile.Location.Y:0}, {missile.Location.Z:0}) after {missile.MovedAt - missile.LaunchedAt:0.00} s{(ending == ThrownMissileEnding.Dud ? ", a dud" : "")}"));
    }

    private static string Struck(ThrownHit? body) => body switch
    {
        { Arc: { } arc, PartId: { } part } => $"arc #{arc} part {part}",
        { Arc: { } arc } => $"arc #{arc}",
        { Target: var target } => $"player 0x{target:x}",
        _ => "the world",
    };

    // Where a missile ended; what it hit there is null for the world.
    private readonly record struct MissileHit(Vector3D Point, Vector3D Normal, ThrownHit? Body);
}
