using System.Globalization;
using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies;

/// <summary>An ARC's explosion that hits a player.</summary>
/// <param name="Arc">The ARC.</param>
/// <param name="Origin">Where it went off, in world centimetres.</param>
/// <param name="Player">The player, and what they take.</param>
public sealed record ArcBlastLanding(WorldArc Arc, Vector3D Origin, ArcBlastPlayerHit Player)
{
    /// <summary>Class path of the effect it applies; empty when that does no more than its damage.</summary>
    public string Effect { get; init; } = string.Empty;

    /// <summary>Class path of a stun that comes with the damage and does not decide over it; empty for none.</summary>
    public string Stun { get; init; } = string.Empty;
}

/// <summary>
/// The explosions that reach the raid's ARCs: those of an ARC that blows itself up, of an ARC's missile and of a player's
/// launcher.
/// </summary>
public sealed partial class WorldArcs
{
    /// <summary>Works out whom an explosion reaches; without, explosions reach no one.</summary>
    public ArcBlast? Blast { get; init; }

    /// <summary>Called for each player an ARC's explosion hits.</summary>
    public Action<ArcBlastLanding>? BlastLanded { get; init; }

    /// <summary>Called for every explosion with where it goes off, once it is known which players and ARCs it reaches: what else it reaches is the callee's to hurt.</summary>
    public Action<ArcExplosion, Vector3D>? Blasted { get; init; }

    /// <summary>What the ARCs that can be hit take up, wrecks left out.</summary>
    public IEnumerable<ArcBlastBody> Bodies => _arcs.Select(arc => Body(arc.Index)).OfType<ArcBlastBody>();

    /// <summary>What an ARC takes up.</summary>
    /// <param name="index">Its index.</param>
    /// <returns>Its body; null for one that cannot be hit, such as a wreck.</returns>
    public ArcBlastBody? Body(int index)
    {
        WorldArc arc = _arcs[index];
        ArcMotion motion = _motions[index];
        if (arc.Destroyed || IsWreck(arc) || motion is not { Health: not null, Movement: { } movement })
        {
            return null;
        }

        ArcPose pose = Pose(arc);
        return new ArcBlastBody(index, pose.Location, movement.BodyRadius) { Velocity = pose.Velocity, Hull = motion.Hull };
    }

    /// <summary>Where something that flies at an ARC by itself is drawn to.</summary>
    /// <param name="index">The ARC's index.</param>
    /// <param name="part">The part it goes for; null for the ARC as a whole.</param>
    /// <returns>The middle of it, in world centimetres; null once that part broke or is gone.</returns>
    public Vector3D? Middle(int index, int? part = null) => part is not { } partId
        ? Pose(_arcs[index]).Location
        : _motions[index].Hull?.Middle(partId)?.ToVector3D();

    /// <summary>The parts of an ARC that something can fly at (<see cref="Middle"/>).</summary>
    /// <param name="index">The ARC's index.</param>
    /// <returns>Their ids, without those that broke; empty for an ARC of which only the whole is known, as every one that flies.</returns>
    public IReadOnlyList<int> Parts(int index) => _motions[index].Hull?.Parts ?? [];

    // The shapes of a new ARC's parts; none for one that does not walk, and in game data extracted before there were any.
    private ArcHull? HullOf(WorldArc arc, ArcHealth health, ArcGround? ground) =>
        ground is ArcWalking walking && _builds[arc.Class].Walker is { Shapes.Count: > 0 } walker
            ? new ArcHull(walker, (_builds[arc.Class].Profile.Movement as ArcWalkingProfile)?.Head?.Bone, walking, part => Attached(health, part),
                () => LiftOf(arc) is { } lift ? Double3.From(lift.Carried(default)) : default)
            : null;

    /// <summary>The round of a player's launcher explodes: the ARCs it reaches take its damage and go into combat on the shooter.</summary>
    /// <param name="explosion">The explosion.</param>
    /// <param name="origin">Where it goes off, in world centimetres.</param>
    /// <param name="shooter">The player who fired it.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="thrown">Which throwable it is of (<see cref="RaidGrenade.Index"/>); null for none.</param>
    /// <returns>Whom it reaches; the players among them are the caller's to hurt. Null when explosions reach no one.</returns>
    public ArcBlastHits? Explode(ArcExplosion explosion, Vector3D origin, RoundShooter shooter, double now, int? thrown = null)
    {
        ArgumentNullException.ThrowIfNull(explosion);
        ArgumentNullException.ThrowIfNull(shooter);
        ArcBlastHits? hits = Resolve(explosion, origin, Bodies);
        foreach (ArcBlastArcHit hit in hits?.Arcs ?? [])
        {
            if (Reached(hits!, hit, explosion, origin, shooter.Pawn, string.Create(CultureInfo.InvariantCulture, $"blasted by 0x{shooter.Pawn:x} ({explosion.Name})"),
                    ArcDeathCause.Blasted, now, thrown) && !shooter.Vanished)
            {
                Provoke(_arcs[hit.Index], shooter.Target, shooter.Location, now);
            }
        }

        return hits;
    }

