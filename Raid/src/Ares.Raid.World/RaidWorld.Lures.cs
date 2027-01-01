using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World;

/// <content>Lure Grenades: which ARCs go for them and what breaks them.</content>
public sealed partial class RaidWorld
{
    // The lures as ARCs take them for targets.
    private ArcLure[] LuresNow() =>
        [.. Grenades.Lures.Select(lure => new ArcLure(GrenadeBunches.AiTarget(lure.Index), lure.Location, LureGrenades.Reach) { Holder = lure.Holder?.Arc })];

    /// <summary>The actor of a lure, by the component that ARCs target.</summary>
    /// <param name="target">The component.</param>
    /// <returns>The actor's network id; null for anything but a lure.</returns>
    internal ulong? LureTargeted(ulong target) =>
        Grenades.Lures.FirstOrDefault(lure => GrenadeBunches.AiTarget(lure.Index) == target) is { } found ? GrenadeBunches.Guid(found.Index) : null;

    // A lure calls, which ARCs hear. It also keeps them alert where it was for a while once it is gone.
    private void Call(RaidGrenade lure) =>
        Arcs.HearWorldNoise(ArcWorldNoise.Throwable, lure.Location, Clock(), GunshotLoudness.Reach(GameNames.DetonationTags.Lure));

    // Lands a raider's bullet on the lure it hit, if it did.
    private void HurtLure(BulletHit hit)
    {
        if (hit.Actor != 0 && hit.Shot is { Damage: { Damage.Physical: > 0 } damage } && Grenades.Lures.FirstOrDefault(lure => GrenadeBunches.Guid(lure.Index) == hit.Actor) is { } struck)
        {
            Grenades.Hurt(struck, damage.Damage.Physical * Falloff(hit, damage), WorldSeconds(hit.At));
        }
    }

    // Lands an ARC's bullet on the lures it met on its way to where it ended.
    private void HurtLures(ArcWeapon weapon, Vector3D muzzle, Vector3D end)
    {
        foreach (RaidGrenade lure in (RaidGrenade[])[.. Grenades.Lures])
        {
            if (ArcGunnery.CapsuleEntry(muzzle, end, lure.Location, lure.Radius + SurfaceTolerance, lure.Radius + SurfaceTolerance) is not null)
            {
                Grenades.Hurt(lure, weapon.Damage.Amount, WorldSeconds(Clock()));
            }
        }
    }

    // Deals the damage of an explosion to the lures it reaches.
    private void BlastLures(ArcExplosion explosion, Vector3D origin)
    {
        if (explosion.Area.ByExposure)
        {
            return;
        }

        foreach (RaidGrenade lure in (RaidGrenade[])[.. Grenades.Lures])
        {
            double distance = ArcRoutes.Distance(origin, lure.Location);
            double share = ArcExplosionRules.Share(explosion.Area, distance - lure.Radius, distance);
            if (share > 0 && !(explosion.Area.Occluded && Hides(origin with { Z = origin.Z + explosion.RaisedBy }, lure)))
            {
                Grenades.Hurt(lure, explosion.Damage.Sum(damage => damage.Amount) * share, WorldSeconds(Clock()));
            }
        }
    }

    // Whether the map is between a place and a lure. What a lure sticks to touches it and does not count.
    private bool Hides(Vector3D from, RaidGrenade lure)
    {
        Double3 way = Double3.From(lure.Location) - Double3.From(from);
        double length = way.Length() - lure.Radius - SurfaceTolerance;
        return length > 0 && Collision?.Raycast(from, way.Normalized().ToVector3(), length, ArcExplosionDefaults.OcclusionTraceChannel, CollisionComplexity.Complex) is not null;
    }
}
