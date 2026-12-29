using System.Globalization;
using System.Numerics;
using Ares.Common.GameData;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies;

/// <summary>What something an ARC fired is to clients.</summary>
public enum MissileKind
{
    /// <summary>A missile that clients fly by its prediction component (<see cref="ArcMissiles"/>).</summary>
    Missile,

    /// <summary>A shell of a mortar or a barrage that clients fly by its projectile component (<see cref="ArcShells"/>).</summary>
    Shell,

    /// <summary>A missile that finds its target by itself, which clients move from place to place (<see cref="ArcHomingMissiles"/>).</summary>
    Homing,

    /// <summary>A body clients move by its physics: a shell that bursts, or one of its grenades (<see cref="ArcGrenades"/>).</summary>
    Body,
}

/// <summary>
/// Something an ARC fired that is an actor of its own: a missile, a shell or a grenade a mortar's shell burst into. It
/// moves as its flight says and most explode at its end.
/// </summary>
/// <param name="number">Its number in the raid, from 0.</param>
/// <param name="arc">The ARC that fired it.</param>
/// <param name="weapon">The weapon that fired it.</param>
/// <param name="muzzle">Where it was fired from, in world centimetres.</param>
/// <param name="velocity">Its velocity when it was fired, in centimetres per second.</param>
/// <param name="firedAt">Raid clock when it was fired.</param>
/// <param name="flight">Its flight.</param>
public sealed class WorldMissile(int number, WorldArc arc, ArcWeapon weapon, Vector3D muzzle, Vector3 velocity, double firedAt, IArcMissileFlight flight)
{
    // Dynamic ids of the missiles: clear of the ARCs (from 0x10000000) and the flares (from 0x20000000). A missile takes two,
    // its own and its component's.
    private const ulong FirstGuid = 0x30000000;
    private const ulong GuidStride = 4;

    private Vector3D? _stoppedAt;

    /// <summary>Its number in the raid, from 0.</summary>
    public int Number { get; } = number;

    /// <summary>The ARC that fired it.</summary>
    public WorldArc Arc { get; } = arc;

    /// <summary>The weapon that fired it.</summary>
    public ArcWeapon Weapon { get; } = weapon;

    /// <summary>The actor.</summary>
    public ulong Guid => FirstGuid + (GuidStride * (ulong)Number);

    /// <summary>The actor's prediction component (<see cref="ArcMissiles.PredictionComponent"/>).</summary>
    public ulong Prediction => Guid + 2;

    /// <summary>Where it was fired from, in world centimetres.</summary>
    public Vector3D Muzzle { get; } = muzzle;

    /// <summary>What it is to clients.</summary>
    public MissileKind Kind => flight is ArcHomingFlight ? MissileKind.Homing : Weapon switch
    {
        { Mortar.Scatter: not null } => MissileKind.Body,
        { Mortar: not null } or { Barrage: not null } => MissileKind.Shell,
        _ => MissileKind.Missile,
    };

    /// <summary>Class path of the actor.</summary>
    public string ProjectileClass => IsGrenade ? Weapon.Mortar!.Scatter!.Grenade.ProjectileClass : Weapon.Ability.ProjectileClass;

    /// <summary>Whether it is a grenade a shell burst into.</summary>
    public bool IsGrenade => flight is ArcGrenadeFlight;

    /// <summary>Whether it is a grenade that hopped.</summary>
    public bool Hopped => flight is ArcGrenadeFlight { Hopped: true };

    /// <summary>Its velocity when it was fired, in centimetres per second.</summary>
    public Vector3 InitialVelocity { get; } = velocity;

    /// <summary>Raid clock when it was fired.</summary>
    public double FiredAt { get; } = firedAt;

    /// <summary>Raid clock when it hit something or was gone; null while it flies.</summary>
    public double? EndedAt { get; private set; }

    /// <summary>How it ended; <see cref="MissileEnding.Gone"/> while it flies.</summary>
    public MissileEnding Ending { get; private set; }

    /// <summary>Whether it exploded.</summary>
    public bool Exploded => Ending == MissileEnding.Exploded;

    /// <summary>The normal of what it hit (unit), away from it; none before that.</summary>
    public Vector3D HitNormal { get; private set; }

    /// <summary>Where it is, in world centimetres; once it ended, where it did.</summary>
    public Vector3D Location => _stoppedAt ?? flight.Location;

    /// <summary>Its velocity, in centimetres per second; none once it ended.</summary>
    public Vector3D Velocity => EndedAt is null ? flight.Velocity : default;

    /// <summary>The fastest it flies now, in centimetres per second; only of one that finds its target by itself.</summary>
    internal double MaxSpeed => (flight as ArcHomingFlight)?.MaxSpeed ?? 0;

