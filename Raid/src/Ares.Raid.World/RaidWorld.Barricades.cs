using Ares.Common.GameData;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World;

/// <content>
/// The barricades raiders put up and dismantle, and what breaks them: bullets of raiders and ARCs, and explosions. What reaches one in other
/// ways, such as blows, flames, a laser or an ARC that rams it, leaves it alone: whether the game lets it is not known.
/// </content>
public sealed partial class RaidWorld
{
    /// <summary>The barricades raiders put up. Used on the game loop only.</summary>
    public WorldBarricades Barricades { get; }

    /// <summary>What clients are sent about the barricades.</summary>
    public BarricadeBunches BarricadeBunches { get; }

    // Sets up a barricade a raider put up.
    internal void PutDown(RaidPlayer player, PlacedBarricade placed, double now) =>
        _ = Barricades.Place(PlacedBy(player.Id, placed.Place.Location), placed.Barricade, placed.Place, WorldSeconds(now));

    // Moves the barricades on. Where one was dismantled its item lies for anybody to take: a whole one, whatever hurt the barricade.
    private void AdvanceBarricades(double world)
    {
        foreach (RaidBarricade barricade in Barricades.Advance(world))
        {
            if (barricade is not { Folding: { } folding, Barricade.Fold: { } fold })
            {
                continue;
            }

            ushort item = checked((ushort)GameData.Data.Items.ByTechnicalName[fold.Item].UsableIndex);
            Pickups.Leave(folding.By, new ContainerItem(item, Guid.NewGuid(), fold.Amount, 1), barricade.Location, barricade.Rotation, world);
        }
    }

    // The barricade whose interaction a client names, if raiders can dismantle it.
    internal RaidBarricade? BarricadeToDismantle(ulong guid) =>
        BarricadeBunches.IndexOfInteraction(guid) is { } index && index < Barricades.All.Count && Barricades.All[index] is { Barricade.Fold: not null } barricade ? barricade : null;

    // The barricade a client names by its actor.
    internal RaidBarricade? BarricadeOf(ulong guid) =>
        BarricadeBunches.IndexOf(guid) is { } index && index < Barricades.All.Count ? Barricades.All[index] : null;

    // Whether an ARC is in a box on what stands at a place. One whose shapes are known is in it when balls as thick as the box
    // that pass through its length at each height meet a part.
    private bool ArcIn(DeployPlacement place, LocalBox box)
    {
        return Arcs.Bodies.Any(body => body.Hull is { } hull ? Passes(hull) : Reaches(body));

        bool Passes(ArcHull hull)
        {
            double thickness = Math.Min(box.HalfSize.X, box.HalfSize.Z);
            int heights = (int)Math.Ceiling(box.HalfSize.Z / thickness);
            return Enumerable.Range(0, heights).Select(step => box.Middle.Z - box.HalfSize.Z + (box.HalfSize.Z * ((2 * step) + 1) / heights))
                .Any(height => hull.Meet(At(-box.HalfSize.Y, height), At(box.HalfSize.Y, height), thickness) is not null);
        }

        bool Reaches(ArcBlastBody body)
        {
            Vector3D seen = place.Rotation.Unrotate((Double3.From(body.Centre) - Double3.From(place.Location)).ToVector3D());
            return new Double3(Past(seen.X - box.Middle.X, box.HalfSize.X), Past(seen.Y - box.Middle.Y, box.HalfSize.Y), Past(seen.Z - box.Middle.Z, box.HalfSize.Z)).Length() < body.Radius;
        }

        Vector3D At(double aside, double height) =>
            (Double3.From(place.Location) + Double3.From(place.Rotation.Rotate(new Vector3D(box.Middle.X, box.Middle.Y + aside, height)))).ToVector3D();

        static double Past(double from, double half) => Math.Max(0, Math.Abs(from) - half);
    }

    // Lands an ARC's bullet that hit the world on the wall of ice, the barricade, or the Frigate's shield or weak point there.
    private void HurtObjects(ArcWeapon weapon, ArcBulletImpact impact)
    {
        HurtWall(weapon, impact);
        HurtBarricade(weapon, impact);
        HurtShield(weapon, impact);
        HurtShipWeakPoint(weapon, impact);
    }

    // Deals the damage of an explosion to the walls of ice, the barricades, the lures, and the Frigate's shields and weak points it reaches.
    private void BlastObjects(ArcExplosion explosion, Vector3D origin)
    {
        BlastWalls(explosion, origin);
        BlastBarricades(explosion, origin);
        BlastLures(explosion, origin);
        BlastShields(explosion, origin);
        BlastShipWeakPoints(explosion, origin);
    }

    // Lands a raider's bullet on the barricade their client says it hit, if it landed there.
    private void HurtBarricade(BulletHit hit)
    {
        if (BarricadeOf(hit.Actor) is { } barricade && hit.Shot is { Damage: { Damage.Physical: > 0 } damage }
            && (Collision is null || barricade.Bodies.Count == 0 || Collision.Touches(barricade.Bodies, hit.ImpactPoint, hit.ImpactPoint, WeakPointMargin)))
        {
            _ = Barricades.Hurt(barricade.Index, damage.Damage.Physical * Falloff(hit, damage), PlacedBy(hit.Shooter, hit.TraceStart), WorldSeconds(hit.At));
        }
    }

    // Lands an ARC's bullet that hit the world on the barricade there, if there is one.
    private void HurtBarricade(ArcWeapon weapon, ArcBulletImpact impact)
    {
        if (Barricades.Live.FirstOrDefault(barricade => Collision!.Touches(barricade.Bodies, impact.Point, impact.Point, SurfaceTolerance)) is { } hit)
        {
            _ = Barricades.Hurt(hit.Index, weapon.Damage.Amount, null, WorldSeconds(Clock()));
        }
    }

    // Deals the damage of an explosion to the barricades it reaches, as to a wall of ice.
    private void BlastBarricades(ArcExplosion explosion, Vector3D origin)
    {
        if (explosion.Area.ByExposure || Collision is null)
        {
            return;
        }

        foreach (RaidBarricade barricade in (RaidBarricade[])[.. Barricades.Live])
        {
            double share = BlastShare(explosion, origin, barricade.Location, barricade.Bodies);
            _ = Barricades.Hurt(barricade.Index, explosion.Damage.Sum(damage => damage.Amount) * share, null, WorldSeconds(Clock()));
        }
    }
}
