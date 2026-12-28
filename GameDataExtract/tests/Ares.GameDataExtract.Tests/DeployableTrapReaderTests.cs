using System.Text.Json;
using Ares.Common.GameData;
using Ares.GameDataExtract.Items;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Physics;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.Tests;

/// <summary>Synthetic unit tests for <see cref="DeployableTrapReader"/> target coverage and <see cref="DeployableTrapDefinition"/> serialization.</summary>
public sealed class DeployableTrapReaderTests
{
    [Fact]
    public void Target_technical_names_cover_all_eleven_remaining_deployable_traps()
    {
        string[] expected =
        [
            "DA_Item_LaserTrap_DoTGrenade",
            "DA_Item_LaserTrap_SmokeGrenade",
            "DA_Item_LaserTrap_StaminaDoT",
            "DA_Item_LaserTrap_ThrowableDecoy",
            "DA_Item_TimedMine_Explosive",
            "DA_Item_Deployable_RemoteFlareTrap",
            "DA_Item_DoorBlocker",
            "DA_Item_EmitterTrap_TeslaCoil",
            "DA_Item_RemoteTrap_FireworkBox",
            "DA_Item_WhiteFlag",
            "DA_Item_Deployable_SoundTrap",
        ];

        Assert.Equal(11, DeployableTrapReader.TargetTechnicalNames.Count);
        Assert.All(expected, name => Assert.Contains(name, (IReadOnlySet<string>)DeployableTrapReader.TargetTechnicalNames));
    }

    [Fact]
    public void Table_is_registered_in_game_tables()
    {
        Assert.Contains(GameTables.DeployableTraps, GameTables.All);
        Assert.Equal("deployable-traps.json", GameTables.DeployableTraps);
    }

    [Fact]
    public void Deployable_trap_definition_round_trips_through_game_data_json()
    {
        DeployableTrapDefinition original = new(
            "DA_Item_TimedMine_Explosive",
            "/Game/Pioneer/Items/Deployables/TimedMine_Explosive/BP_Item_TimedMine_Explosive.BP_Item_TimedMine_Explosive_C",
            123456789,
            "/Game/Pioneer/Items/Deployables/TimedMine_Explosive/BP_WItem_TimedMine_Explosive.BP_WItem_TimedMine_Explosive_C",
            HoldDuration: 1.5,
            Cooldown: 0.5,
            ConsumedOnUse: true,
            WalkOnPrimaryUse: true,
            BlockSprintDuringPrimaryUse: true,
            Placement: new DeployPlacementRules(250),
            ServerTriggers:
            [
                new DeployableTrapTriggerStep("OnPlacement", "Start", 2.0),
                new DeployableTrapTriggerStep("OnDetonationStart", "Manual", 0.5),
            ],
            WatchRadius: 400,
            MaxHealth: 10,
            FriendlyFire: true,
            Blast: new JumpMineBlast(
                new BlastArea("GETT_TimedMine_C", 500, [], true),
                true,
                ["/Game/Effects/GE_TimedMine.GE_TimedMine_C"],
                new ArcAttackDamage(ArcDamageType.Explosive, 100)),
            Push: new JumpMinePush(ForceMagnitude.Medium, ForceMagnitude.Small, Weakens: true),
            Leaves: "/Game/Items/BP_GasCloud.BP_GasCloud_C");

        string json = JsonSerializer.Serialize(original, GameDataJsonContext.Default.DeployableTrapDefinition);
        Assert.Contains("\"technicalName\":\"DA_Item_TimedMine_Explosive\"", json, StringComparison.Ordinal);
        Assert.Contains("\"serverTriggers\":", json, StringComparison.Ordinal);

        DeployableTrapDefinition? roundTripped = JsonSerializer.Deserialize(json, GameDataJsonContext.Default.DeployableTrapDefinition);
        Assert.NotNull(roundTripped);
        Assert.Equal(original.TechnicalName, roundTripped.TechnicalName);
        Assert.Equal(original.AssetId, roundTripped.AssetId);
        Assert.Equal(original.ActorClass, roundTripped.ActorClass);
        Assert.Equal(original.HoldDuration, roundTripped.HoldDuration);
        Assert.Equal(original.Cooldown, roundTripped.Cooldown);
        Assert.Equal(original.ConsumedOnUse, roundTripped.ConsumedOnUse);
        Assert.Equal(original.Placement, roundTripped.Placement);
        Assert.Equal(original.ServerTriggers, roundTripped.ServerTriggers);
        Assert.Equal(original.WatchRadius, roundTripped.WatchRadius);
        Assert.Equal(original.MaxHealth, roundTripped.MaxHealth);
        Assert.Equal(original.FriendlyFire, roundTripped.FriendlyFire);
        Assert.Equal(original.Push, roundTripped.Push);
        Assert.Equal(original.Leaves, roundTripped.Leaves);
    }

    [Fact]
    public void Deployable_trap_definition_omits_null_optional_fields()
    {
        DeployableTrapDefinition minimal = new(
            "DA_Item_WhiteFlag",
            "/Game/Pioneer/Items/Deployables/WhiteFlag/BP_Item_WhiteFlag.BP_Item_WhiteFlag_C",
            1,
            "/Game/Pioneer/Items/Deployables/WhiteFlag/BP_WItem_WhiteFlag.BP_WItem_WhiteFlag_C",
            HoldDuration: 0,
            Cooldown: 0.5,
            ConsumedOnUse: true,
            WalkOnPrimaryUse: false,
            BlockSprintDuringPrimaryUse: false,
            Placement: new DeployPlacementRules(200),
            ServerTriggers: []);

        string json = JsonSerializer.Serialize(minimal, GameDataJsonContext.Default.DeployableTrapDefinition);
        Assert.DoesNotContain("watchRadius", json, StringComparison.Ordinal);
        Assert.DoesNotContain("maxHealth", json, StringComparison.Ordinal);
        Assert.DoesNotContain("friendlyFire", json, StringComparison.Ordinal);
        Assert.DoesNotContain("blast", json, StringComparison.Ordinal);
        Assert.DoesNotContain("push", json, StringComparison.Ordinal);
        Assert.DoesNotContain("leaves", json, StringComparison.Ordinal);
    }
}
