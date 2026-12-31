using Ares.Common.GameData;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Onboarding;

/// <summary>What is different on the map of a new player's first raid, the only map with <see cref="MapData.Onboarding"/>.</summary>
public static class OnboardingMap
{
    /// <summary>Most players in an onboarding raid: everyone plays it alone.</summary>
    public const int Players = 1;

    /// <summary>
    /// The map with only what raids do something with. The first raid's containers follow its story, not the rules of other raids, so
    /// they stay as the map places them until ARES plays that part of it. Its door is the one of the ambush
    /// (<see cref="OnboardingAmbush"/>), and its elevator is one like any other.
    /// </summary>
    /// <param name="map">The map.</param>
    /// <returns>The same map when it is not the onboarding's.</returns>
    public static MapData Usable(MapData map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return map.Onboarding is not { Ambush: var ambush } ? map : map.With(content => content with
        {
            Doors = [.. content.Doors.Where(door => door.Cell == ambush.Cell && door.Actor == ambush.Actor)],
            ExploitPreventionAreas = [],
            LootSockets = [],
            LooseItemSockets = [],
            PlacedLoot = [],
            QuestObjects = [],
        });
    }

    /// <summary>The tag clients know the game mode of a map's raids by.</summary>
    /// <param name="map">The map.</param>
    /// <returns>The tag.</returns>
    public static string GameModeTag(MapData map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return map.Onboarding is null ? RaidProtocol.GameModeTag : RaidProtocol.OnboardingGameModeTag;
    }

    /// <summary>The character players have in a map's raids.</summary>
    /// <param name="map">The map.</param>
    /// <returns>The class and its archetype.</returns>
    public static ArchetypeClass Pawn(MapData map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return map.Onboarding is null ? PlayerClasses.Pawn : PlayerClasses.OnboardingPawn;
    }
}
