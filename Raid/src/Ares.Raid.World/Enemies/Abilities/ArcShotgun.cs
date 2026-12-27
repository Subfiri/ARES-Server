using System.Globalization;
using System.Numerics;
using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>
/// An ARC's shotgun, which it has next to its gun. In combat it starts as soon as its target is near: it prepares, which is
/// its warning, then fires its pellets one shortly after the other the way it points by then (<see cref="ArcPelletSpread"/>),
/// and cools down. It is on the ARC's head and has no aim of its own.
/// </summary>
/// <param name="weapon">The shotgun (game data).</param>
/// <param name="pellets">Its pellets.</param>
/// <param name="ability">Its capability.</param>
/// <param name="profile">When it fires.</param>
/// <param name="body">The size of a player its pellets hit.</param>
/// <param name="gun">The ARC's gun, which turns the head to where it fires; null without one.</param>
/// <param name="ground">What moves an ARC that does not fly; null for one that does.</param>
/// <param name="sequence">The ARC's sequence.</param>
/// <param name="log">The ARC's log.</param>
/// <param name="seed">Seed of its spread.</param>
internal sealed class ArcShotgun(ArcWeapon weapon, ArcPellets pellets, ArcAbility ability, ArcShotgunProfile profile, ArcTargetBody body, ArcGun? gun, ArcGround? ground,
    ArcCapabilitySequence sequence, ArcFireLog log, int seed) : IArcWeaponAbility
{
    // Name of the log line of each shot, at its first pellet.
    private const string EventName = "raid_arc_shotgun";

    // An update this little before a pellet is due counts.
    private const double TimeTolerance = 0.0005;

    private readonly ArcAbilityRun _run = new(ability, weapon.WindUpSeconds, weapon.WindDownSeconds, sequence, log);
    private readonly Random _random = new(seed);
    private ArcPelletSpread? _spread;
    private double _pelletAt;

    /// <inheritdoc/>
    public int CapabilityId => ability.CapabilityId;

    /// <inheritdoc/>
    public ArcWeaponStage Stage => _run.Stage;

    /// <inheritdoc/>
    public ArcAbilityKind Kind => ArcAbilityKind.Shotgun;

    /// <inheritdoc/>
    public bool Idle => _run.Idle;

    /// <summary>Never: it fires on the move.</summary>
    public bool HoldsStill => false;

    /// <inheritdoc/>
    public bool HoldsOthers => false;

    /// <inheritdoc/>
    public void Update(double now, WorldArc arc, ArcSituation situation, IArcSurroundings world)
    {
        if (situation.Dead || ArcGun.IntactPart(weapon, situation.Health) is not { } part)
        {
            _spread = null;
            _run.Halt(now);
            return;
        }

        if (_run.Idle)
        {
            if (!situation.Held && gun is not { Control.Aims: true } && situation.TargetLocation is { } target && situation.Distance <= profile.MaxDistance
                && now - situation.SensedAt <= profile.SensedSeconds)
            {
                _run.Start(now, situation.Target, target);
            }

            return;
        }

        ArcMuzzle muzzle = weapon.Muzzles.First(candidate => candidate.PartId == part);
        if (_run.Update(now, _spread is null))
        {
            (_run.Works, _pelletAt) = (true, now + pellets.DelaySeconds + pellets.ShotSeconds);
            _spread = Aim(arc, muzzle, world);
        }

        while (_spread is { } spread && now >= _pelletAt - TimeTolerance)
        {
            Fire(now, arc, muzzle, spread, world);
            _pelletAt += pellets.ShotSeconds;
            _spread = spread.Done ? null : spread;
        }
    }

    // Shares the pellets out among the players it sees now.
    private ArcPelletSpread Aim(WorldArc arc, ArcMuzzle muzzle, IArcSurroundings world)
    {
        ArcPelletSpread spread = new(pellets, weapon.Ability.Range, body, _random);
        (Double3 start, Double3 forward) = Points(arc, muzzle, world);
        foreach (ArcSensedPlayer player in world.SeenBy(arc))
        {
            spread.Add(player, start, forward, player.Target == _run.Target);
        }

        return spread;
    }

    private void Fire(double now, WorldArc arc, ArcMuzzle muzzle, ArcPelletSpread spread, IArcSurroundings world)
    {
        if (spread.Fresh)
        {
            world.Log(EventName, arc, string.Create(CultureInfo.InvariantCulture, $"fires its shotgun with {pellets.Count} pellets"), now);
        }

        (Double3 from, Double3 forward) = Points(arc, muzzle, world);
        Vector3D start = from.ToVector3D();
        Vector3 velocity = (spread.Next(from, forward, world.Players) * weapon.Ability.MuzzleSpeed).ToVector3();
        float range = (float)weapon.Ability.Range;
        float gravity = (float)weapon.Ability.GravityScale;
        ArcBulletImpact? impact = world.Collision is { } collision ? ArcBulletTrace.Trace(collision, start, velocity, range, gravity) : null;
        world.Launch(arc, weapon, start, now, new ArcBulletFlight(start, velocity, range, gravity, impact, body));
        log.Add(new ArcShotMessage(now, start, velocity, range, gravity, weapon.Ability.ProjectileClass));
    }

    // Where its muzzle is and which way it points.
    private (Double3 Start, Double3 Forward) Points(WorldArc arc, ArcMuzzle muzzle, IArcSurroundings world)
    {
        ArcPose pose = ground?.GunPose ?? world.Pose(arc);
        return (Double3.From(ArcGunnery.Muzzle(pose, muzzle.Transform)), Double3.From(ArcGunnery.MuzzleDirection(pose, muzzle.Transform)));
    }
}
