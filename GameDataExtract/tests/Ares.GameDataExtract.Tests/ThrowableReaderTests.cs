using System.Text.Json;
using Ares.Common.GameData;
using Ares.GameDataExtract.Items;
using Ares.Structs.Core.Assets;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Physics;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.Tests;

/// <summary>Synthetic unit tests for <see cref="ThrowableReader"/> defaults, <see cref="EngineStructs.GameplayCueTag"/>, and <see cref="ThrowableDefinition"/> serialization.</summary>
public sealed class ThrowableReaderTests
{
    [Fact]
    public void Class_defaults_match_u_throwable_item()
    {
        Assert.Equal(5, ThrowableReader.DefaultChargeTimerDuration);
        Assert.Equal(1, ThrowableReader.DefaultThrowingDuration);
        Assert.Equal(800, ThrowableReader.DefaultMaxLaunchVelocity);
        Assert.Equal(0.05, ThrowableReader.DefaultLowestLaunchVelocityFactor);
        Assert.True(ThrowableReader.DefaultSpawnOnThrow);
    }

    [Fact]
    public void Gameplay_cue_tag_is_registered_in_engine_structs()
    {
        Assert.True(EngineStructs.ByPath.TryGetValue("/Script/GameplayAbilities.GameplayCueTag", out StructSchema? schema));
        Assert.Same(EngineStructs.GameplayCueTag, schema);
        PropertyField? field = Assert.Single(schema.Members);
        Assert.NotNull(field);
        Assert.Equal("GameplayCueTag", field.Name);
        Assert.Equal(PropertyType.StructOf(EngineStructs.GameplayTag), field.Type);
    }

    [Fact]
    public void Throwable_definition_round_trips_through_game_data_json()
    {
        FloatCurveKey[] chargeCurve =
        [
            new(0, 0.25f, CurveInterpolation.Linear, 0, 0),
            new(1, 1.0f, CurveInterpolation.Linear, 0, 0),
        ];

        ThrowableDefinition original = new(
            "DA_Item_HEGrenade",
            "/Game/Pioneer/Items/_GENERATED_/ExplosionThrowable/HEGrenade/BP_Item_HEGrenade.BP_Item_HEGrenade_C",
            787027311,
            "/Game/Pioneer/Items/_GENERATED_/ExplosionThrowable/HEGrenade/BP_WItem_HEGrenade.BP_WItem_HEGrenade_C",
            RemoteTrigger: false,
            ThrowingDuration: ThrowableReader.DefaultThrowingDuration,
            MaxLaunchVelocity: 2160,
            LowestLaunchVelocityFactor: ThrowableReader.DefaultLowestLaunchVelocityFactor,
            SpawnOnThrow: ThrowableReader.DefaultSpawnOnThrow,
            TriggerType: "Start",
            FuseSeconds: 3,
            Blast: new JumpMineBlast(
                new BlastArea("GETT_HEGrenade_C", 750, [], true),
                true,
                [],
                new ArcAttackDamage(ArcDamageType.Explosive, 80)),
            ChargeTimerDuration: 2.5,
            LaunchVelocityChargeCurve: chargeCurve);

        string json = JsonSerializer.Serialize(original, GameDataJsonContext.Default.ThrowableDefinition);
        Assert.Contains("\"triggerType\":\"Start\"", json, StringComparison.Ordinal);
        Assert.Contains("\"chargeTimerDuration\":2.5", json, StringComparison.Ordinal);
        Assert.Contains("\"launchVelocityChargeCurve\":", json, StringComparison.Ordinal);

        ThrowableDefinition? roundTripped = JsonSerializer.Deserialize(json, GameDataJsonContext.Default.ThrowableDefinition);
        Assert.NotNull(roundTripped);
        Assert.Equal(original.TechnicalName, roundTripped.TechnicalName);
        Assert.Equal(original.TriggerType, roundTripped.TriggerType);
        Assert.Equal(original.FuseSeconds, roundTripped.FuseSeconds);
        Assert.Equal(original.ThrowingDuration, roundTripped.ThrowingDuration);
        Assert.Equal(original.MaxLaunchVelocity, roundTripped.MaxLaunchVelocity);
        Assert.Equal(original.LowestLaunchVelocityFactor, roundTripped.LowestLaunchVelocityFactor);
        Assert.Equal(original.SpawnOnThrow, roundTripped.SpawnOnThrow);
        Assert.Equal(2.5, roundTripped.ChargeTimerDuration);
        Assert.Equal(chargeCurve, roundTripped.LaunchVelocityChargeCurve);
    }

