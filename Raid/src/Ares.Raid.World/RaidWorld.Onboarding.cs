using Ares.Raid.World.Actors;
using Ares.Raid.World.Onboarding;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World;

/// <summary>What only a new player's first raid has: the copies of levels its client loads, and the ambush.</summary>
public sealed partial class RaidWorld
{
    /// <summary>The ambush of the raid, or null in every other raid. Advanced on the game loop only.</summary>
    public OnboardingAmbush? Ambush { get; }

    /// <summary>
    /// What the client was told to load and what it made of it. Shows whether the server's names for the objects in those levels are the
    /// client's. Written on the game loop only.
    /// </summary>
    public EventLog<string> LevelCopyEvents { get; } = [];

    /// <summary>Whether this is a new player's first raid.</summary>
    internal bool IsOnboarding => GameData.Map.Onboarding is not null;

    private void PlaceMapPickups()
    {
        foreach (MapPickup pickup in MapPickups.All)
        {
            ItemDefinition definition = GameData.Items.Carried.Values.FirstOrDefault(item => item.DataAsset == pickup.Placement.DataAsset)
                ?? throw new WorldPreparationException($"The map places {pickup.Placement.DataAsset}, which is no item players can carry");
            ContainerItem item = new(checked((ushort)definition.UsableIndex), Guid.NewGuid(), pickup.Placement.Amount, 1);
            _ = Pickups.Place(pickup, item);
        }
    }
}