    /// <summary>Lightning strikes: the ARCs it reaches take its damage, and blame nobody.</summary>
    /// <param name="impact">What the strike does, as an explosion.</param>
    /// <param name="origin">Where it strikes, in world centimetres.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>Whom it reaches; the players among them are the caller's to hurt. Null when explosions reach no one.</returns>
    public ArcBlastHits? Strike(ArcExplosion impact, Vector3D origin, double now)
    {
        ArgumentNullException.ThrowIfNull(impact);
        ArcBlastHits? hits = Resolve(impact, origin, Bodies);
        foreach (ArcBlastArcHit hit in hits?.Arcs ?? [])
        {
            _ = Reached(hits!, hit, impact, origin, 0, "struck by lightning", ArcDeathCause.Lightning, now);
        }

        return hits;
    }

    /// <summary>The players a shock reaches (see <see cref="ArcBlast.Shocked"/>).</summary>
    /// <param name="origin">Where it goes off, in world centimetres.</param>
    /// <param name="radius">How far it reaches, in centimetres.</param>
    /// <returns>Their target components; empty when explosions reach no one.</returns>
    public IReadOnlyList<ulong> Shocked(Vector3D origin, double radius) => [.. Blast?.Shocked(origin, radius, Players?.Invoke() ?? []) ?? []];

    /// <summary>Whom a wave without damage of its own reaches (see <see cref="ArcBlast.Around"/>).</summary>
    /// <param name="origin">Where it goes off, in world centimetres.</param>
    /// <param name="radius">How far it reaches, in centimetres.</param>
    /// <param name="throughWalls">Whether it also reaches those the world stands in front of.</param>
    /// <returns>The players and ARCs; null when explosions reach no one.</returns>
    public BlastReach? Around(Vector3D origin, double radius, bool throughWalls) => Blast?.Around(origin, radius, throughWalls, Players?.Invoke() ?? [], Bodies);

    // Deals the damage of an explosion that is no ARC's own to an ARC it reaches; false when the ARC takes none anymore.
    private bool Reached(ArcBlastHits hits, ArcBlastArcHit hit, ArcExplosion explosion, Vector3D origin, uint instigator, string what, ArcDeathCause cause, double now,
        int? thrown = null)
    {
        ArcMotion motion = _motions[hit.Index];
        if (motion.Health is not { Life: not ArcLife.Dead } health)
        {
            return false;
        }

        IReadOnlyList<double> shares = motion.Hull is { } hull
            ? Blast!.PartShares(explosion, origin, hull, health.Health.Count, hits.Touched)
            : ArcExplosionRules.Reached(_damage, health.Model, health.Health, hit.Share, motion.Movement!.CoveringRadius <= explosion.Area.Radius);
        if (shares.All(share => share <= 0))
        {
            return false;
        }

        Hurt(_arcs[hit.Index], explosion, shares, instigator, what, cause, now, thrown: thrown);
        return true;
    }

    // The players and the other ARCs an ARC's explosion reaches.
    private ArcBlastHits? Reach(WorldArc arc, ArcExplosion explosion, Vector3D origin, bool itself = false) =>
        Resolve(explosion, origin, Bodies.Where(other => itself || other.Index != arc.Index));

    private ArcBlastHits? Resolve(ArcExplosion explosion, Vector3D origin, IEnumerable<ArcBlastBody> bodies)
    {
        ArcBlastHits? hits = Blast?.Resolve(explosion, origin, Players?.Invoke() ?? [], bodies);
        Blasted?.Invoke(explosion, origin);
        return hits;
    }

    // Reports the players an ARC's explosion hits and deals its damage to the ARCs it hits.
    private void Hurt(WorldArc arc, ArcExplosion explosion, Vector3D origin, ArcBlastHits? hits, double now, ArcDamageType type = ArcDamageType.Explosive)
    {
        foreach (ArcBlastPlayerHit player in hits?.Players ?? [])
        {
            BlastLanded?.Invoke(new ArcBlastLanding(arc, origin, player) { Effect = explosion.DamageEffect });
        }

        foreach (ArcBlastArcHit hit in hits?.Arcs ?? [])
        {
            if (_motions[hit.Index].Health is { Life: not ArcLife.Dead } reached)
            {
                Hurt(_arcs[hit.Index], explosion, ArcExplosionRules.Spread(reached.Health, hit.Share), OwnInstigator(arc), $"in the explosion of {Describe(arc)}",
                    ArcDeathCause.Exploded, now, type);
            }
        }
    }

    // Deals an explosion's damage to one ARC, by the share each of its parts takes.
    private void Hurt(WorldArc arc, ArcExplosion explosion, IReadOnlyList<double> shares, uint instigator, string what, ArcDeathCause cause, double now,
        ArcDamageType type = ArcDamageType.Explosive, int? thrown = null)
    {
        ArcMotion motion = _motions[arc.Index];
        if (motion.Health is not { } health)
        {
            return;
        }

        ArcDamageOutcome outcome = ArcExplosionRules.Damage(_damage, health.Model, health.Health, explosion.Damage, shares);
        Apply(arc, motion, health, outcome, Pose(arc).Location, instigator, now, string.Create(CultureInfo.InvariantCulture, $"{what}: taken {outcome.TakenDamage:0.0}"),
            cause, type, cause == ArcDeathCause.Blasted ? explosion.Name : null, thrown);
    }
}
