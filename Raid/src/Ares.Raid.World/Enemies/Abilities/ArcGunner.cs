using System.Numerics;
using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>
/// Aims and fires an ARC's gun for one update: from the muzzle of its first intact gun part, at the target where the ARC
/// knows it to be (where the player really is for a forced pattern), with lead on the target's movement while seen. It
/// always aims at the target itself; the shot is raised for the bullet's drop.
/// </summary>
/// <param name="control">The gun's fire control.</param>
/// <param name="ground">What moves an ARC that does not fly; null for one that does.</param>
/// <param name="arc">The ARC.</param>
/// <param name="situation">What the gun knows of the ARC now.</param>
/// <param name="world">What is around the ARC.</param>
internal sealed class ArcGunner(ArcFireControl control, ArcGround? ground, WorldArc arc, ArcSituation situation, IArcSurroundings world) : IArcGunner
{
    // Nearest a blind shot is aimed ahead of the muzzle, in centimetres, so the guns never fold onto the muzzle.
    private const double MinBlindAimDistance = 1000;

    // What the ARC knows of its target, in combat or not. Only mortars aim at the feet of a target.
    private readonly ArcPerception _perception = world.HeldIdle(arc) ? ArcPerception.None
        : world.Perception(arc).AimedAbove(control.Weapon.Mortar is null ? control.Profile.AimHeight : 0);

    private ArcPose GunPose => ground?.GunPose ?? world.Pose(arc);

    /// <summary>The ARC and its target, as its fire control wants to know them.</summary>
    /// <returns>The situation.</returns>
    public ArcFireSituation Aimed()
    {
        bool dead = situation.Dead;
        Vector3D? feet = _perception.KnownLocation;
        ulong target = _perception.Target;
        if ((control.Forced || control.ForcePending) && Listed(target) is { } player)
        {
            // Even a forced pattern loses a target that went down.
            (feet, target) = player.Perceivable ? (player.Location, target) : (feet, 0UL);
        }

        bool steady = world.Tilt(arc) <= control.Profile.MaxTiltDegrees
            && (feet is not { } at || (ground?.PointsAt(at with { Z = at.Z + control.Profile.AimHeight }, control.Weapon.Ability.MaxMuzzleDeviationDegrees) != false
                && FacesTarget(at)));

        // Missiles that find their target by themselves need no aim: they leave upward anyway.
        bool points = dead || control.Weapon.Missile?.Homing is not null || target == 0 || _perception.Alertness != ArcAiState.Combat || feet is not { } aimed
            || (ground?.HoldsFire(Muzzle(), ground.Aim ?? aimed with { Z = aimed.Z + control.Profile.AimHeight }, control.Weapon.Ability.MaxMuzzleDeviationDegrees) != true
                && FacesTarget(aimed));
        bool armed = !dead && ArcGun.IntactPart(control.Weapon, situation.Health) is not null;
        return new ArcFireSituation(armed, dead, _perception.Alertness, target, _perception.TargetVisible, feet, steady)
        {
            Points = points,
            Held = situation.Held,
            Chosen = situation.Choice is { } choice ? choice.CapabilityId == control.Weapon.CapabilityId : null,
        };
    }

    /// <inheritdoc/>
    public Vector3D? AimAt(ulong target) =>
        Wanted(target) is not { } aim ? null : ground?.AimPoint(Muzzle(), aim, control.Weapon.Ability.MaxMuzzleDeviationDegrees) ?? aim;

    /// <inheritdoc/>
    public Vector3D AimAhead(ulong target)
    {
        if (((control.Forced && Live(target) is not null) || _perception.TargetVisible) && AimAt(target) is { } aim)
        {
            return aim;
        }

        // Out of sight: along its heading, as far off and as high as where it last knew the target to be.
        ArcPose pose = world.Pose(arc);
        Vector3D muzzle = Muzzle();
        Vector3D? known = _perception.LastKnownLocation is { } feet ? feet with { Z = feet.Z + control.Profile.AimHeight } : null;
        double ahead = Math.Max(known is { } k ? Math.Sqrt(((k.X - muzzle.X) * (k.X - muzzle.X)) + ((k.Y - muzzle.Y) * (k.Y - muzzle.Y))) : 0, MinBlindAimDistance);
        double height = known?.Z ?? muzzle.Z;
        Vector3D blind = new(muzzle.X + (Math.Cos(pose.Yaw) * ahead), muzzle.Y + (Math.Sin(pose.Yaw) * ahead), height);
        return ground?.AimPoint(muzzle, known ?? blind, 0) ?? blind;
    }

