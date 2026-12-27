using System.Globalization;
using Ares.Common.Game.Enemies;
using Ares.Common.Game.Players;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>
/// One ARC's ram. Once each time it goes into combat, or again and again (<see cref="ArcRamProfile.Repeats"/>), it charges at
/// its target, as soon as it sees it in range with the way clear: it stops, faces the target and winds up, which is its
/// warning, and goes straight at where the target is then and past it. The charge ends when it hits a player, when its time
/// is up, or when it is stopped, turned away or past its end; then it winds down, going after its target as before or keeping
/// away from it (<see cref="ArcRamProfile.AwayDistance"/>). One that keeps away also backs off from a target too near to
/// charge at, and charges once it is there. Some burn everyone near them while they charge (<see cref="ArcRam.Burn"/>).
/// </summary>
/// <param name="ram">The ram (game data).</param>
/// <param name="ability">Its capability.</param>
/// <param name="profile">When and how fast it charges.</param>
/// <param name="ground">What moves the ARC.</param>
/// <param name="sequence">The ARC's sequence.</param>
/// <param name="log">The ARC's log.</param>
internal sealed class ArcRamming(ArcRam ram, ArcAbility ability, ArcRamProfile profile, IArcCharger ground, ArcCapabilitySequence sequence, ArcFireLog log) : IArcAbility
{
    /// <summary>Name of the log line of each charge of an ARC, once it is over.</summary>
    public const string EventName = "raid_arc_ram";

    // Seconds between two looks at whether the way to its target is clear.
    private const double LookSeconds = 0.25;

    // From this age (seconds) on a charge ends early: when it is slower than this share of the fastest it was, this far
    // (centimetres) past its end, or turned away. Before, it is still gathering speed.
    private const double LeastSeconds = 1.5;
    private const double StalledShare = 0.3;
    private const double PastEnd = 100;

    // It goes to a place at least this much (centimetres) farther away than it needs to be to charge, and goes after its target for this long
    // (seconds) when it finds no way to more room.
    private const double SpareRoom = 80;
    private const double CorneredSeconds = 5;

    private readonly ArcAbilityRun _run = new(ability, ram.WindUpSeconds, ram.WindDownSeconds, sequence, log, ram.ReadySeconds);

    // Set when it rolls: only then can it keep away from its target.
    private readonly ArcRolling? _rolling = ground as ArcRolling;
    private bool _fighting;

    // It went into combat and has not charged since.
    private bool _eager;

    // It makes room between itself and a target that was too near to charge at.
    private bool _backsOff;
    private double _backsOffAgainAt = double.NegativeInfinity;
    private double _lookAt = double.NegativeInfinity;

    // Its charge: when and where it set out and which way, how far it goes, how fast it was, whether it is over, and whether
    // it goes faster than it otherwise would since.
    private double _startedAt;
    private double _updatedAt;
    private Double3 _from;
    private Double3 _way;
    private double _length;
    private double _fastest;
    private bool _over;
    private bool _rushes;

    // When it may charge again.
    private double _restedAt = double.NegativeInfinity;

    // Whom it runs into now.
    private readonly List<(ulong Target, Vector3D Middle)> _hit = [];

    /// <inheritdoc/>
    public ArcAbilityKind Kind => ArcAbilityKind.Ram;

    /// <inheritdoc/>
    public bool Idle => _run.Idle;

    /// <summary>Whether it keeps the ARC in its place: from its start to the charge.</summary>
    public bool HoldsStill => _run.Prepares;

    /// <summary>Whether it prepares, charges or still has the speed of its charge.</summary>
    public bool HoldsOthers => _run.Prepares || _rushes;

    private bool Charging => ground.Charge is not null;

    private double Speed => ground.Velocity.Length();

    // The share of its damage it deals at its speed now.
    private double Share => ram.DamageBySpeed ? Math.Min(Speed / profile.Gait.Speed, 1) : 1;

