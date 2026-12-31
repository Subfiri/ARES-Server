using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Players;
using Ares.Structs.Game.Characters;

namespace Ares.Raid.World;

/// <content>The clouds of gas and smoke in the raid.</content>
public sealed partial class RaidWorld
{
    /// <summary>The clouds of gas and smoke. Used on the game loop only.</summary>
    public WorldGasClouds Gas => field ??= new WorldGasClouds(Dose);

    // Everyone in a cloud breathes it (or burns in incendiary fire), whoever it comes from. ARCs do not. Sight-blocking clouds have no effect.
    private void Dose(RaidGasCloud cloud)
    {
        if (cloud.Kind.Effect is null || cloud.Kind.Radius <= 0)
        {
            return;
        }

        double now = WorldSeconds(Clock());
        bool burns = string.Equals(cloud.Kind.Effect.EffectClass, BurningEffects.Fire.Definition.EffectClass, StringComparison.Ordinal);
        foreach (ReachedPlayer reached in Arcs.Around(cloud.Location, cloud.Kind.Radius, GameData.Mines.GasThroughWalls)?.Players ?? [])
        {
            if (Unsheltered(reached.Target) is not { } player)
            {
                continue;
            }

            if (burns)
            {
                player.Burning.Apply(BurningEffects.Fire, new BurnSource("DA_Item_DoTGrenade", new PlayerHitSource(0, null, null, cloud.Location, cloud.Location, default, GameData.Data.Names.ThermalDamageTag)), now);
            }
            else
            {
                player.Gas.Breathe(now);
            }
        }
    }
}
