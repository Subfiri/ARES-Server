using System.Globalization;
using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Enemies.Movement.Floating;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Enemies;

/// <summary>The abilities of the raid's ARCs (<see cref="IArcAbility"/>), and what they reach of the raid.</summary>
public sealed partial class WorldArcs : IArcSurroundings
{
    private static readonly ArcAbilityKind[] s_weapons = [ArcAbilityKind.Gun, ArcAbilityKind.Shotgun, ArcAbilityKind.Flamethrower];
    private static readonly ArcAbilityKind[] s_otherAbilities = [.. Enum.GetValues<ArcAbilityKind>().Except(s_weapons)];

    private readonly List<ArcSensedPlayer> _seen = [];

    // The ARCs that blow themselves up once the abilities of the kind that is moved on are through.
    private readonly List<(WorldArc Arc, ArcExplosion Explosion)> _exploding = [];

    // The players flames touch, who burn then as well.
    private readonly List<ArcFlameHit> _burning = [];

    // The players as the abilities of the kind that is moved on found them.
    private IReadOnlyList<ArcSensedPlayer>? _abilityPlayers;

    /// <summary>Called for each player an ARC's charge hits.</summary>
    public Action<ArcRamLanding>? RamLanded { get; init; }

    /// <summary>Called each time an ARC's laser hurts a player.</summary>
    public Action<ArcLaserLanding>? LaserLanded { get; init; }

    /// <summary>Called in every tick for each player a walking ARC's body or leg touches.</summary>
    public Action<ArcBumpLanding>? BumpLanded { get; init; }

    /// <summary>Called in every tick for each player a charging ARC burns.</summary>
    public Action<ArcBurnLanding>? BurnLanded { get; init; }

    /// <summary>Called for each player an ARC throws off its back.</summary>
    public Action<ArcThrowLanding>? ThrowLanded { get; init; }

    /// <summary>The players ARCs can hold on to; without, they hold on to no one.</summary>
    public IArcGrabs? Grabs { get; init; }

    /// <summary>The map's collision; without, ARCs fly, shoot and see through everything.</summary>
    public CollisionWorld? Collision { get; }

    IReadOnlyList<ArcSensedPlayer> IArcSurroundings.Players => _abilityPlayers ??= Players?.Invoke() ?? [];

    /// <summary>The player an ARC holds on to.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The player's target component, 0 for none.</returns>
    public ulong HeldBy(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return _motions[arc.Index].Pounce?.Held ?? 0;
    }

    // The body and legs of a new ARC that hurt whom they run into; none for one that does not walk or whose do not.
    private ArcBodyHits? BodyHitsOf(ArcClass arc, ArcGround? ground) =>
        ground is ArcWalking walking && _builds[arc] is { Walker.BodyHit: { } hits, Profile.BodyHits: { } profile } ? new ArcBodyHits(hits, profile, walking, PlayerStartCapsule.Group) : null;

    // The ram of a new ARC; none for one that does not charge.
    private ArcRamming? RammingOf(ArcClass arc, ArcGround? ground, ArcCapabilitySequence sequence, ArcFireLog log) =>
        ground is IArcCharger charger && arc.Ram is { } ability && _builds[arc] is { Ram: { } ram, Profile.Ram: { } profile }
            ? new ArcRamming(ram, ability, profile, charger, sequence, log)
            : null;

    // The shotgun of a new ARC, next to its gun; none for one without.
    private ArcShotgun? ShotgunOf(ArcClass arc, ArcGun? gun, ArcGround? ground, ArcCapabilitySequence sequence, ArcFireLog log, int seed) =>
        arc.Shotgun is { } ability && _builds[arc] is { Shotgun: { Pellets: { } pellets } weapon, Profile: { Shotgun: { } profile, Shooting: { } shooting } }
            ? new ArcShotgun(weapon, pellets, ability, profile, new ArcTargetBody(shooting.AimHeight, shooting.TargetRadius, shooting.TargetHalfHeight), gun, ground, sequence, log, seed)
            : null;

    // The shrapnel blast of a new ARC; none for one that throws none.
    private ArcShrapnelBlast? ShrapnelOf(ArcClass arc, ArcCapabilitySequence sequence, ArcFireLog log, int seed) =>
        arc.Shrapnel is { } ability && _builds[arc] is { Shrapnel: { } shrapnel, Profile.Shrapnel: { } profile }
            ? new ArcShrapnelBlast(shrapnel, ability, profile, sequence, log, seed)
            : null;

