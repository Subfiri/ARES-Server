using System.Text.Json;
using Ares.Common.GameData;
using Ares.Structs.Game.Inventory;

namespace Ares.GameDataExtract.Tests;

/// <summary>Synthetic unit tests for <see cref="DoorBlockerDefinition"/> serialization and table registration.</summary>
public sealed class DoorBlockerReaderTests
{
    [Fact]
    public void Table_is_registered_in_game_tables()
    {
        Assert.Contains(GameTables.DoorBlockers, GameTables.All);
        Assert.Equal("door-blockers.json", GameTables.DoorBlockers);
    }

    [Fact]
    public void Door_blocker_definition_round_trips_through_game_data_json()
    {
        DoorBlockerDefinition original = new(
            "DA_Item_DoorBlocker",
            "/Game/Pioneer/Items/Deployables/DoorBlocker/BP_Item_DoorBlocker.BP_Item_DoorBlocker_C",
            "/Game/Pioneer/Items/Deployables/DoorBlocker/BP_DeployedDoorBlocker.BP_DeployedDoorBlocker_C",
            Range: 250,
            HoldDuration: 1.5,
            ConsumedOnUse: true,
            WalkOnPrimaryUse: true,
            BlockSprintDuringPrimaryUse: true);

        string json = JsonSerializer.Serialize(original, GameDataJsonContext.Default.DoorBlockerDefinition);
        Assert.Contains("\"technicalName\":\"DA_Item_DoorBlocker\"", json, StringComparison.Ordinal);
        Assert.Contains("\"actorClass\":", json, StringComparison.Ordinal);

        DoorBlockerDefinition? roundTripped = JsonSerializer.Deserialize(json, GameDataJsonContext.Default.DoorBlockerDefinition);
        Assert.NotNull(roundTripped);
        Assert.Equal(original, roundTripped);
    }
}