    /// <summary>Raid clock when it was where it is.</summary>
    internal double MovedAt { get; private set; } = firedAt;

    /// <summary>Its velocity, also once it ended: what it had last.</summary>
    internal Vector3D LastVelocity => flight.Velocity;

    /// <summary>The way it points, which is the way it was fired.</summary>
    public Rotator Rotation { get; } = new(
        Math.Atan2(velocity.Z, Math.Sqrt((velocity.X * velocity.X) + (velocity.Y * velocity.Y))) * 180 / Math.PI,
        Math.Atan2(velocity.Y, velocity.X) * 180 / Math.PI,
        0);

    /// <summary>Someone shot it, which a homing missile or a mortar's shell minds: it explodes where it is, on its next move.</summary>
    internal void Shoot()
    {
        switch (flight)
        {
            case ArcHomingFlight homing:
                homing.Shoot();
                break;
            case ArcMissileFlight missile when Kind == MissileKind.Shell:
                missile.Shoot();
                break;
        }
    }

    /// <summary>Flies it on.</summary>
    /// <param name="now">Raid clock.</param>
    /// <param name="players">The players, where they stand now.</param>
    /// <returns>Where its explosion goes off when it hit something, else null.</returns>
    internal Vector3D? Advance(double now, IReadOnlyList<ArcSensedPlayer> players)
    {
        if (EndedAt is not null)
        {
            return null;
        }

        MovedAt = now;
        if (flight.Advance(now - FiredAt, players) is not { } end)
        {
            return null;
        }

        (EndedAt, _stoppedAt, Ending, HitNormal) = (FiredAt + end.Seconds, end.Point, end.Ending, end.Normal);

        // The explosion goes off a little off the surface, so that the surface does not shield from it.
        const double Clearance = 5;
        return Exploded ? new Vector3D(end.Point.X + (end.Normal.X * Clearance), end.Point.Y + (end.Normal.Y * Clearance), end.Point.Z + (end.Normal.Z * Clearance)) : null;
    }
}

/// <summary>
/// The missiles of ARCs whose weapon fires them (<see cref="ArcWeapon.Missile"/>), and the shells of those with a mortar
/// (<see cref="ArcWeapon.Mortar"/>), with the grenades some of those burst into, or a barrage (<see cref="ArcWeapon.Barrage"/>).
/// A missile outlives the ARC that fired it. Its explosion reaches players and ARCs like that of an ARC that blows itself up,
/// but the ARC that fired it only when it is a shell whose weapon hurts its owner. Clients get each missile as an actor of its own (<see cref="Missiles"/>), not as a bullet of the ARC's fire log.
/// </summary>
public sealed partial class WorldArcs
{
    /// <summary>Name of the log line of each missile that explodes.</summary>
    public const string MissileEventName = "raid_arc_missile";

    // How long clients can still be told of a missile that ended, in seconds.
    private const double EndedMissileSeconds = 5;

    private readonly List<WorldMissile> _missiles = [];
    private int _missilesFired;

    // The kinds of ARC that fire missiles among the first so many ARCs of the raid.
    private readonly List<(ArcClass Class, IReadOnlyList<string> Projectiles)> _launchers = [];
    private int _launchersLookedAt;

    /// <summary>
    /// The kinds of ARC that fire missiles and were in the raid so far, each with the class paths of what it
    /// fires, in the order they first came.
    /// Each ARC is looked at once, however often this is asked.
    /// </summary>
    public IReadOnlyList<(ArcClass Class, IReadOnlyList<string> Projectiles)> Launchers
    {
        get
        {
            for (; _launchersLookedAt < _arcs.Count; _launchersLookedAt++)
            {
                ArcClass arc = _arcs[_launchersLookedAt].Class;
                if ((_builds[arc].Weapon ?? _builds[arc].Barrage) is { FiresMissiles: true } weapon && _launchers.TrueForAll(launcher => launcher.Class != arc))
                {
                    _launchers.Add((arc, [.. weapon.ProjectileClasses]));
                }
            }

            return _launchers;
        }
    }

    /// <summary>The missiles in flight and those that ended a moment ago, in the order they were fired.</summary>
    public IReadOnlyList<WorldMissile> Missiles => _missiles;

    /// <summary>The missile in flight a client names by its actor and that can be shot, or null.</summary>
    /// <param name="guid">The actor's network id.</param>
    /// <returns>The missile.</returns>
    internal WorldMissile? ShootableMissile(ulong guid) =>
        _missiles.Find(missile => missile.Guid == guid && missile is { Kind: MissileKind.Homing or MissileKind.Shell, EndedAt: null });