    // The barrage of a new ARC; none for one that does not shell the ground.
    private ArcBarraging? BarrageOf(ArcClass arc, ArcGround? ground, ArcCapabilitySequence sequence, ArcFireLog log, int seed) =>
        ground is ArcStanding standing && arc.Barrage is { } ability && _builds[arc] is { Barrage: { Barrage: { } barrage } weapon, Profile.Barrage: { } profile }
            ? new ArcBarraging(weapon, barrage, ability, profile, standing, sequence, log, seed)
            : null;

    // The self-destruct of a new ARC; none for one that does not blow itself up.
    private ArcSelfDestruct? SelfDestructOf(ArcClass arc, ArcGround? ground, ArcCapabilitySequence sequence, ArcFireLog log) =>
        _builds[arc] is { SelfDestruct: { } explosion, Profile.SelfDestruct: { } profile }
            ? new ArcSelfDestruct(explosion, arc.TurretStates[explosion.StateMachineClass], profile, log) { Sequence = sequence, Rolling = ground as ArcRolling }
            : null;

    // The shockwaves of a new ARC it has a capability and game data for, and its jumps if it walks; none for one with neither.
    private ArcShockwavesAndJumps? ShockwavesAndJumpsOf(ArcClass arc, ArcGround? ground, CollisionWorld? collision, ArcCapabilitySequence sequence, ArcFireLog log, int seed)
    {
        ArcShockwave[] waves =
        [
            .. from ability in arc.Shockwaves
               join wave in _builds[arc].Explosions on ability.CapabilityId equals wave.CapabilityId
               select new ArcShockwave(wave, ability, _builds[arc].Profile.Shockwaves.FirstOrDefault(tuned => tuned.CapabilityId == wave.CapabilityId), sequence, log),
        ];
        ArcJumping? jumping = ground is ArcWalking { Stride: IArcJumper stride } walking && arc.Jumps.Count > 0 && _builds[arc] is { Jumps: { Count: > 0 } jumps, Profile.Jump: { } profile }
            ? new ArcJumping(jumps, arc.Jumps, profile, walking, stride, collision, sequence, log, seed)
            : null;
        return waves.Length == 0 && jumping is null ? null : new ArcShockwavesAndJumps(waves, jumping);
    }

    // The stomp of a new ARC; none for one that does not stomp.
    private ArcStomping? StompingOf(ArcClass arc, ArcGround? ground, ArcCapabilitySequence sequence, ArcFireLog log) =>
        ground is ArcWalking { Stride: IArcStomper stride } && arc.Stomp is { } ability && _builds[arc] is { Stomp: { Stomp: { } stomp } blow, Profile.Stomp: { } profile }
            ? new ArcStomping(blow, stomp, ability, profile, stride, sequence, log)
            : null;

    // The lasers of a new ARC it has a capability, game data and a profile for; none for one without any.
    private ArcLasers? LasersOf(ArcClass arc, ArcGround? ground, ArcGun? gun, ArcCapabilitySequence sequence, ArcFireLog log, int seed)
    {
        if (_builds[arc] is not { Lasers: { Count: > 0 } lasers, Profile: { Lasers: { } profile, Shooting: { } shooting } })
        {
            return null;
        }

        ArcTargetBody body = new(shooting.AimHeight, shooting.TargetRadius, shooting.TargetHalfHeight);
        ArcLaserOption[] options =
        [
            .. from ability in arc.Lasers
               join laser in lasers on ability.CapabilityId equals laser.CapabilityId
               join choice in profile.Choices on laser.CapabilityId equals choice.CapabilityId
               select new ArcLaserOption(laser, ability, choice, body, sequence, log),
        ];
        return options.Length == 0 ? null : new ArcLasers(options, profile, body, gun, new ArcLaserMount(ground, shooting, profile.AimDegrees), log, seed);
    }

    // The laser of a new ARC for several targets; none for one without.
    private ArcDeadEye? DeadEyeOf(ArcClass arc, ArcGround? ground, ArcCapabilitySequence sequence, ArcFireLog log) =>
        arc.DeadEye is { } ability && _builds[arc] is { Lasers: var lasers, Profile: { Lasers: { DeadEye: { } choice } profile, Shooting: { } shooting } }
            && lasers.FirstOrDefault(laser => laser.CapabilityId == ability.CapabilityId) is { Volley: { } volley } several
                ? new ArcDeadEye(several, volley, ability, profile, choice, new ArcTargetBody(shooting.AimHeight, shooting.TargetRadius, shooting.TargetHalfHeight),
                    new ArcLaserMount(ground, shooting, profile.AimDegrees), sequence, log)
                : null;