    /// <inheritdoc/>
    public (ArcShotMessage? Shot, bool ReachesTarget) Fire(double now, Vector3D aimPoint, ulong target)
    {
        if (control.Weapon.Mortar is { } mortar)
        {
            return (null, FireShell(mortar, now, target));
        }

        if (control.Weapon.Missile?.Homing is { } homing)
        {
            return (null, control.Profile.Missiles is { } launch && FireHoming(homing, launch, now, target));
        }

        ArcProjectileAbility ability = control.Weapon.Ability;
        Vector3D start = Muzzle();
        Vector3D direction = ArcGunnery.Spread(ArcGunnery.Direction(start, aimPoint, world.Pose(arc), ability.MuzzleSpeed, ability.GravityScale),
            control.Profile.SpreadDegrees, control.Random);
        Vector3 velocity = new((float)(direction.X * ability.MuzzleSpeed), (float)(direction.Y * ability.MuzzleSpeed), (float)(direction.Z * ability.MuzzleSpeed));
        float range = (float)ability.Range;
        float gravity = (float)ability.GravityScale;
        ArcBulletImpact? impact = world.Collision is { } collision ? ArcBulletTrace.Trace(collision, start, velocity, range, gravity) : null;
        bool reaches = Live(target) is { } player && Flight().Advance(double.PositiveInfinity, [player]) is not null;
        if (control.Weapon.Missile is not null)
        {
            world.LaunchMissile(arc, control.Weapon, start, velocity, now, Flight());
            return (null, reaches);
        }

        world.Launch(arc, control.Weapon, start, now, Flight());
        return (new ArcShotMessage(now, start, velocity, range, gravity, ability.ProjectileClass), reaches);

        ArcBulletFlight Flight() => new(start, velocity, range, gravity, impact, control.Profile);
    }

    /// <inheritdoc/>
    public double DistanceTo(Vector3D location) => ArcRoutes.Distance(world.Pose(arc).Location, location);

    /// <inheritdoc/>
    public bool Reaches(ulong target) => control.Weapon.Missile?.Homing is { } homing ? !homing.NeedsOpenSky || world.UnderOpenSky(world.Pose(arc).Location)
        : control.Weapon.Mortar is not { Lob: null } mortar || Shot(mortar, target) is not null;

    /// <inheritdoc/>
    public int CountTargets(ulong target) => 1 + world.SeenBy(arc).Count(player => player.Target != target);

    /// <summary>The target with lead, as far as the ARC knows; for a mortar that does not lob its shells, along the way one leaves.</summary>
    /// <param name="target">The target component.</param>
    /// <returns>Where to aim, in world centimetres; null when it knows of no place, or a shell has no way there.</returns>
    public Vector3D? Wanted(ulong target)
    {
        ArcProjectileAbility ability = control.Weapon.Ability;
        if (control.Weapon.Mortar is { Lob: null } mortar)
        {
            if (Shot(mortar, target) is not { } shot)
            {
                return null;
            }

            double ahead = MinBlindAimDistance / ArcRoutes.Distance(default, shot.Velocity);
            return new Vector3D(shot.Muzzle.X + (shot.Velocity.X * ahead), shot.Muzzle.Y + (shot.Velocity.Y * ahead), shot.Muzzle.Z + (shot.Velocity.Z * ahead));
        }

        (Vector3D? feet, Vector3D? velocity) = control.Forced && Live(target) is { } player
            ? (player.Location, player.Velocity)
            : (_perception.KnownLocation, _perception.TargetVisible || !ability.OnlyPredictMovementWithSight ? _perception.LastSeenVelocity : null);
        if (feet is not { } at)
        {
            return null;
        }

        Vector3D centre = at with { Z = at.Z + control.Profile.AimHeight };
        return ability.PredictTargetMovement && velocity is { } moving
            ? ArcGunnery.Lead(Muzzle(), centre, moving, ability.MuzzleSpeed, ability.PredictionWeight)
            : centre;
    }

