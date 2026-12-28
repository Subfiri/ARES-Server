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
            -699310837,
            ConsumedOnUse: true,
            EquipTime: 0.25,
            UnequipTime: 0.3,
            ReEquipTime: 0.25,
            MaxStackCount: 3,
            Weight: 0.2,
            DeployedActorClass: "/Game/Pioneer/Items/Deployables/DoorBlocker/BP_DeployedDoorBlocker.BP_DeployedDoorBlocker_C",
            PreviewActorClass: "/Game/Pioneer/Items/Deployables/DoorBlocker/BP_Actor_DoorBlocker_PreviewMesh.BP_Actor_DoorBlocker_PreviewMesh_C",
            ItemActorClass: "/Game/Pioneer/Items/Deployables/DoorBlocker/BP_ItemActor_DoorBlocker.BP_ItemActor_DoorBlocker_C",
            DeploymentEffect: "/Game/Pioneer/Effects/DataAssets/Items/DA_DeploymentProgress.DA_DeploymentProgress",
            CompleteSound: "/Game/Pioneer/Audio/Gadgets/DoorBlocker/DoorBlocker_Deploy.DoorBlocker_Deploy");

        string json = JsonSerializer.Serialize(original, GameDataJsonContext.Default.DoorBlockerDefinition);
        Assert.Contains("\"technicalName\":\"DA_Item_DoorBlocker\"", json, StringComparison.Ordinal);
        Assert.Contains("\"deployedActorClass\":", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"range\":", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"useDeploymentTime\":", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"deploymentTime\":", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"completeSoundDistance\":", json, StringComparison.Ordinal);

        DoorBlockerDefinition? roundTripped = JsonSerializer.Deserialize(json, GameDataJsonContext.Default.DoorBlockerDefinition);
        Assert.NotNull(roundTripped);
        Assert.Equal(original, roundTripped);
    }

    [Fact]
    public void Door_blocker_definition_omits_null_optional_fields()
    {
        DoorBlockerDefinition minimal = new(
            "DA_Item_DoorBlocker",
            "/Game/Pioneer/Items/Deployables/DoorBlocker/BP_Item_DoorBlocker.BP_Item_DoorBlocker_C",
            -699310837,
            ConsumedOnUse: true,
            EquipTime: 0.25,
            UnequipTime: 0.3,
            ReEquipTime: 0.25,
            MaxStackCount: 3,
            Weight: 0.2);

        string json = JsonSerializer.Serialize(minimal, GameDataJsonContext.Default.DoorBlockerDefinition);
        Assert.DoesNotContain("deployedActorClass", json, StringComparison.Ordinal);
        Assert.DoesNotContain("previewActorClass", json, StringComparison.Ordinal);
        Assert.DoesNotContain("itemActorClass", json, StringComparison.Ordinal);
        Assert.DoesNotContain("deploymentEffect", json, StringComparison.Ordinal);
        Assert.DoesNotContain("completeSound", json, StringComparison.Ordinal);
        Assert.DoesNotContain("range", json, StringComparison.Ordinal);
        Assert.DoesNotContain("useDeploymentTime", json, StringComparison.Ordinal);
        Assert.DoesNotContain("deploymentTime", json, StringComparison.Ordinal);
        Assert.DoesNotContain("completeSoundDistance", json, StringComparison.Ordinal);
    }
}