    // The dome of a new ARC; none for one without.
    private IArcShield? ShieldOf(ArcClass arc, ArcGround? ground, ArcDeadEye? deadEye, ArcCapabilitySequence sequence, ArcFireLog log) => _builds[arc].Profile switch
    {
        { Shield: { } profile } when arc.Shield is { } ability => new ArcShield(ability, profile, sequence, log),
        { ReactiveShield: { } reactive } when arc.ShieldsByItself => new ArcReactiveShield(reactive, deadEye) { Wanted = ground is ArcFerrying ferry ? ferry.IsHurried : null },
        _ => null,
    };

    // The feet of a new ARC that hurt; none for one whose feet do not.
    private ArcTrampling? TramplingOf(ArcClass arc, ArcGround? ground) =>
        ground is ArcWalking { Stride: IArcTreader stride } && _builds[arc] is { Walker.Trample: { } trample, Profile.Trample: { } profile } ? new ArcTrampling(trample, profile, stride) : null;

    // What throws players off a new ARC they stand on; none for one that does not.
    private ArcThrowingOff? ThrowingOffOf(ArcClass arc, ArcGround? ground, ArcGun? gun, ArcCapabilitySequence sequence, ArcFireLog log) =>
        arc.ThrowOff is { } ability && _builds[arc].Profile.ThrowOff is { } profile ? new ArcThrowingOff(ability, profile, ground, gun, sequence, log) : null;

    // The pounce of a new ARC; none for one that does not crawl.
    private ArcPounce? PounceOf(ArcClass arc, ArcGround? ground, IArcMovement? movement, ArcFireLog log) =>
        ground is ArcCrawling crawling && movement is ArcCrawlingProfile { Gravity: var gravity } && arc.Crawler is { } abilities && _builds[arc].Profile.Pounce is { } profile
            ? new ArcPounce(abilities, profile, gravity, crawling, log)
            : null;

    // The alert and the call of a new ARC; none for one that calls no others in.
    private ArcCaller? CallerOf(ArcClass arc, ArcFireLog log, int seed) =>
        arc.Signals is { } signals && _builds[arc].Profile.Reinforcement is { } profile ? new ArcCaller(signals, profile, log, seed) : null;

    // The calls of a new ARC for others to its side; none for one without them.
    private ArcBackup? BackupOf(ArcClass arc, ArcCapabilitySequence sequence, ArcFireLog log) =>
        arc.Backup is { } backup && _builds[arc].Profile.Backup is { } profile ? new ArcBackup(backup.Calls, backup.PartId, profile, sequence, log) : null;

    // Moves on the abilities of every ARC, one kind after the other. Those of a sleeping ARC only while they are not idle.
    private void UpdateAbilities(double now, ArcAbilityKind[] kinds)
    {
        foreach (ArcAbilityKind kind in kinds)
        {
            (_abilityPlayers, _abilityThrown) = (null, null);
            _exploding.Clear();
            _burning.Clear();
            for (int index = 0; index < _arcs.Count; index++)
            {
                ArcMotion motion = _motions[index];
                foreach (IArcAbility ability in motion.Abilities)
                {
                    WorldArc arc = _arcs[index];
                    if (ability.Kind != kind)
                    {
                        continue;
                    }

                    if (arc.Destroyed)
                    {
                        ability.Abandon(now, arc, this);
                    }
                    else if (!(motion.Dormant && ability.Idle))
                    {
                        ArcSituation situation = SituationOf(arc) with { Held = AnotherHolds(arc.Class, motion, ability), Choice = ChoiceOf(motion) };
                        ability.Update(now, arc, motion.Helpless ? HelplessIn(motion, situation) : situation, this);
                    }
                }
            }

            foreach ((WorldArc arc, ArcExplosion explosion) in _exploding)
            {
                Explode(arc, explosion, now);
            }

            foreach (ArcFlameHit hit in _burning)
            {
                FlameLanded?.Invoke(hit);
            }
        }

        (_abilityPlayers, _abilityThrown) = (null, null);
    }

