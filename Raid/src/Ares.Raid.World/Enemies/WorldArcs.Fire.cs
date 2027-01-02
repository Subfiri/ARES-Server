using System.Globalization;
using System.Text.Json.Nodes;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies;

/// <summary>A line of the raid log about one fire pattern of an ARC, written once its firing ends.</summary>
/// <param name="Arc">The ARC's index in <see cref="WorldArcs.All"/>.</param>
/// <param name="Class">The ARC.</param>
/// <param name="Pattern">How the pattern went.</param>
public readonly record struct ArcShotLogEntry(int Arc, ArcClass Class, ArcPatternSummary Pattern)
{
    /// <summary>
    /// The line's fields: the ARC, its target (hexadecimal <see cref="ArcAiState.TargetComponentName"/> component), the
    /// distance to it at the start (metres), whether the operator forced it, the shots planned and fired, the shots whose
    /// path passed through the target, what cut it short (null for a full pattern) and the raid clock at its start and end.
    /// </summary>
    /// <returns>The fields.</returns>
    public JsonObject ToJson() => new()
    {
        ["arc"] = Arc,
        ["class"] = Class.Name,
        ["target"] = string.Create(CultureInfo.InvariantCulture, $"0x{Pattern.Target:x}"),
        ["distance_m"] = Math.Round(Pattern.Distance / 100, 1),
        ["forced"] = Pattern.Forced,
        ["planned"] = Pattern.Planned,
        ["shots"] = Pattern.Shots,
        ["would_hit"] = Pattern.ReachedTarget,
        ["interrupted"] = Pattern.Interruption,
        ["started"] = Math.Round(Pattern.StartedAt, 2),
        ["clock"] = Math.Round(Pattern.EndedAt, 2),
    };
}

/// <summary>A bullet of an ARC that flew into a player, whether it was fired at them or not.</summary>
/// <param name="Arc">The ARC's index in <see cref="WorldArcs.All"/>.</param>
/// <param name="Class">The ARC.</param>
/// <param name="ArcGuid">The ARC's actor.</param>
/// <param name="Target">The player's <see cref="ArcAiState.TargetComponentName"/> component.</param>
/// <param name="Weapon">The weapon that fired it.</param>
/// <param name="Muzzle">Where it was fired from, in world centimetres.</param>
/// <param name="Impact">Where it entered the player's capsule, in world centimetres.</param>
/// <param name="Normal">The capsule's surface normal there (unit).</param>
/// <param name="HeightFraction">Height of the entry on the capsule, from 0 at its bottom to 1 at its top.</param>
/// <param name="ArrivesAt">Raid clock when it entered it.</param>
public sealed record ArcBulletHit(int Arc, ArcClass Class, ulong ArcGuid, ulong Target, ArcWeapon Weapon, Vector3D Muzzle, Vector3D Impact, Vector3D Normal,
    double HeightFraction, double ArrivesAt);

/// <summary>
/// ARC weapon fire (<see cref="ArcGun"/>): each ARC with a weapon (<see cref="ArcBuild.Weapon"/>) fires patterns at its
/// target while in combat, after its other passes each advance. Clients learn of it from its fire log
/// (<see cref="FireLog"/>) and its turret aim in its blackboard. Each bullet flies on every advance
/// (<see cref="ArcBulletFlight"/>) until it enters a player, whoever stands in its way then (<see cref="BulletLanded"/>),
/// or arrives where it hits the world, traced on the collision (<see cref="ArcImpactMessage"/>). Each pattern is logged
/// (<see cref="ShotEvents"/>).
/// </summary>
public sealed partial class WorldArcs
{
    /// <summary>Name of the log line of each fire pattern of an ARC.</summary>
    public const string ShotEventName = "raid_arc_shot";

    // Most bullets in flight; the oldest are dropped.
    private const int MaxFlyingBullets = 1024;

    private readonly List<FlyingBullet> _flying = [];