    // Whether it is fast enough to hit someone.
    private bool Hits => Charging && ram.Hits && Speed > ram.MinSpeed;

    /// <inheritdoc/>
    public void Update(double now, WorldArc arc, ArcSituation situation, IArcSurroundings world)
    {
        bool charged = Charging;
        Advance(now, situation);
        if (Charging && ram.Burn is { } burn)
        {
            BurnNear(arc, burn, world);
        }

        int hit = Hits ? RunInto(arc, world) : 0;
        if (charged && !Charging)
        {
            world.Log(EventName, arc, string.Create(CultureInfo.InvariantCulture, $"charged, hitting {hit} players"), now);
        }
    }

    private void Advance(double now, ArcSituation situation)
    {
        if (situation.Dead || situation.Stunned)
        {
            ground.Charge = null;
            _run.Halt(now);
            return;
        }

        bool fights = situation.InCombat;
        (_eager, _fighting) = (fights && (_eager || !_fighting), fights);
        _rushes = Charging || (_rushes && Speed > ground.ChaseSpeed);
        bool wants = _run.Idle && now >= _restedAt && !situation.Held && Works(situation) && (_eager || (fights && profile.Repeats));
        _backsOff = wants && BacksOff(now, situation);
        _rolling?.KeepsAway = profile.AwayDistance > 0 && (_run.WindsDown || _backsOff) ? new ArcRoom(profile.AwayDistance, profile.MinDistance + SpareRoom) : null;
        if (_run.Idle)
        {
            if (!wants || _backsOff || situation.TargetLocation is not { } target || !Ready(now, situation, target))
            {
                return;
            }

            _eager = false;
            _run.Start(now, situation.Target, target);
            return;
        }

        _restedAt = now + profile.RestSeconds;
        if (Charging)
        {
            Follow(now, situation);
        }

        if (_run.Update(now, _over))
        {
            SetOff(now, situation);
        }
    }

    // Hits every player it runs into, which ends the charge; how many those are.
    private int RunInto(WorldArc arc, IArcSurroundings world)
    {
        ArcPose pose = world.Pose(arc);
        double ahead = ram.LookAheadSeconds;
        Vector3D to = new(pose.Location.X + (pose.Velocity.X * ahead), pose.Location.Y + (pose.Velocity.Y * ahead), pose.Location.Z + (pose.Velocity.Z * ahead));
        _hit.Clear();
        world.Blast?.Ram(pose.Location, to, ram.Reach, world.Players, _hit);
        if (_hit.Count == 0)
        {
            return 0;
        }

        double share = Share;
        End();
        foreach ((ulong target, Vector3D middle) in _hit)
        {
            PlayerHit hit = new([.. ram.Damage.Select(damage => new PlayerDamagePart(damage.Type, damage.Amount * share))], Zone: null);
            world.Land(new ArcRamLanding(arc, target, pose.Location, middle, hit) { Push = new Push(ram.Force, PushedAlong(pose, middle)) });
        }

        return _hit.Count;
    }

    // Sets everyone near it whom nothing shields on fire, or keeps them burning.
    private void BurnNear(WorldArc arc, ArcRamBurn burn, IArcSurroundings world)
    {
        Vector3D middle = ground.Middle.ToVector3D();
        HashSet<ulong> near = [.. world.Blast?.Shocked(middle, burn.Radius, world.Players) ?? []];
        foreach (ArcSensedPlayer player in world.Players.Where(player => near.Contains(player.Target)))
        {
            world.Land(new ArcBurnLanding(arc, player.Target, burn.Effect, middle, player.Location));
        }
    }

    // Which way a charge pushes whom it runs into: halfway between the way it goes and straight away from it.
    private static Vector3D PushedAlong(ArcPose pose, Vector3D middle)
    {
        Double3 along = Double3.From(pose.Velocity).Normalized();
        Double3 away = (Double3.From(middle) - Double3.From(pose.Location)).Normalized();
        return (along + away).ToVector3D();
    }

