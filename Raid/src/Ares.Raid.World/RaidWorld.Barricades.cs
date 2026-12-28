using Ares.Raid.World.Actors;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;

namespace Ares.Raid.World;

/// <content>The barricades raiders put down.</content>
public sealed partial class RaidWorld
{
    /// <summary>The barricades raiders put down. Used on the game loop only.</summary>
    public WorldBarricades Barricades { get; }

    /// <summary>What clients are sent about the barricades.</summary>
    public BarricadeBunches BarricadeBunches { get; }

    // Sets up a barricade a raider put down.
    internal void PutDown(RaidPlayer player, PlacedBarricade placed, double now)
    {
        Barricades.Place(PlacedBy(player.Id, placed.Place.Location), placed.Barricade, placed.Place, WorldSeconds(now));
    }

    // The barricade a client names by its actor id.
    internal RaidBarricade? BarricadeOf(ulong guid) =>
        BarricadeBunches.IndexOf(guid) is { } index && index < Barricades.All.Count ? Barricades.All[index] : null;

    // Lands a bullet that hit neither an ARC nor a player on the barricade it hit, if it did.
    private void HitBarricade(BulletHit hit)
    {
        if (BarricadeOf(hit.Actor) is not { } barricade || hit.Shot is not { Damage: { Damage.Physical: > 0 } damage })
        {
            return;
        }

        Barricades.Hit(barricade.Index, damage.Damage.Physical * Falloff(hit, damage), PlacedBy(hit.Shooter, hit.TraceStart), WorldSeconds(hit.At));
    }
}
