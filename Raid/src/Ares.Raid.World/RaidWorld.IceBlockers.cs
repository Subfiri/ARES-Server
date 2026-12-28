using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Raid.World;

/// <content>
/// The walls of ice of Pendola Pass, and what breaks them: the bullets, burns and blows of raiders, the bullets and flying
/// fragments of ARCs, and explosions. What an ARC does in other ways, such as ramming, its flames, its laser or the wave its
/// fragments come with, leaves them alone: whether it reaches them is not known.
/// </content>
public sealed partial class RaidWorld
{
    // How far (cm) from the surface of a wall a bullet that hit something may have ended to have hit the wall.
    private const double SurfaceTolerance = 1;

    // How far (cm) from the surface of a wall an explosion goes off that hit it: missiles explode 5 cm in front of what they hit.
    private const double DirectHitReach = 6;

    /// <summary>The raid's walls of ice, or null on a map without any. Advanced on the game loop only.</summary>
    public IceBlockerStates? IceBlockers { get; }

    /// <summary>How clients get the walls of ice, or null on a map without any.</summary>
    public IceBlockerCatalog? IceBlockerCatalog { get; }

    /// <summary>The walls of ice that are in the way of something now.</summary>
    /// <returns>Each of them, with the placed bodies it is in the way with (see <see cref="DoorCollision.Wall"/>).</returns>
    internal IEnumerable<(int Wall, IReadOnlyList<int> Bodies)> StandingWalls()
    {
        if (IceBlockers is null || Collision?.Doors is not { } parts)
        {
            yield break;
        }

        for (int wall = 0; wall < IceBlockers.Count; wall++)
        {
            if (parts.Wall(wall, IceBlockers.View(wall).Collision) is { Count: > 0 } bodies)
            {
                yield return (wall, bodies);
            }
        }
    }

    /// <summary>Whether a client's hit on an object landed on a wall of ice.</summary>
    /// <param name="actor">The object's network id; 0 for none.</param>
    /// <returns>Whether it is one.</returns>
    internal bool IsIceWall(ulong actor) => IceBlockerCatalog?.Find(actor) is not null;

    // Lands a player's bullet on the wall of ice their client says it hit, if it landed there: the damage of the shot over its
    // distance, and the fire of an incendiary one.
    private void HurtWall(BulletHit hit)
    {
        if (IceBlockers is null || IceBlockerCatalog?.Find(hit.Actor) is not { } wall || hit.Shot is not { Damage: { Damage.Physical: > 0 } damage } shot
            || (Collision is { Doors: { } parts } && !Collision.Touches(parts.Wall(wall, IceBlockerCollision.Full), hit.ImpactPoint, hit.ImpactPoint, WeakPointMargin)))
        {
            return;
        }

        double world = WorldSeconds(hit.At);
        _ = IceBlockers.Hurt(wall, ArcDamageType.Blunt, damage.Damage.Physical * Falloff(hit, damage), world);
        if (shot.Burn is { } burn)
        {
            IceBlockers.Ignite(wall, burn, world);
        }
    }

    // Lands an ARC's bullet that hit the world on the wall of ice there, if there is one.
    private void HurtWall(ArcWeapon weapon, ArcBulletImpact impact)
    {
        foreach ((int wall, IReadOnlyList<int> bodies) in StandingWalls())
        {
            if (!Collision!.Touches(bodies, impact.Point, impact.Point, SurfaceTolerance))
            {
                continue;
            }

            _ = IceBlockers!.Hurt(wall, weapon.Damage.Type, weapon.Damage.Amount, WorldSeconds(Clock()));
            return;
        }
    }

    // Deals the damage of an explosion to the walls of ice it reaches.
    private void BlastWalls(ArcExplosion explosion, Vector3D origin)
    {
        if (explosion.Area.ByExposure)
        {
            return;
        }

        foreach ((int wall, IReadOnlyList<int> bodies) in StandingWalls())
        {
            double share = BlastShare(explosion, origin, IceBlockers!.Design(wall).Location, bodies);
            foreach (ArcAttackDamage damage in explosion.Damage)
            {
                _ = IceBlockers.Hurt(wall, damage.Type, damage.Amount * share, WorldSeconds(Clock()));
            }
        }
    }

    // The share of an explosion's damage a wall of ice takes. The game looks from the explosion to the foot of the wall: with
    // anything but the wall in between, it takes none, and one it sees counts as near as its middle or as the place it sees,
    // whichever is nearer. What hits the wall itself deals it all of its damage. Of a wall with only its upper part left it mostly sees the floor and the frame of the door instead.
    private double BlastShare(ArcExplosion explosion, Vector3D origin, Vector3D foot, IReadOnlyList<int> bodies)
    {
        if (!Collision!.Touches(bodies, origin, origin, explosion.Area.Radius))
        {
            return 0;
        }

        double middle = Collision.Touches(bodies, origin, origin, DirectHitReach) ? 1
            : ArcExplosionRules.Share(explosion.Area, 0, ArcRoutes.Distance(origin, Collision.Middle(bodies)));
        if (!explosion.Area.Occluded)
        {
            return middle;
        }

        Vector3D eye = origin with { Z = origin.Z + explosion.RaisedBy };
        Double3 way = Double3.From(foot) - Double3.From(eye);
        double length = way.Length();
        if (!(length > 0) || Collision.Raycast(eye, way.Normalized().ToVector3(), length, ArcExplosionDefaults.OcclusionTraceChannel, CollisionComplexity.Complex) is not { } seen)
        {
            return middle;
        }

        return seen.Kind == CollisionHitKind.Placement && bodies.Contains(seen.Index)
            ? Math.Max(middle, ArcExplosionRules.Share(explosion.Area, 0, ArcRoutes.Distance(origin, seen.Point)))
            : 0;
    }
}
