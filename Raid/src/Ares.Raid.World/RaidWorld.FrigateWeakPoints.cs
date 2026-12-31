using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World;

/// <content>
/// What damages the weak points aboard the Frigate once it has come down: bullets, whoever fires them, blows and explosions,
/// each with its full damage and wherever it lands on one. Whether fire hurts one is not known: it does not.
/// </content>
public sealed partial class RaidWorld
{
    // The placed bodies of each weak point.
    private IReadOnlyList<int>[]? _shipWeakPointBodies;

    /// <summary>How clients get the weak points aboard the Frigate, or null in a raid without them.</summary>
    public FrigateWeakPointCatalog? FrigateWeakPointCatalog { get; }

    // The weak points aboard the Frigate once it has come down, else null.
    private FrigateWeakPoints? LandedWeakPoints => Frigate is { WeakPoints: { } points } && Frigate.Landed(WorldSeconds(Clock())) ? points : null;

    /// <summary>The weak points aboard the Frigate that a sphere touches on its way and that can take damage.</summary>
    /// <param name="from">Its middle at the start.</param>
    /// <param name="to">Its middle at the end.</param>
    /// <param name="radius">Its radius, in centimetres.</param>
    /// <returns>Each of them with its placed bodies.</returns>
    internal IEnumerable<(int Point, IReadOnlyList<int> Bodies)> WeakPointsTouched(Vector3D from, Vector3D to, double radius)
    {
        if (LandedWeakPoints is not { } points || Collision is null)
        {
            yield break;
        }

        for (int point = 0; point < points.Design.Count; point++)
        {
            if (points.Vulnerable(point) && BodiesOf(points, point) is var bodies && Collision.Touches(bodies, from, to, radius))
            {
                yield return (point, bodies);
            }
        }
    }

    /// <summary>Something damages a weak point aboard the Frigate. A sealed door can open once the last of its own is destroyed.</summary>
    /// <param name="point">Its index.</param>
    /// <param name="damage">The damage.</param>
    /// <param name="world">Server world time.</param>
    internal void HurtShipWeakPoint(int point, double damage, double world)
    {
        if (LandedWeakPoints is { } points && points.Hurt(point, damage, world))
        {
            FrigateDoors?.DestroyWeakPoint(points.Design[point].Actor);
        }
    }

    // Whether the object a client hit, by its network id, is a weak point aboard the Frigate.
    private bool IsShipWeakPoint(ulong actor) => FrigateWeakPointCatalog?.Find(actor) is not null;

    // Lands a raider's bullet on the weak point their client says it hit, if it landed there.
    private void HurtShipWeakPoint(BulletHit hit)
    {
        if (LandedWeakPoints is { } points && FrigateWeakPointCatalog?.Find(hit.Actor) is { } point && hit.Shot is { Damage: { Damage.Physical: > 0 } damage }
            && (BodiesOf(points, point) is not { Count: > 0 } bodies || Collision!.Touches(bodies, hit.ImpactPoint, hit.ImpactPoint, WeakPointMargin)))
        {
            HurtShipWeakPoint(point, damage.Damage.Physical * Falloff(hit, damage), WorldSeconds(hit.At));
        }
    }

    // Lands an ARC's bullet that hit the world on the weak point there, if there is one.
    private void HurtShipWeakPoint(ArcWeapon weapon, ArcBulletImpact impact)
    {
        foreach ((int point, _) in WeakPointsTouched(impact.Point, impact.Point, SurfaceTolerance).Take(1))
        {
            HurtShipWeakPoint(point, weapon.Damage.Amount, WorldSeconds(Clock()));
        }
    }

    // Deals the damage of an explosion to the weak points it reaches, as to a wall of ice.
    private void BlastShipWeakPoints(ArcExplosion explosion, Vector3D origin)
    {
        if (explosion.Area.ByExposure)
        {
            return;
        }

        foreach ((int point, IReadOnlyList<int> bodies) in WeakPointsTouched(origin, origin, explosion.Area.Radius))
        {
            double share = BlastShare(explosion, origin, Frigate!.WeakPoints!.Places[point], bodies);
            HurtShipWeakPoint(point, explosion.Damage.Sum(damage => damage.Amount) * share, WorldSeconds(Clock()));
        }
    }

    private IReadOnlyList<int> BodiesOf(FrigateWeakPoints points, int point) =>
        (_shipWeakPointBodies ??= [.. points.Design.Select((_, index) => Collision?.PartsOf(points, index, DoorPartKind.Breakable) ?? [])])[point];
}
