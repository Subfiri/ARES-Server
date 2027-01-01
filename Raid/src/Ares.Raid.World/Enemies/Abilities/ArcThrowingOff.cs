using System.Globalization;
using Ares.Common.Game.Enemies;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>
/// An ARC that throws players off who stand on it: once one of them stood there for long enough, or hurt it enough from up
/// there, it pushes everyone on it away, half the way it faces and half away from its middle, or shakes its head and flings
/// them to its right. It keeps moving and firing meanwhile. Who stands on it is told by their client, which says that they
/// stand on something that can move, and by where they are. One that an operator carries throws no one off: it is a platform
/// then.
/// </summary>
/// <param name="ability">Its capability.</param>
/// <param name="profile">When it does so, and how.</param>
/// <param name="ground">How it is moved, for one that shakes its head.</param>
/// <param name="gun">Its gun, for one that waits for it, or null.</param>
/// <param name="sequence">The ARC's sequence.</param>
/// <param name="log">The ARC's log.</param>
internal sealed class ArcThrowingOff(ArcThrowOff ability, ArcThrowOffProfile profile, ArcGround? ground, ArcGun? gun, ArcCapabilitySequence sequence, ArcFireLog log) : IArcAbility
{
    // Name of the log line of each time an ARC throws players off.
    private const string EventName = "raid_arc_throw_off";

    // How often it looks whether it is time to, in seconds.
    private const double LookSeconds = 1;

    // How far above its middle a player on it can be at most, in centimetres: whoever is higher stands on something else.
    private const double HighestAbove = 500;

    // How much of the way from where it faces to away from its middle it pushes, and how much of the height between them counts.
    private const double AwayShare = 0.5;
    private const double HeightShare = 0.1;

    private readonly ArcAbilityRun _run = new(new ArcAbility(ability.CapabilityId, ArcThrowOff.States), profile.WindUpSeconds, profile.WindDownSeconds, sequence, log);

    // Who stands on it, or did a moment ago, by their target component.
    private readonly Dictionary<ulong, Rider> _riders = [];
    private double _lookAt;

    // When it shakes its head and when that flings the players off it, while that is still to come.
    private double? _shakeAt;
    private double? _flingAt;

    /// <inheritdoc/>
    public ArcAbilityKind Kind => ArcAbilityKind.ThrowOff;

    /// <inheritdoc/>
    public bool Idle => _run.Idle;

    /// <inheritdoc/>
    public bool HoldsStill => false;

    /// <inheritdoc/>
    public bool HoldsOthers => false;

    /// <summary>When a player was on it last, by the raid clock in seconds; negative infinity for never.</summary>
    public double TouchedAt { get; private set; } = double.NegativeInfinity;

    /// <summary>A player hurt the ARC's frame, which counts while they are on it or got off it only a moment ago.</summary>
    /// <param name="pawn">Network id of the player's character.</param>
    /// <param name="damage">How much.</param>
    public void Hurt(uint pawn, double damage)
    {
        foreach (Rider rider in _riders.Values)
        {
            rider.Damage += rider.Pawn == pawn ? damage : 0;
        }
    }

    /// <inheritdoc/>
    public void Update(double now, WorldArc arc, ArcSituation situation, IArcSurroundings world)
    {
        if (situation.Dead || situation.Lifted)
        {
            _riders.Clear();
            Stop(now);
            return;
        }

        Watch(now, arc, world);
        if (situation.Health[ability.PartId] <= 0)
        {
            Stop(now);
            return;
        }

        if (_run.Idle)
        {
            Look(now, situation);
            return;
        }

        if (_run.Update(now, over: _shakeAt is null && _flingAt is null))
        {
            _run.Works = true;
            if (profile.Shake is { } start)
            {
                _shakeAt = now + start.DelaySeconds;
                return;
            }

            Throw(now, arc, world);
        }

        if (profile.Shake is { } shake)
        {
            Shake(now, shake, arc, world);
        }
    }

    // Shakes its head once it is time to, if someone is still on it by then, and flings them off halfway through.
    private void Shake(double now, ArcHeadShake shake, WorldArc arc, IArcSurroundings world)
    {
        if (now >= _shakeAt)
        {
            _shakeAt = null;
            if (Carries(now, due: false))
            {
                ground?.ShakeHead(shake.Degrees, shake.Seconds);
                _flingAt = now + (shake.Seconds / 2);
            }
        }

        if (_flingAt is not { } flingAt || now < flingAt)
        {
            return;
        }

        _flingAt = null;
        Throw(now, arc, world);
    }