    /// <summary>Where the bullets that fly into a player land; without, they land nowhere.</summary>
    public Action<ArcBulletHit>? BulletLanded { get; init; }

    /// <summary>Where the bullets that hit the world land, once they get there.</summary>
    public Action<ArcWeapon, ArcBulletImpact>? WorldStruck { get; init; }

    /// <summary>Told of each bullet once it ended, in a player, in the world or at its range: what fired it, its muzzle and where it ended.</summary>
    public Action<ArcWeapon, Vector3D, Vector3D>? BulletFlew { get; init; }

    /// <summary>The raid's fire patterns to log, each once its firing ended.</summary>
    public EventLog<ArcShotLogEntry> ShotEvents { get; } = [];

    /// <summary>An ARC's fire messages, for the clients that have its channel open.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>Its log.</returns>
    public ArcFireLog FireLog(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return _motions[arc.Index].FireLog;
    }

    /// <summary>
    /// Makes an ARC run one full fire pattern at a player now (operator test), whatever its awareness: from its next advance
    /// it is held in combat on the player, which turns it toward them, and starts at once without its start delay or sight;
    /// only losing its weapon, the player or its life cuts the pattern short. Once the pattern stops, the hold it had
    /// before comes back, unless the operator changed it meanwhile.
    /// </summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="target">The target player's AI target component NetGUID.</param>
    /// <returns>Whether it starts (false when it cannot fire: dead, wreck, no weapon, already firing).</returns>
    public bool ForceFire(WorldArc arc, ulong target)
    {
        ArgumentNullException.ThrowIfNull(arc);
        ArcMotion motion = _motions[arc.Index];
        if (target != 0 && !_arcs[arc.Index].Destroyed && !IsWreck(arc) && motion.Flame is { } flamer)
        {
            return ForceFlame(arc, motion, flamer, target);
        }

        if (target == 0 || _arcs[arc.Index].Destroyed || IsWreck(arc) || motion.Gun?.Control is not { Phase: ArcFirePhase.Idle, ForcePending: false } control
            || motion.Health is not { } health || ArcGun.IntactPart(control.Weapon, health.Health) is null)
        {
            return false;
        }

        ArcForcedAlertness hold = new(ArcAiState.Combat, target);
        ArcForcedAlertness? previous = motion.Forced;
        if (!ForceAlertness(arc, hold))
        {
            return false;
        }

        control.Hold = (hold, control.Hold?.Previous ?? previous);
        control.ForcePending = true;
        return true;
    }

    /// <summary>Which clients see an ARC's shots: bullet effects within the first range of the muzzle, impact effects within the second of the impact.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The ranges, in centimetres.</returns>
    public (double BulletEffectRange, double ImpactEffectRange) ShotAudience(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        ArcBuild build = _builds[arc.Class];
        return build.Profile.Shooting is { } profile ? (profile.BulletEffectRange, profile.ImpactEffectRange)
            : build is { Shrapnel: not null, Profile.Shrapnel: { } thrown } && arc.Class.Shrapnel is not null ? (thrown.BulletEffectRange, thrown.ImpactEffectRange)
            : build is { Hazards.Mines: not null, Profile.Hazards: { } laid } ? (laid.BulletEffectRange, laid.ImpactEffectRange)
            : (0, 0);
    }

    /// <summary>
    /// An ARC's turret aim now: one entry per gun part of its weapon from the start of a pattern to its stop (tracking until
    /// ready, then holding the locked aim point), none otherwise. The entries name the pattern's target only while it is the
    /// target the ARC shows. An ARC with a scanner always has one entry, for the scanner, and one whose head turns on its body
    /// has one for its head before all others.
    /// </summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The turret aim.</returns>
    public ArcTurretAim TurretAim(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        ArcTurretAim guns = GunAim(arc);
        if (arc.Class.HeadPartId is not { } head || _motions[arc.Index].Ground?.LooksAt is not { } place)
        {
            return guns;
        }

        int stamp = AimStamp(ArcPartFacing.StampsPerSecond, _motions[arc.Index].Ground is { Settled: true } && Perception(arc).Alertness == ArcAiState.Idle);
        return new ArcTurretAim([new ArcGunAim(head, ArcTurretAim.Locked, place, (ArcTurretAim.NeutralOffset, ArcTurretAim.NeutralOffset, ArcTurretAim.NeutralOffset), stamp,
            AiState(arc).Target, 0), .. guns.Guns]);
    }