    [Fact]
    public void Throwable_definition_defaults_charge_timer_and_omits_null_curve()
    {
        ThrowableDefinition withoutCurve = new(
            "DA_Item_Smoke",
            "/Game/BP_Item_Smoke.BP_Item_Smoke_C",
            1,
            "/Game/BP_WItem_Smoke.BP_WItem_Smoke_C",
            RemoteTrigger: false,
            ThrowingDuration: ThrowableReader.DefaultThrowingDuration,
            MaxLaunchVelocity: 800,
            LowestLaunchVelocityFactor: ThrowableReader.DefaultLowestLaunchVelocityFactor,
            SpawnOnThrow: ThrowableReader.DefaultSpawnOnThrow);

        string json = JsonSerializer.Serialize(withoutCurve, GameDataJsonContext.Default.ThrowableDefinition);
        Assert.DoesNotContain("launchVelocityChargeCurve", json, StringComparison.Ordinal);
        Assert.DoesNotContain("maxHealth", json, StringComparison.Ordinal);
        Assert.DoesNotContain("friendlyFire", json, StringComparison.Ordinal);
        Assert.DoesNotContain("disarmHoldDuration", json, StringComparison.Ordinal);
        Assert.Contains("\"chargeTimerDuration\":5", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Remote_trigger_definition_round_trips_delay_health_and_disarm_duration()
    {
        ThrowableDefinition triggerNade = new(
            "DA_Item_StickyRemoteGrenade",
            "/Game/Pioneer/Items/_GENERATED_/ExplosionThrowable/StickyRemoteGrenade/BP_Item_StickyRemoteGrenade.BP_Item_StickyRemoteGrenade_C",
            -853193179,
            "/Game/Pioneer/Items/_GENERATED_/ExplosionThrowable/StickyRemoteGrenade/BP_WItem_StickyRemoteGrenade.BP_WItem_StickyRemoteGrenade_C",
            RemoteTrigger: true,
            ThrowingDuration: 1,
            MaxLaunchVelocity: 2160,
            LowestLaunchVelocityFactor: 0.05,
            SpawnOnThrow: true,
            TriggerType: "Manual",
            FuseSeconds: 1.5,
            Blast: new JumpMineBlast(
                new BlastArea("GETT_StickyRemoteGrenade_C", 750, [], true),
                true,
                [],
                new ArcAttackDamage(ArcDamageType.Explosive, 90)),
            Push: new JumpMinePush(ForceMagnitude.Heavy, ForceMagnitude.Medium, true),
            MaxHealth: 5.0,
            FriendlyFire: true,
            DisarmHoldDuration: 2.0);

        string json = JsonSerializer.Serialize(triggerNade, GameDataJsonContext.Default.ThrowableDefinition);
        Assert.Contains("\"remoteTrigger\":true", json, StringComparison.Ordinal);
        Assert.Contains("\"triggerType\":\"Manual\"", json, StringComparison.Ordinal);
        Assert.Contains("\"fuseSeconds\":1.5", json, StringComparison.Ordinal);
        Assert.Contains("\"maxHealth\":5", json, StringComparison.Ordinal);
        Assert.Contains("\"friendlyFire\":true", json, StringComparison.Ordinal);
        Assert.Contains("\"disarmHoldDuration\":2", json, StringComparison.Ordinal);

        ThrowableDefinition? roundTripped = JsonSerializer.Deserialize(json, GameDataJsonContext.Default.ThrowableDefinition);
        Assert.NotNull(roundTripped);
        Assert.True(roundTripped.RemoteTrigger);
        Assert.Equal("Manual", roundTripped.TriggerType);
        Assert.Equal(1.5, roundTripped.FuseSeconds);
        Assert.Equal(5.0, roundTripped.MaxHealth);
        Assert.True(roundTripped.FriendlyFire);
        Assert.Equal(2.0, roundTripped.DisarmHoldDuration);
    }
}