    private void Stop(double now)
    {
        (_shakeAt, _flingAt) = (null, null);
        _run.Halt(now);
    }

    // Starts it when it is time to.
    private void Look(double now, ArcSituation situation)
    {
        if (now < _lookAt)
        {
            return;
        }

        _lookAt = now + LookSeconds;
        bool waits = profile.WaitsForGun && gun is { Control.Phase: ArcFirePhase.CoolingDown };
        if (!waits && (!profile.CombatOnly || situation.InCombat) && Carries(now, due: true))
        {
            _run.Start(now, situation.Target, situation.TargetLocation ?? default);
        }
    }

    // Whether someone is on it right now, or someone who stood there for long enough or hurt it enough.
    private bool Carries(double now, bool due) =>
        _riders.Values.Any(rider => rider.SeenAt >= now && (!due || now - rider.Since >= profile.OnTopSeconds || rider.Damage >= profile.OnTopDamage));

    // Forgets those who got off a while ago, and notes who is on it now. Nothing pushes a player who is down, so they don't count.
    private void Watch(double now, WorldArc arc, IArcSurroundings world)
    {
        foreach ((ulong target, Rider rider) in _riders)
        {
            if (now - rider.SeenAt > profile.ForgetSeconds)
            {
                _riders.Remove(target);
            }
        }

        foreach (ArcSensedPlayer player in world.Players)
        {
            if (!player.OnMovingObject || player.Status != PlayerStateStatus.Alive || !IsAbove(player, world.Pose(arc)))
            {
                continue;
            }

            if (!_riders.TryGetValue(player.Target, out Rider? rider))
            {
                _riders[player.Target] = rider = new Rider(player.Pawn, now);
            }

            (rider.SeenAt, rider.Location, TouchedAt) = (now, player.Location, now);
        }
    }

    private bool IsAbove(ArcSensedPlayer player, ArcPose pose)
    {
        Double3 way = Double3.From(player.Location) - Double3.From(pose.Location);
        return way.Z is > 0 and <= HighestAbove && (way with { Z = 0 }).Length() <= profile.Reach;
    }

    // Throws everyone off who is on it right now.
    private void Throw(double now, WorldArc arc, IArcSurroundings world)
    {
        ArcPose pose = world.Pose(arc);
        int thrown = 0;
        foreach ((ulong target, Rider rider) in _riders)
        {
            if (rider.SeenAt < now)
            {
                continue;
            }

            world.Land(new ArcThrowLanding(arc, target, profile.Shake is { } shake ? Fling(pose, shake) : Shove(pose, rider)));
            thrown++;
        }

        world.Log(EventName, arc, string.Create(CultureInfo.InvariantCulture, $"throws off the players on it: {thrown}"), now);
    }

    private Push Shove(ArcPose pose, Rider rider)
    {
        Double3 ahead = new(Math.Cos(pose.Yaw) * Math.Cos(pose.Pitch), Math.Sin(pose.Yaw) * Math.Cos(pose.Pitch), Math.Sin(pose.Pitch));
        Double3 way = Double3.From(rider.Location) - Double3.From(pose.Location);
        Double3 away = ArcHoverMath.SafeNormal(way with { Z = way.Z * HeightShare });
        return new Push(profile.Push, ((ahead * (1 - AwayShare)) + (away * AwayShare)).ToVector3D());
    }

    // To its right, whose head is level again by then, and up.
    private static Push Fling(ArcPose pose, ArcHeadShake shake) =>
        Push.Throw(new Vector3D(-Math.Sin(pose.Yaw) * shake.ThrowSpeed, Math.Cos(pose.Yaw) * shake.ThrowSpeed, shake.ThrowRise));

    // A player on it.
    private sealed class Rider(uint pawn, double since)
    {
        // Network id of their character.
        public uint Pawn { get; } = pawn;

        // Since when they are on it.
        public double Since { get; } = since;

        // When they were last seen on it, and where.
        public double SeenAt { get; set; }

        public Vector3D Location { get; set; }

        // How much they hurt its frame from up there.
        public double Damage { get; set; }
    }
}