    // Whether another ability of an ARC is in the way of one: for an ARC with one attack at a time, any attack that has not
    // wound down yet. One that chooses its attacks among its moves sees one through before it chooses the next.
    private static bool AnotherHolds(ArcClass arc, ArcMotion motion, IArcAbility ability) =>
        motion.Abilities.Any(other => other != ability && (other.HoldsOthers || (arc.OneAttackAtATime && ChoiceOf(motion) is null && other is { Kind: ArcAbilityKind.Gun or ArcAbilityKind.Stomp or ArcAbilityKind.ShockwavesAndJumps or ArcAbilityKind.Laser, Idle: false })));

    // Whether an ability keeps an ARC where it is.
    private static bool AbilityHoldsStill(ArcMotion motion) => motion.Abilities.Any(ability => ability.HoldsStill);

    IReadOnlyList<ArcSensedPlayer> IArcSurroundings.SeenBy(WorldArc arc)
    {
        ArcPerception perception = Perception(arc);
        _seen.Clear();
        foreach (ArcSensedPlayer player in Players?.Invoke() ?? [])
        {
            bool seen = player.Target == perception.Target ? perception.TargetVisible : _motions[arc.Index].Senses?.PerceptionOf(player.Target).TargetVisible == true;
            if (player.Perceivable && seen)
            {
                _seen.Add(player);
            }
        }

        return _seen;
    }

    void IArcSurroundings.Launch(WorldArc arc, ArcWeapon weapon, Vector3D muzzle, double now, ArcBulletFlight flight) =>
        Launch(new FlyingBullet(arc, weapon, muzzle, now, flight));

    ArcBlastHits? IArcSurroundings.Reach(WorldArc arc, ArcExplosion explosion, Vector3D origin) => Reach(arc, explosion, origin);

    ArcBlastHits? IArcSurroundings.WouldReach(WorldArc arc, ArcExplosion explosion, Vector3D origin) =>
        Blast?.Resolve(explosion, origin, Players?.Invoke() ?? [], Bodies.Where(other => other.Index != arc.Index));

    void IArcSurroundings.Hurt(WorldArc arc, ArcExplosion explosion, Vector3D origin, ArcBlastHits? hits, double now, ArcDamageType type) =>
        Hurt(arc, explosion, origin, hits, now, type);

    void IArcSurroundings.Explode(WorldArc arc, ArcExplosion explosion, double now) => Explode(arc, explosion, now);

    void IArcSurroundings.ExplodeLast(WorldArc arc, ArcExplosion explosion) => _exploding.Add((arc, explosion));

    bool IArcSurroundings.HeldIdle(WorldArc arc) => _motions[arc.Index].Forced is { Alertness: ArcAiState.Idle };

    void IArcSurroundings.GiveBack(WorldArc arc, ArcForcedAlertness hold, ArcForcedAlertness? previous)
    {
        if (_motions[arc.Index].Forced == hold && !IsWreck(arc))
        {
            ForceAlertness(arc, previous);
        }
    }

    double IArcSurroundings.Tilt(WorldArc arc) => _motions[arc.Index].Hit?.Tilt ?? 0;

    void IArcSurroundings.Kick(WorldArc arc, int muzzle) => _motions[arc.Index].Animator?.Kick(muzzle);

    void IArcSurroundings.Recoil(WorldArc arc, Double3 muzzle, Double3 place, double speed)
    {
        if (_motions[arc.Index] is { Ground: null, Hit: { } body, Profile: { } profile } && speed > 0)
        {
            _ = body.Hit(muzzle.ToVector3D(), (muzzle - place).ToVector3D(), speed * profile.Physics.Mass);
        }
    }

    void IArcSurroundings.BurnLast(ArcFlameHit hit) => _burning.Add(hit);

    void IArcSurroundings.LogPattern(WorldArc arc, ArcPatternSummary pattern) => ShotEvents.Add(new ArcShotLogEntry(arc.Index, arc.Class, pattern));

    void IArcSurroundings.Land(ArcRamLanding landing) => RamLanded?.Invoke(landing);

    void IArcSurroundings.Land(ArcLaserLanding landing) => LaserLanded?.Invoke(landing);

    void IArcSurroundings.Land(ArcBumpLanding landing) => BumpLanded?.Invoke(landing);

    void IArcSurroundings.Land(ArcBurnLanding landing) => BurnLanded?.Invoke(landing);

    void IArcSurroundings.Land(ArcThrowLanding landing) => ThrowLanded?.Invoke(landing);

    void IArcSurroundings.Log(string name, WorldArc arc, string what, double now) =>
        DamageEvents.Add(new ArcDamageLogEntry(name, string.Create(CultureInfo.InvariantCulture, $"{Describe(arc)} {what} (clock {now:0.00})")));
}
