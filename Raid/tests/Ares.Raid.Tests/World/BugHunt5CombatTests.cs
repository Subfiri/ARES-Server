using System.Numerics;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>Regression unit tests for Bug Hunt #5 (Combat, Shields &amp; Grenades).</summary>
public sealed class BugHunt5CombatTests
{
    [Fact]
    public void Rolled_with_zero_radius_returns_unchanged_without_nan()
    {
        Vector3D velocity = new(250, -100, 40);
        Vector3D spin = new(1, 2, 3);
        (Vector3D nextVelocity, Vector3D nextSpin) = WorldGrenades.Rolled(velocity, spin, new Vector3(0, 0, 1), 0);

        Assert.Equal(velocity, nextVelocity);
        Assert.Equal(spin, nextSpin);
        Assert.True(double.IsFinite(nextSpin.X) && double.IsFinite(nextSpin.Y) && double.IsFinite(nextSpin.Z));
        Assert.True(double.IsFinite(nextVelocity.X) && double.IsFinite(nextVelocity.Y) && double.IsFinite(nextVelocity.Z));
    }

    [Fact]
    public void StartKnockout_rejects_while_reviving_or_defib_in_progress()
    {
        (ScriptedPlayer session, _) = PlayerDeathTests.Ready();
        PlayerVitals vitals = session.Member.Vitals;

        Assert.True(vitals.Down());
        Assert.True(vitals.StartRevive(99, 5));
        Assert.False(vitals.StartKnockout(77));
        vitals.InterruptRevive(99);

        vitals.SetDefibInProgress(true);
        Assert.False(vitals.StartKnockout(77));
        vitals.SetDefibInProgress(false);

        Assert.True(vitals.StartKnockout(77));
    }

    [Fact]
    public void StaminaOverTimeRun_rejects_non_positive_period()
    {
        HealingItemDefinition item = new(
            "DA_Item_TestStamina",
            "/Game/Test/BP_Item_TestStamina.BP_Item_TestStamina_C",
            HealingEffectKind.Stamina,
            Amount: 10,
            OverTime: true,
            Duration: 5,
            RepairOverTime: null,
            HoldDuration: 0.5,
            UseDistance: 0,
            Cooldown: 0,
            InfiniteUses: false,
            ConsumedOnUse: true,
            StopWhenAtMax: false,
            BlockUseWhenBeingHealedOverTime: false,
            EnablesPrediction: false,
            WalkOnPrimaryUse: false,
            BlockSprintDuringPrimaryUse: false,
            EffectClass: "/Game/Test/GE_TestStamina.GE_TestStamina_C",
            FinishUseEffect: null,
            FinishUseEffectSource: ItemUseEffectPositionSource.Character);
        GameplayEffectDefinition zeroPeriod = new(
            "/Game/Test/GE_TestStamina.GE_TestStamina_C",
            GameplayEffectDurationPolicy.HasDuration,
            Duration: 5,
            Period: 0,
            ExecutePeriodicOnApplication: false,
            GameplayPeriodInhibitionPolicy.NeverReset,
            Modifiers: [],
            AssetTags: [],
            GrantedTags: [],
            OngoingRequiredTags: [],
            OngoingIgnoredTags: [],
            RemovesEffectsWithTags: []);

        Assert.Throws<ArgumentOutOfRangeException>(() => new StaminaOverTimeRun(1, item, zeroPeriod, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new StaminaOverTimeRun(1, item, zeroPeriod with { Period = -1 }, 0, 0));
    }

    [Theory]
    [InlineData("")]
    [InlineData("NoDotActorClass")]
    [InlineData(".LeadingDot")]
    [InlineData("TrailingDot.")]
    public void GrenadeBunches_rejects_invalid_throw_actor_class_path(string badPath)
    {
        ReplicationContext replication = new(
            GameReplication.Catalog,
            [KnownEnums.NetRole, KnownEnums.WorldItemTrigger, HatchClasses.CollisionEnum],
            new Dictionary<ulong, string>());
        ThrowableDefinition bad = new(
            "DA_Item_BadGrenade",
            "/Game/Test/BP_Item_BadGrenade.BP_Item_BadGrenade_C",
            1,
            badPath,
            RemoteTrigger: false,
            ThrowingDuration: 1,
            MaxLaunchVelocity: 1000,
            LowestLaunchVelocityFactor: 0.1,
            SpawnOnThrow: true,
            TriggerType: "Start",
            FuseSeconds: 3);

        Assert.Throws<ArgumentException>(() => new GrenadeBunches(replication, null, [bad]));
    }
}