    // The way of a mortar's shell to its target's feet: where the ARC knows them to be, or where they are when its mortar
    // knows without seeing them.
    private ArcMortarShot? Shot(ArcMortar mortar, ulong target)
    {
        ArcProjectileAbility ability = control.Weapon.Ability;
        ArcSensedPlayer? player = control.Forced || control.ForcePending || !mortar.UsesLastKnown ? Live(target) : null;
        if ((player?.Location ?? _perception.KnownLocation) is not { } feet)
        {
            return null;
        }

        Vector3D? velocity = control.Forced && player is { } forced ? forced.Velocity
            : _perception.TargetVisible || !ability.OnlyPredictMovementWithSight ? _perception.LastSeenVelocity
            : null;
        return ArcMortarAim.Lead(mortar, ability, Muzzle(), feet, velocity, world.Collision);
    }

    // The way of the next grenade of a rain. Each goes at another target, the main one first, and may come down farther from
    // it than the one before, but never near the ARC itself.
    private ArcMortarShot? Lobbed(ArcMortar mortar, ArcLob lob, ulong target)
    {
        ArcProjectileAbility ability = control.Weapon.Ability;
        Vector3D own = world.Pose(arc).Location;
        ArcSensedPlayer[] others = [.. world.SeenBy(arc).Where(seen => seen.Target != target && Level(own, seen.Location) >= lob.MinDistance)];
        int turn = control.Shots % (others.Length + 1);
        (Vector3D? feet, Vector3D? velocity) = turn > 0 ? (others[turn - 1].Location, others[turn - 1].Velocity)
            : control.Forced && Live(target) is { } player ? (player.Location, player.Velocity)
            : (_perception.KnownLocation, _perception.TargetVisible || !ability.OnlyPredictMovementWithSight ? _perception.LastSeenVelocity : null);
        if (feet is not { } at)
        {
            return null;
        }

        Vector3D muzzle = Muzzle();
        double lead = ability.PredictTargetMovement ? ArcRoutes.Distance(muzzle, at) / lob.LeadSpeed * ability.PredictionWeight : 0;
        double off = lob.DispersionPerShot * control.Shots * control.Random.NextDouble();
        (double sin, double cos) = Math.SinCos(control.Random.NextDouble() * Math.Tau);
        Vector3D landing = Past(own, new Vector3D(at.X + ((velocity?.X ?? 0) * lead) + (cos * off), at.Y + ((velocity?.Y ?? 0) * lead) + (sin * off), at.Z), lob.MinDistance);
        return ArcMortarAim.Lob(mortar, ability, muzzle, landing, !world.UnderOpenSky(at with { Z = at.Z + control.Profile.AimHeight }), world.Collision);
    }

    // Where a grenade comes down that must stay away from the ARC: one that would come down on it goes past it, the same way;
    // one right on it, ahead of it.
    private Vector3D Past(Vector3D own, Vector3D landing, double least)
    {
        double away = Level(own, landing);
        if (away >= least)
        {
            return landing;
        }

        (double x, double y) = away > 1 ? ((landing.X - own.X) / away, (landing.Y - own.Y) / away) : (Math.Cos(world.Pose(arc).Yaw), Math.Sin(world.Pose(arc).Yaw));
        return new Vector3D(own.X + (x * least), own.Y + (y * least), landing.Z);
    }

    private static double Level(Vector3D from, Vector3D to) => Math.Sqrt(((to.X - from.X) * (to.X - from.X)) + ((to.Y - from.Y) * (to.Y - from.Y)));

    // Fires a shell the way there is now; none leaves when there is none.
    private bool FireShell(ArcMortar mortar, double now, ulong target)
    {
        if ((mortar.Lob is { } lob ? Lobbed(mortar, lob, target) : Shot(mortar, target)) is not { } shot)
        {
            return false;
        }

        ArcProjectileAbility ability = control.Weapon.Ability;
        Vector3D leaving = mortar.AimsGun ? shot.Velocity
            : ArcMortarAim.Within(shot.Velocity, ArcGunnery.MuzzleDirection(GunPose, GunMuzzle().Transform), ability.MaxMuzzleDeviationDegrees);
        Vector3 velocity = new((float)leaving.X, (float)leaving.Y, (float)leaving.Z);
        float range = (float)ability.Range;
        float gravity = (float)ability.GravityScale;
        ArcBulletImpact? impact = world.Collision is { } collision ? ArcBulletTrace.Trace(collision, shot.Muzzle, velocity, range, gravity) : null;
        world.LaunchMissile(arc, control.Weapon, shot.Muzzle, velocity, now, new ArcBulletFlight(shot.Muzzle, velocity, range, gravity, impact, control.Profile), shot.Target);
        return true;
    }