    // The stamp of an aim now. That of an aim at rest rises once a second, so that clients get no frames for nothing in between.
    private int AimStamp(double perSecond, bool rests)
    {
        double seconds = Math.Max(0, (_now ?? _worldStart) - _worldStart);
        return (int)((rests ? Math.Floor(seconds) : seconds) * perSecond);
    }

    private ArcTurretAim GunAim(WorldArc arc)
    {
        if (_motions[arc.Index].Flame is { } flamer)
        {
            return FlameAim(arc, flamer.Control);
        }

        if (_motions[arc.Index].Scanner is { } scanner)
        {
            return ScannerAim(arc, scanner);
        }

        if (_motions[arc.Index].SelfDestruct is { Started: true } selfDestruct)
        {
            return SelfDestructAim(arc, selfDestruct);
        }

        if ((_motions[arc.Index].Lasers?.Aim ?? _motions[arc.Index].DeadEye?.Aim) is { } laser)
        {
            return LaserAim(arc, laser);
        }

        if (_motions[arc.Index] is { Ground: ArcStanding { Shells: { } next } } shelling && shelling.Abilities.OfType<ArcBarraging>().FirstOrDefault() is { } barrage)
        {
            return IsWreck(arc) ? ArcTurretAim.None : BarrageAim(arc, barrage, next);
        }

        if (_motions[arc.Index].Gun is not { Fires: true, Control: var control })
        {
            return _motions[arc.Index] is { Ground: ArcStanding standing, Gun: { } resting } && !IsWreck(arc) ? RestingAim(arc, standing, resting.Control) : ArcTurretAim.None;
        }

        ulong target = control.Target == AiState(arc).Target ? control.Target : 0;
        int mode = control.Locked ? ArcTurretAim.Locked : ArcTurretAim.Tracking;
        return new ArcTurretAim([.. control.Weapon.PartIds.Select(part => new ArcGunAim(part, mode, control.AimPoint,
            (ArcTurretAim.NeutralOffset, ArcTurretAim.NeutralOffset, ArcTurretAim.NeutralOffset), control.Stamp, target, arc.Class.TurretAimKind))]);
    }

    // Its gun turns to the next place of its barrage, and stays on the last one afterwards.
    private ArcTurretAim BarrageAim(WorldArc arc, ArcBarraging barrage, Vector3D place)
    {
        int stamp = AimStamp(ArcPartFacing.StampsPerSecond, rests: barrage.Idle);
        return new ArcTurretAim([new ArcGunAim(arc.Class.BarrageAimPartId, ArcTurretAim.Locked, place,
            (ArcTurretAim.NeutralOffset, ArcTurretAim.NeutralOffset, ArcTurretAim.NeutralOffset), stamp, 0, arc.Class.TurretAimKind)]);
    }

    // Its laser follows the target by itself, or points at the place the beam is to go.
    private ArcTurretAim LaserAim(WorldArc arc, ArcLaserAim laser)
    {
        int stamp = AimStamp(_builds[arc.Class].Profile.Shooting?.AimStampPerSecond ?? 0, rests: false);
        return new ArcTurretAim([new ArcGunAim(laser.PartId, laser.Tracks ? ArcTurretAim.Tracking : ArcTurretAim.Locked, laser.Place,
            (ArcTurretAim.NeutralOffset, ArcTurretAim.NeutralOffset, ArcTurretAim.NeutralOffset), stamp, laser.Target == AiState(arc).Target ? laser.Target : 0, arc.Class.TurretAimKind)]);
    }

