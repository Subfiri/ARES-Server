using Ares.Raid.World.Healing;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.Tests.World;

/// <summary>Defibrillator and Integrated Defibrillator revive rules, consumption/cooldown, and edge cases.</summary>
public sealed class DefibrillatorTests
{
    private const double Precision = 1e-9;

    [Fact]
    public void Defibrillator_is_faster_than_manual_revive_and_has_expected_gamedata_values()
    {
        HealingItemDefinition defib = Defib();
        HealingItemDefinition integrated = IntegratedDefib();
        PlayerVitals target = DownedTarget();

        Assert.Equal(HealingEffectKind.Revive, defib.Kind);
        Assert.Equal(50, defib.Amount, Precision);
        Assert.Equal(1.5, defib.HoldDuration, Precision);
        Assert.True(defib.ConsumedOnUse);
        Assert.False(defib.InfiniteUses);
        Assert.Equal(0, defib.Cooldown, Precision);
        Assert.True(target.ReviveSeconds is { } manual && defib.HoldDuration < manual);

        Assert.Equal(HealingEffectKind.Revive, integrated.Kind);
        Assert.Equal(50, integrated.Amount, Precision);
        Assert.Equal(1.5, integrated.HoldDuration, Precision);
        Assert.True(integrated.InfiniteUses);
        Assert.Equal(240, integrated.Cooldown, Precision);
        Assert.True(target.ReviveSeconds is { } manualSeconds && integrated.HoldDuration < manualSeconds);
    }

    [Fact]
    public void Defibrillator_revives_a_downed_player_to_its_revive_health_queues_finish_effect_and_logs()
    {
        HealingItemDefinition defib = Defib();
        (PlayerHealing healing, PlayerHealingLog log) = ReviverHealing();
        PlayerVitals target = DownedTarget();

        bool revived = healing.CompleteDefib(new CompletedUse(defib, Guid.NewGuid(), 100), 99, target);

        Assert.True(revived);
        Assert.Equal(PlayerStateStatus.Alive, target.Status);
        Assert.Equal(Math.Min(target.MaxHealth, defib.Amount), target.Health, Precision);
        Assert.Same(defib, Assert.Single(healing.TakeFinishEffects()));
        Assert.Contains(log.Events, entry => entry.Contains("revived player 99", StringComparison.Ordinal)
            && entry.Contains(defib.TechnicalName, StringComparison.Ordinal));
    }

    [Fact]
    public void Defibrillator_cannot_revive_an_alive_or_dead_player()
    {
        HealingItemDefinition defib = Defib();
        (PlayerHealing healing, PlayerHealingLog log) = ReviverHealing();
        PlayerVitals alive = AliveTarget();
        PlayerVitals dead = DownedTarget();
        Assert.True(dead.Kill(PlayerDeathCause.Damage));

        Assert.False(healing.CompleteDefib(new CompletedUse(defib, Guid.NewGuid(), 100), 10, alive));
        Assert.Equal(PlayerStateStatus.Alive, alive.Status);
        Assert.False(healing.CompleteDefib(new CompletedUse(defib, Guid.NewGuid(), 101), 11, dead));
        Assert.Equal(PlayerStateStatus.Dead, dead.Status);
        Assert.Empty(healing.TakeFinishEffects());
        Assert.Equal(2, log.Events.Count(entry => entry.Contains("revive failed", StringComparison.Ordinal)));
    }

    [Fact]
    public void Defibrillator_cannot_revive_a_player_being_knocked_out()
    {
        HealingItemDefinition defib = Defib();
        (PlayerHealing healing, _) = ReviverHealing();
        PlayerVitals target = DownedTarget();
        Assert.True(target.StartKnockout(42));

        bool revived = healing.CompleteDefib(new CompletedUse(defib, Guid.NewGuid(), 100), 99, target);

        Assert.False(revived);
        Assert.Equal(PlayerStateStatus.Dbno, target.Status);
        Assert.NotNull(target.Knockout);
        Assert.Empty(healing.TakeFinishEffects());
    }

    [Fact]
    public void A_downed_player_is_held_in_place_by_a_knockout_and_a_defibrillator_but_not_by_a_revive()
    {
        PlayerVitals target = DownedTarget();
        Assert.True(target.StartRevive(42, 10));
        Assert.False(target.HeldInPlace);
        target.InterruptRevive(42);

        Assert.True(target.StartKnockout(42));
        Assert.True(target.HeldInPlace);
        target.InterruptKnockout(42);
        Assert.False(target.HeldInPlace);

        target.SetDefibInProgress(true);
        Assert.True(target.HeldInPlace);
        Assert.True(target.DefibRevive(50));
        Assert.False(target.HeldInPlace);
    }