    /// <summary>Fires a missile.</summary>
    /// <param name="arc">The ARC that fires it.</param>
    /// <param name="weapon">Its weapon, which fires missiles (<see cref="ArcWeapon.FiresMissiles"/>).</param>
    /// <param name="muzzle">Where from, in world centimetres.</param>
    /// <param name="velocity">Its velocity, in centimetres per second.</param>
    /// <param name="now">Raid clock.</param>
    /// <param name="flight">Its flight, not begun yet.</param>
    /// <param name="target">Where it is fired at, for a shell that bursts near there.</param>
    /// <returns>The missile.</returns>
    /// <exception cref="ArgumentException">The weapon fires no missiles.</exception>
    public WorldMissile LaunchMissile(WorldArc arc, ArcWeapon weapon, Vector3D muzzle, Vector3 velocity, double now, ArcBulletFlight flight, Vector3D target = default)
    {
        ArgumentNullException.ThrowIfNull(arc);
        ArgumentNullException.ThrowIfNull(weapon);
        ArgumentNullException.ThrowIfNull(flight);
        return weapon.FiresMissiles
            ? AddMissile(arc, weapon, muzzle, velocity, now, new ArcMissileFlight(flight, weapon.Mortar?.Scatter, target))
            : throw new ArgumentException($"{weapon.Name} fires no missiles.", nameof(weapon));
    }

    void IArcSurroundings.LaunchHoming(WorldArc arc, ArcWeapon weapon, Vector3D muzzle, double now, ArcHomingFlight flight) =>
        AddMissile(arc, weapon, muzzle, new Vector3((float)flight.Velocity.X, (float)flight.Velocity.Y, (float)flight.Velocity.Z), now, flight);

    /// <summary>Adds something an ARC fired, or that burst out of it.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="weapon">Its weapon.</param>
    /// <param name="from">Where from, in world centimetres.</param>
    /// <param name="velocity">Its velocity, in centimetres per second.</param>
    /// <param name="now">Raid clock.</param>
    /// <param name="flight">Its flight, not begun yet.</param>
    /// <returns>The missile.</returns>
    internal WorldMissile AddMissile(WorldArc arc, ArcWeapon weapon, Vector3D from, Vector3 velocity, double now, IArcMissileFlight flight)
    {
        WorldMissile missile = new(_missilesFired++, arc, weapon, from, velocity, now, flight);
        _missiles.Add(missile);
        return missile;
    }

    // The missiles fly on, in the order they were fired; those that hit something explode there.
    private void FlyMissiles(double now)
    {
        if (_missiles.Count == 0)
        {
            return;
        }

        _missiles.RemoveAll(missile => missile.EndedAt is { } ended && now - ended > EndedMissileSeconds);
        IReadOnlyList<ArcSensedPlayer> players = Players?.Invoke() ?? [];
        List<(WorldMissile Missile, Vector3D Origin)> exploding = [];
        List<WorldMissile> bursting = [];
        foreach (WorldMissile missile in _missiles.Where(missile => missile.EndedAt is null))
        {
            if (missile.Advance(now, players) is { } origin)
            {
                exploding.Add((missile, origin));
            }
            else if (missile.Ending == MissileEnding.Burst)
            {
                bursting.Add(missile);
            }
        }

        foreach (WorldMissile shell in bursting)
        {
            Scatter(shell, shell.Weapon.Mortar!.Scatter!);
        }

        foreach ((WorldMissile missile, Vector3D origin) in exploding)
        {
            ArcExplosion explosion = Explosion(missile.Weapon);
            ArcBlastHits? hits = Reach(missile.Arc, explosion, origin, missile.Weapon.Mortar?.HurtsOwner ?? missile.Weapon.Barrage?.HurtsOwner ?? false);
            DamageEvents.Add(new ArcDamageLogEntry(MissileEventName, string.Create(CultureInfo.InvariantCulture,
                $"{Describe(missile.Arc)} missile {missile.Number} exploded at ({origin.X:0}, {origin.Y:0}, {origin.Z:0}) after {missile.EndedAt - missile.FiredAt:0.00} s, reaching {hits?.Players.Count ?? 0} players and {hits?.Arcs.Count ?? 0} ARCs")));
            Hurt(missile.Arc, explosion, origin, hits, now);
        }
    }

    // The explosion of a weapon's missile: the weapon's damage in the missile's sphere, at once and breaking no part outright.
    private static ArcExplosion Explosion(ArcWeapon weapon) =>
        new(weapon.CapabilityId, weapon.Name, weapon.PartIds, weapon.RequiredIntactness, weapon.RequireTargetToStart, weapon.StateMachineClass, 0, 0,
            weapon.Ability.AbilityClass, 0, weapon.Ability.DamageEffects is [var effect, ..] ? effect : "", [weapon.Damage],
            weapon.Mortar?.Area ?? weapon.Barrage?.Area ?? weapon.Missile!.Area, []);
}
