using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies.Abilities;

namespace Ares.Raid.World;

/// <content>The clouds of gas in the raid.</content>
public sealed partial class RaidWorld
{
    /// <summary>The clouds of gas. Used on the game loop only.</summary>
    public WorldGasClouds Gas { get; }

    // Everyone in a cloud breathes it, whoever it comes from. ARCs do not. Sight-blocking clouds have no effect.
    private void Dose(RaidGasCloud cloud)
    {
        if (cloud.Kind.Effect is null || cloud.Kind.Radius <= 0)
        {
            return;
        }

        double now = WorldSeconds(Clock());
        foreach (ReachedPlayer reached in Arcs.Around(cloud.Location, cloud.Kind.Radius, GameData.Mines.GasThroughWalls)?.Players ?? [])
        {
            Unsheltered(reached.Target)?.Gas.Breathe(now);
        }
    }
}