    [Fact]
    public void Defibrillator_can_finish_a_downed_player_who_is_being_manually_revived()
    {
        HealingItemDefinition defib = Defib();
        (PlayerHealing healing, _) = ReviverHealing();
        PlayerVitals target = DownedTarget();
        Assert.True(target.StartRevive(42, 10));

        bool revived = healing.CompleteDefib(new CompletedUse(defib, Guid.NewGuid(), 100), 99, target);

        Assert.True(revived);
        Assert.Equal(PlayerStateStatus.Alive, target.Status);
        Assert.Null(target.Reviving);
        Assert.Equal(Math.Min(target.MaxHealth, defib.Amount), target.Health, Precision);
    }

    [Fact]
    public void DefibRevive_clamps_health_to_max_health_and_rejects_non_positive_health()
    {
        PlayerVitals target = DownedTarget();

        Assert.False(target.DefibRevive(0));
        Assert.False(target.DefibRevive(-10));
        Assert.Equal(PlayerStateStatus.Dbno, target.Status);

        Assert.True(target.DefibRevive(target.MaxHealth + 250));
        Assert.Equal(PlayerStateStatus.Alive, target.Status);
        Assert.Equal(target.MaxHealth, target.Health, Precision);
    }

    [Fact]
    public void Integrated_defibrillator_enforces_cooldown_and_is_not_consumed()
    {
        HealingItemDefinition integrated = IntegratedDefib();
        RaiderVitals downed = new(0, 100, true, 0, 0, false, false);
        RaiderVitals standing = new(100, 100, false, 0, 0, false, false);

        Assert.Equal(HealingRefusal.NotDowned, HealingRules.CanUse(integrated, standing, double.PositiveInfinity));
        Assert.Equal(HealingRefusal.None, HealingRules.CanUse(integrated, downed, double.PositiveInfinity));
        Assert.Equal(HealingRefusal.OnCooldown, HealingRules.CanUse(integrated, downed, 0));
        Assert.Equal(HealingRefusal.OnCooldown, HealingRules.CanUse(integrated, downed, integrated.Cooldown - 0.1));
        Assert.Equal(HealingRefusal.None, HealingRules.CanUse(integrated, downed, integrated.Cooldown));

        HandItemUse use = Assert.IsType<HandItemUse>(HandItemUse.Of(TestGameData.Items.Traits.Of(
            TestGameData.Data.Items.ByTechnicalName[integrated.TechnicalName].UsableIndex)));
        Assert.False(use.Consumes);
        Assert.Equal(integrated.HoldDuration, use.HoldDuration, Precision);
    }

    [Fact]
    public void Defibrillator_complete_without_target_logs_cleanly_and_complete_defib_rejects_non_revive_item()
    {
        HealingItemDefinition defib = Defib();
        HealingItemDefinition bandage = TestGameData.Data.Items.HealingItemsByTechnicalName["DA_Item_HealingHoT_Small"];
        (PlayerHealing healing, PlayerHealingLog log) = ReviverHealing();
        PlayerVitals target = DownedTarget();

        healing.Complete(new CompletedUse(defib, Guid.NewGuid(), 10), 1.0, DateTime.UnixEpoch);
        Assert.Contains(log.Events, entry => entry.Contains("no downed target in range", StringComparison.Ordinal));
        Assert.Throws<ArgumentException>(() => healing.CompleteDefib(new CompletedUse(bandage, Guid.NewGuid(), 11), 99, target));
    }

    private static HealingItemDefinition Defib() => TestGameData.Data.Items.HealingItemsByTechnicalName["DA_Item_Defibrillator"];

    private static HealingItemDefinition IntegratedDefib() => TestGameData.Data.Items.HealingItemsByTechnicalName["DA_Item_IntegratedDefibrillator"];

    private static (PlayerHealing Healing, PlayerHealingLog Log) ReviverHealing()
    {
        PlayerVitals vitals = AliveTarget();
        PlayerHealingLog log = new();
        return (new PlayerHealing(7, vitals, TestGameData.Data.Items, log), log);
    }

    private static PlayerVitals AliveTarget()
    {
        RaidInventory inventory = new(TestGameData.Items, InventoryTests.StandardLoadout());
        return new PlayerVitals(TestGameData.Raid.PlayerVitals, TestGameData.Raid.PlayerDamage, inventory,
            TestGameData.Data.PlayerDowned, TestGameData.Raid.PlayerDowned, () => 0);
    }

    private static PlayerVitals DownedTarget()
    {
        PlayerVitals vitals = AliveTarget();
        Assert.True(vitals.Down());
        return vitals;
    }
}