    // Launches a missile that finds its target by itself from the next of the sockets its content file names, or of all when it
    // has none of that name: turned toward the target as far as the ability allows, and off that a little at random.
    private bool FireHoming(ArcHoming homing, ArcMissileLaunchProfile launch, double now, ulong target)
    {
        ArcSensedPlayer? live = Live(target);
        if ((control.Forced && live is { } forced ? forced.Location : _perception.KnownLocation ?? live?.Location) is not { } feet)
        {
            return false;
        }

        ArcProjectileAbility ability = control.Weapon.Ability;
        ArcMuzzle[] named = [.. homing.Muzzles.Where(candidate => candidate.Socket.StartsWith(launch.Sockets, StringComparison.Ordinal))];
        IReadOnlyList<ArcMuzzle> sockets = named.Length > 0 ? named : homing.Muzzles;
        ArcMuzzle socket = sockets[control.Shots % sockets.Count];
        Vector3D centre = feet with { Z = feet.Z + control.Profile.AimHeight };
        Vector3D muzzle = ArcGunnery.Muzzle(GunPose, socket.Transform);
        Vector3D forward = ArcGunnery.Toward(ArcGunnery.MuzzleDirection(GunPose, socket.Transform), muzzle, centre, ability.MaxMuzzleDeviationDegrees);
        double ahead = ability.SpawnLocationOutOffset;
        Vector3D start = new(muzzle.X + (forward.X * ahead), muzzle.Y + (forward.Y * ahead), muzzle.Z + (forward.Z * ahead));
        Vector3D direction = ArcGunnery.Spread(ArcGunnery.Toward(forward, start, centre, homing.TiltDegrees), homing.SpreadDegrees, control.Random);
        world.LaunchHoming(arc, control.Weapon, start, now, new ArcHomingFlight(homing, launch.Speed, ability.GravityScale,
            new ArcTargetBody(control.Profile.AimHeight, control.Profile.TargetRadius, control.Profile.TargetHalfHeight), start, direction, target, centre, world.Collision));
        return true;
    }

    // Where the muzzle of the first intact gun part is, by the ARC's pose.
    private Vector3D Muzzle() => ArcGunnery.Muzzle(GunPose, GunMuzzle().Transform);

    // Whether a flying ARC's horizontal heading faces close enough to its target to open or continue gun fire, and its gun
    // reaches that far up or down from its body.
    private bool FacesTarget(Vector3D feet)
    {
        if (ground is not null || control.Forced || control.ForcePending || control.Weapon.Missile?.Homing is not null || control.Weapon.Mortar is not null)
        {
            return true;
        }

        Vector3D muzzle = Muzzle();
        double pitch = ArcGunnery.PitchTo(world.Pose(arc), muzzle, feet with { Z = feet.Z + control.Profile.AimHeight });
        if (pitch < control.Profile.MinPitchDegrees || pitch > control.Profile.MaxPitchDegrees)
        {
            return false;
        }

        double dx = feet.X - muzzle.X;
        double dy = feet.Y - muzzle.Y;
        if ((dx * dx) + (dy * dy) <= 1e-4)
        {
            return true;
        }

        double wantedYaw = Math.Atan2(dy, dx);
        double offDegrees = Math.Abs(Math.IEEERemainder(world.Pose(arc).Yaw - wantedYaw, 2 * Math.PI)) * (180 / Math.PI);
        return offDegrees <= control.Profile.MaxFacingDegrees;
    }

    private ArcMuzzle GunMuzzle()
    {
        int part = ArcGun.IntactPart(control.Weapon, situation.Health) ?? control.Weapon.PartIds[0];
        return control.Weapon.Muzzles.First(candidate => candidate.PartId == part);
    }

    // The target while it is in the raid and bullets reach it: no dead player, and a downed one only where ARCs go on at them.
    private ArcSensedPlayer? Live(ulong target) => Listed(target) is { Perceivable: true } player ? player : null;

    private ArcSensedPlayer? Listed(ulong target) =>
        target == 0 ? null : world.Players.FirstOrDefault(player => player.Target == target) is { Target: not 0 } found ? found : null;
}