    // Where a standing ARC's gun points while it does not fire: at its guard point or where it noticed something, or after
    // the target clients turn it to themselves. The stamp rises once a second.
    private ArcTurretAim RestingAim(WorldArc arc, ArcStanding standing, ArcFireControl control)
    {
        ArcPerception perception = Perception(arc);
        ulong target = perception.Alertness == ArcAiState.Idle || !perception.TargetVisible ? 0 : AiState(arc).Target;
        Vector3D aim = perception.Alertness == ArcAiState.Idle ? standing.GuardPoint : standing.AimPoint(standing.Eye, perception.LastKnownLocation ?? standing.GuardPoint, 0);
        int stamp = AimStamp(control.Profile.AimStampPerSecond, rests: true);
        return new ArcTurretAim([.. control.Weapon.PartIds.Select(part => new ArcGunAim(part, target == 0 ? ArcTurretAim.Locked : ArcTurretAim.Tracking, aim,
            (ArcTurretAim.NeutralOffset, ArcTurretAim.NeutralOffset, ArcTurretAim.NeutralOffset), stamp, target, 0))]);
    }

    // The gun of a new ARC: none without a weapon or a shooting profile.
    private ArcGun? GunOf(ArcClass arc, ArcGround? ground, ArcCapabilitySequence sequence, ArcFireLog log, int seed) =>
        _builds[arc] is { Weapon: { } weapon, Profile.Shooting: { } profile }
            ? new ArcGun(new ArcFireControl(weapon, arc.TurretStates[weapon.StateMachineClass], profile, sequence, log, _worldStart, seed), ground)
            : null;

    // The bullets in flight fly on, in the order they were fired; those that flew into a player land, and those that reached
    // their world impact tell clients.
    private void Land(double now)
    {
        if (_flying.Count == 0)
        {
            return;
        }

        IReadOnlyList<ArcSensedPlayer> players = Players?.Invoke() ?? [];
        List<ArcBulletHit> landed = [];
        foreach ((WorldArc arc, ArcWeapon weapon, Vector3D muzzle, double firedAt, ArcBulletFlight flight) in _flying)
        {
            if (flight.Advance(now - firedAt, players) is { } met)
            {
                landed.Add(new ArcBulletHit(arc.Index, arc.Class, arc.Guid, met.Target, weapon, muzzle, met.Entry.Point, met.Entry.Normal,
                    met.Entry.HeightFraction, firedAt + met.Seconds));
                ArcBulletImpact struck = new(met.Entry.Point, Double3.From(met.Entry.Normal).ToVector3(),
                    (Double3.From(met.Entry.Point) - Double3.From(muzzle)).Normalized().ToVector3(), met.Seconds);
                _motions[arc.Index].FireLog.Add(new ArcPlayerHitMessage(firedAt + met.Seconds, met.Target, muzzle, struck, weapon.Ability.ProjectileClass));
            }
            else if (flight is { Ended: true, Impact: { } impact })
            {
                _motions[arc.Index].FireLog.Add(new ArcImpactMessage(firedAt + impact.Seconds, impact, weapon.Ability.ProjectileClass));
                WorldStruck?.Invoke(weapon, impact);
            }

            if (flight.Ended)
            {
                BulletFlew?.Invoke(weapon, muzzle, flight.Location);
            }
        }

        _flying.RemoveAll(bullet => bullet.Flight.Ended);
        foreach (ArcBulletHit hit in landed)
        {
            BulletLanded?.Invoke(hit);
        }
    }

    private void Launch(FlyingBullet bullet)
    {
        if (_flying.Count >= MaxFlyingBullets)
        {
            _flying.RemoveAt(0);
        }

        _flying.Add(bullet);
    }

    // A bullet in flight: the ARC and weapon that fired it, from where and when.
    private readonly record struct FlyingBullet(WorldArc Arc, ArcWeapon Weapon, Vector3D Muzzle, double FiredAt, ArcBulletFlight Flight);
}