    private void End()
    {
        ground.Charge = null;
        _over = true;
    }

    // Whether it makes room before it charges: from when it sees its target too near until it is where it went, or can't get
    // there. It does not for a target too far above or below it to charge at from anywhere.
    private bool BacksOff(double now, ArcSituation situation)
    {
        if (_backsOff && _rolling is { Cornered: true })
        {
            _backsOffAgainAt = now + CorneredSeconds;
        }

        if (_rolling is null || profile.AwayDistance <= 0 || situation.TargetLocation is not { } target || now < _backsOffAgainAt || !_rolling.Level(target))
        {
            return false;
        }

        return DistanceTo(target) < profile.MinDistance ? _backsOff || situation.TargetVisible : _backsOff && _rolling.Withdraws;
    }

    private double DistanceTo(Vector3D target) => ((Double3.From(target) - ground.Middle) with { Z = 0 }).Length();

    // Whether enough of its parts are unbroken for it to work.
    private bool Works(ArcSituation situation) => ArcCapabilityRules.Works(ram.PartIds, ram.RequiredIntactness, situation.Health);

    // Whether its target is in range, seen and straight ahead.
    private bool Ready(double now, ArcSituation situation, Vector3D target)
    {
        if (!situation.TargetVisible || now < _lookAt)
        {
            return false;
        }

        double distance = DistanceTo(target);
        if (distance < profile.MinDistance || distance > profile.MaxDistance)
        {
            return false;
        }

        _lookAt = now + LookSeconds;
        return ground.Straight(target);
    }

    // The charge starts, at where its target is now; without a target, or a leg to run on, it does not work.
    private void SetOff(double now, ArcSituation situation)
    {
        Double3 to = WayToTarget(ground.Middle, situation);
        _run.Works = ground.Moves && to != default;
        _over = !_run.Works;
        if (_over)
        {
            return;
        }

        (_startedAt, _updatedAt, _from, _way, _fastest) = (now, now, ground.Middle, to.Normalized(), 0);
        _length = to.Length() + ram.Overshoot;
        ground.Charge = new ArcCharge((_from + (_way * _length)).ToVector3D(), profile.Gait);
        _rushes = true;
    }

    // Moves the end of the charge after the target, as fast as the ram lets it, and ends the charge when it is over.
    private void Follow(double now, ArcSituation situation)
    {
        Double3 to = WayToTarget(_from, situation);
        if (to != default)
        {
            _length = to.Length() + ram.Overshoot;
            if (ram.TrackingSpeed > 0 && ground.Charge is { } charge)
            {
                Double3 end = Double3.From(charge.Destination);
                Double3 off = _from + (to.Normalized() * _length) - end;
                double most = ram.TrackingSpeed * (now - _updatedAt);
                ground.Charge = charge with { Destination = (off.Length() <= most ? end + off : end + (off.Normalized() * most)).ToVector3D() };
            }
        }

        _updatedAt = now;
        double speed = Speed;
        _fastest = Math.Max(_fastest, speed);
        double passed = now - _startedAt;
        if (passed >= ram.MaxSeconds || (passed >= LeastSeconds && (speed < _fastest * StalledShare || (ground.Middle - _from).Length() > _length + PastEnd || Turned())))
        {
            End();
        }
    }

    // The level way from a place to its target; none without one.
    private static Double3 WayToTarget(Double3 from, ArcSituation situation) =>
        situation.TargetLocation is { } target ? (Double3.From(target) - from) with { Z = 0 } : default;

    // Whether it goes another way than it set out.
    private bool Turned()
    {
        Double3 way = ArcHoverMath.SafeNormal2D(ground.Velocity);
        return way != default && Math.Acos(Math.Clamp(Double3.Dot(way, _way), -1, 1)) * 180 / Math.PI > ram.MaxTurnDegrees;
    }
}
