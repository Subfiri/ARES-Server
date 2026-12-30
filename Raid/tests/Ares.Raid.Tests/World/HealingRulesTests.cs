using Ares.Raid.World.Healing;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.Tests.World;

/// <summary><see cref="HealingRules"/> on bandage-, shield-recharger- and defibrillator-shaped items.</summary>
public sealed class HealingRulesTests
{
    private const double Precision = 1e-9;

    /// <summary>A bandage: 20 health over 10 seconds.</summary>
    private static readonly HealingItemDefinition s_bandage = Item(HealingEffectKind.Health, 20, overTime: true, duration: 10);

    /// <summary>A shield recharger: 40 charge, 2 per second in quarter-second steps, no extra delay.</summary>
    private static readonly HealingItemDefinition s_recharger = Item(
        HealingEffectKind.Shield, 40, overTime: true, repair: new ArmorOverTimeConfig(2, 0.25, 0));

    private static readonly RaiderVitals s_hurt = new(50, 100, false, 20, 80, false, false);

    [Fact]
    public void InstantRestoreIsClampedToTheMaximum()
    {
        Assert.Equal(70, HealingRules.Restore(50, 20, 100), Precision);
        Assert.Equal(100, HealingRules.Restore(90, 20, 100), Precision);
        Assert.Equal(100, HealingRules.Restore(100, 20, 100), Precision);
    }

    [Fact]
    public void HealOverTimeSplitsTheAmountOverElevenExecutions()
    {
        HealOverTime heal = HealingRules.StartHealOverTime(s_bandage, 30);

        Assert.Equal(11, heal.Executions);
        Assert.Equal(20.0 / 11, heal.PerExecution, Precision);
        Assert.Equal(20, heal.Total, Precision);
        Assert.Equal(10.1, heal.Duration, Precision);
        Assert.Equal(50, heal.TargetValue, Precision);
        Assert.Equal(0, heal.ExecutionsDueBy(-0.1));
        Assert.Equal(1, heal.ExecutionsDueBy(0));
        Assert.Equal(1, heal.ExecutionsDueBy(0.999));
        Assert.Equal(2, heal.ExecutionsDueBy(1));
        Assert.Equal(11, heal.ExecutionsDueBy(10));
        Assert.Equal(11, heal.ExecutionsDueBy(1000));
    }

    [Fact]
    public void HealOverTimeTargetIsNotClamped()
    {
        Assert.Equal(110, HealingRules.StartHealOverTime(s_bandage, 90).TargetValue, Precision);
    }

    [Fact]
    public void HealOverTimeRoundsTheDurationToWholePeriods()
    {
        Assert.Equal(4, HealingRules.StartHealOverTime(Item(HealingEffectKind.Health, 20, overTime: true, duration: 2.5), 0).Executions);
        Assert.Equal(3, HealingRules.StartHealOverTime(Item(HealingEffectKind.Health, 20, overTime: true, duration: 2.4), 0).Executions);
        Assert.Equal(1, HealingRules.StartHealOverTime(Item(HealingEffectKind.Health, 20, overTime: true, duration: 0), 0).Executions);
    }

    [Fact]
    public void HealOverTimeCatchesUpOverIrregularFrames()
    {
        HealOverTime heal = HealingRules.StartHealOverTime(s_bandage, 30);
        double[] frames = [.. Enumerable.Repeat(1.0 / 60, 300), 0.7, 2.3, .. Enumerable.Repeat(1.0 / 30, 60)];

        (double health, int applied) = RunHeal(heal, 30, 100, frames);

        Assert.Equal(11, applied);
        Assert.Equal(50, health, Precision);
        Assert.Equal(RunHeal(heal, 30, 100, [10]).Health, health, Precision);
    }

    [Fact]
    public void HealOverTimeReachesItsLastExecutionOnSixtyHertzFrames()
    {
        HealOverTime heal = HealingRules.StartHealOverTime(s_bandage, 30);

        (double health, int applied) = RunHeal(heal, 30, 100, [.. Enumerable.Repeat(1.0 / 60, 600)]);

        Assert.Equal(11, applied);
        Assert.Equal(50, health, Precision);
    }

    [Fact]
    public void HealOverTimeStopsAtFullHealth()
    {
        HealOverTime heal = HealingRules.StartHealOverTime(s_bandage, 90);

        (double health, int applied) = RunHeal(heal, 90, 100, [.. Enumerable.Repeat(0.5, 40)]);

        Assert.Equal(6, applied);
        Assert.Equal(100, health, Precision);
    }

    [Fact]
    public void ShieldRepairWaitsForTheDelayThenStepsEachPeriod()
    {
        HealingItemDefinition item = Item(HealingEffectKind.Shield, 10, overTime: true, repair: new ArmorOverTimeConfig(2, 1, 1));
        ShieldRepair repair = HealingRules.StartShieldRepair(item, 20);

        Assert.Equal(5, repair.Steps);
        Assert.Equal(30, repair.TargetValue, Precision);
        Assert.Equal(0, repair.StepsDueBy(0));
        Assert.Equal(0, repair.StepsDueBy(1.99));
        Assert.Equal(1, repair.StepsDueBy(2));
        Assert.Equal(5, repair.StepsDueBy(6));
        Assert.Equal(5, repair.StepsDueBy(100));
        Assert.Equal(2, repair.AmountAfter(1), Precision);
        Assert.Equal(10, repair.AmountAfter(5), Precision);
    }

    [Theory]
    [InlineData("/Game/Pioneer/Items/Armor/LightBody/BP_Item_Armor_LightBody.BP_Item_Armor_LightBody_C", 40, 0.4, 0.2, 1.0)]
    [InlineData("/Game/Pioneer/Items/Armor/MediumBody/BP_Item_Armor_MediumBody.BP_Item_Armor_MediumBody_C", 70, 0.425, 0.2, 0.95)]
    [InlineData("/Game/Pioneer/Items/Armor/HeavyBody/BP_Item_Armor_HeavyBody.BP_Item_Armor_HeavyBody_C", 90, 0.525, 0.15, 0.9)]
    public void ShieldEquipChargeUpWaitsInitialDelayThenStepsToMax(
        string itemClass,
        double maxArmor,
        double mitigation,
        double durabilityLoss,
        double speedMultiplier)
    {
        ShieldDefinition shield = new(
            itemClass,
            maxArmor,
            mitigation,
            durabilityLoss,
            [ArmorZone.Body, ArmorZone.Head, ArmorZone.Legs],
            new ShieldChargeUp(2, 0.25, 1),
            speedMultiplier,
            speedMultiplier);

        ShieldRepair chargeUp = HealingRules.StartShieldChargeUp(shield, maxArmor - 10);

        Assert.Equal(10, chargeUp.Total, Precision);
        Assert.Equal(0.5, chargeUp.StepAmount, Precision);
        Assert.Equal(20, chargeUp.Steps);
        Assert.Equal(maxArmor, chargeUp.TargetValue, Precision);
        Assert.Equal(0, chargeUp.StepsDueBy(1.24));
        Assert.Equal(1, chargeUp.StepsDueBy(1.25));
        Assert.Equal(0.5, chargeUp.AmountAfter(1), Precision);
        Assert.Equal(10, chargeUp.AmountAfter(20), Precision);
        Assert.Equal(maxArmor, RunRepair(chargeUp, maxArmor - 10, maxArmor, [.. Enumerable.Repeat(0.25, 40)]), Precision);
    }

    [Fact]
    public void ShieldEquipChargeUpHasZeroStepsWhenAlreadyFull()
    {
        ShieldDefinition shield = new(
            "/Game/Pioneer/Items/Armor/LightBody/BP_Item_Armor_LightBody.BP_Item_Armor_LightBody_C",
            40,
            0.4,
            0.2,
            [ArmorZone.Body, ArmorZone.Head, ArmorZone.Legs],
            new ShieldChargeUp(2, 0.25, 1),
            1,
            1);

        ShieldRepair chargeUp = HealingRules.StartShieldChargeUp(shield, 40);

        Assert.Equal(0, chargeUp.Total, Precision);
        Assert.Equal(0, chargeUp.Steps);
    }

    [Fact]
    public void ShieldRepairLastStepTakesWhatIsLeft()
    {
        HealingItemDefinition item = Item(HealingEffectKind.Shield, 5, overTime: true, repair: new ArmorOverTimeConfig(2, 1, 1));
        ShieldRepair repair = HealingRules.StartShieldRepair(item, 0);

        Assert.Equal(3, repair.Steps);
        Assert.Equal(4, repair.AmountAfter(2), Precision);
        Assert.Equal(5, repair.AmountAfter(3), Precision);
    }

    [Fact]
    public void ShieldRepairInQuarterSecondStepsCatchesUpOverIrregularFrames()
    {
        ShieldRepair repair = HealingRules.StartShieldRepair(s_recharger, 0);
        double[] frames = [.. Enumerable.Repeat(1.0 / 60, 600), 1.3, .. Enumerable.Repeat(1.0 / 45, 400)];

        Assert.Equal(0.5, repair.StepAmount, Precision);
        Assert.Equal(80, repair.Steps);
        Assert.Equal(0.5, repair.AmountAfter(repair.StepsDueBy(0.25)), Precision);
        Assert.Equal(40, RunRepair(repair, 0, 80, frames), Precision);
        Assert.Equal(40, RunRepair(repair, 0, 80, [20]), Precision);
    }

    [Fact]
    public void ShieldRepairStopsAtAFullShield()
    {
        ShieldRepair repair = HealingRules.StartShieldRepair(s_recharger, 30);

        // The target is the start charge plus the whole repair, past the shield's maximum.
        Assert.Equal(30 + s_recharger.Amount, repair.TargetValue, Precision);
        Assert.Equal(50, RunRepair(repair, 30, 50, [.. Enumerable.Repeat(1.0 / 60, 1500)]), Precision);
    }

    [Fact]
    public void ReviveRaisesHealthOnlyWhenBelowTheReviveHealth()
    {
        HealingItemDefinition defib = Item(HealingEffectKind.Revive, 50);

        Assert.Equal(50, HealingRules.HealthAfterRevive(defib, 0, 100), Precision);
        Assert.Equal(70, HealingRules.HealthAfterRevive(defib, 20, 100), Precision);
        Assert.Equal(60, HealingRules.HealthAfterRevive(defib, 60, 100), Precision);
    }

    [Fact]
    public void UsableItemsAreNotRefused()
    {
        Assert.Equal(HealingRefusal.None, HealingRules.CanUse(s_bandage, s_hurt, double.PositiveInfinity));
        Assert.Equal(HealingRefusal.None, HealingRules.CanUse(s_recharger, s_hurt, double.PositiveInfinity));
        Assert.Equal(HealingRefusal.None, HealingRules.CanUse(s_bandage, s_hurt with { HealOverTimeRunning = true }, 0));
        Assert.Equal(HealingRefusal.None, HealingRules.CanUse(Item(HealingEffectKind.Health, 20, stopWhenAtMax: false), s_hurt with { Health = 100 }, 0));
        Assert.Equal(HealingRefusal.None, HealingRules.CanUse(Item(HealingEffectKind.Revive, 50), s_hurt with { IsDowned = true }, 0));
    }

    [Fact]
    public void ItemsOnCooldownAreRefused()
    {
        HealingItemDefinition integrated = Item(HealingEffectKind.Shield, 40, cooldown: 120, infiniteUses: true);

        Assert.Equal(HealingRefusal.OnCooldown, HealingRules.CanUse(integrated, s_hurt, 119.9));
        Assert.Equal(HealingRefusal.None, HealingRules.CanUse(integrated, s_hurt, 120));
        Assert.Equal(HealingRefusal.None, HealingRules.CanUse(integrated with { InfiniteUses = false }, s_hurt, 0));
    }

    [Fact]
    public void DownedRaidersCanOnlyBeRevived()
    {
        RaiderVitals downed = s_hurt with { IsDowned = true };

        Assert.Equal(HealingRefusal.Downed, HealingRules.CanUse(s_bandage, downed, double.PositiveInfinity));
        Assert.Equal(HealingRefusal.Downed, HealingRules.CanUse(s_recharger, downed, double.PositiveInfinity));
        Assert.Equal(HealingRefusal.NotDowned, HealingRules.CanUse(Item(HealingEffectKind.Revive, 50), s_hurt, double.PositiveInfinity));
    }

    [Fact]
    public void FullHealthIsRefused()
    {
        Assert.Equal(HealingRefusal.AtMax, HealingRules.CanUse(s_bandage, s_hurt with { Health = 100 }, double.PositiveInfinity));
    }

    [Fact]
    public void AnItemThatRestoresStaminaIsRefusedByStaminaAloneAndWhileDowned()
    {
        HealingItemDefinition shot = Item(HealingEffectKind.Stamina, 150, stopWhenAtMax: false) with { BlockUseWhileStaminaRechargeBlocked = true };
        HealingItemDefinition stops = shot with { StopWhenAtMax = true };
        RaiderVitals full = s_hurt with { Health = 100, Stamina = 100, MaxStamina = 100 };

        Assert.Equal(HealingRefusal.None, HealingRules.CanUse(shot, full, double.PositiveInfinity));
        Assert.Equal(HealingRefusal.AtMax, HealingRules.CanUse(stops, full, double.PositiveInfinity));
        Assert.Equal(HealingRefusal.None, HealingRules.CanUse(stops, full with { Stamina = 99 }, double.PositiveInfinity));
        Assert.Equal(HealingRefusal.None, HealingRules.CanUse(stops, full with { MaxStamina = null }, double.PositiveInfinity));
        Assert.Equal(HealingRefusal.StaminaRechargeBlocked, HealingRules.CanUse(shot, full with { Stamina = 0, StaminaRechargeBlocked = true }, double.PositiveInfinity));
        Assert.Equal(HealingRefusal.None, HealingRules.CanUse(shot with { BlockUseWhileStaminaRechargeBlocked = false }, full with { StaminaRechargeBlocked = true },
            double.PositiveInfinity));
        Assert.Equal(HealingRefusal.Downed, HealingRules.CanUse(shot, full with { IsDowned = true }, double.PositiveInfinity));
    }

    [Fact]
    public void RunningHealOverTimeIsRefusedWhenTheItemWaitsForIt()
    {
        HealingItemDefinition blocking = s_bandage with { BlockUseWhenBeingHealedOverTime = true };

        Assert.Equal(HealingRefusal.HealingOverTime, HealingRules.CanUse(blocking, s_hurt with { HealOverTimeRunning = true }, double.PositiveInfinity));
    }

    [Fact]
    public void ShieldItemsNeedARepairableShield()
    {
        HealingItemDefinition instant = Item(HealingEffectKind.Shield, 40);
        RaiderVitals repairing = s_hurt with { ShieldRepairRunning = true };

        Assert.Equal(HealingRefusal.ShieldRepairRunning, HealingRules.CanUse(s_recharger, repairing, double.PositiveInfinity));
        Assert.Equal(HealingRefusal.None, HealingRules.CanUse(instant, repairing, double.PositiveInfinity));
        Assert.Equal(HealingRefusal.NoShield, HealingRules.CanUse(instant, s_hurt with { ShieldHealth = 0, ShieldMax = 0 }, double.PositiveInfinity));
        Assert.Equal(HealingRefusal.ShieldFull, HealingRules.CanUse(instant, s_hurt with { ShieldHealth = 80 }, double.PositiveInfinity));
    }

    [Fact]
    public void OverTimeStartsRejectOtherItems()
    {
        Assert.Throws<ArgumentException>(() => HealingRules.StartHealOverTime(Item(HealingEffectKind.Health, 20), 0));
        Assert.Throws<ArgumentException>(() => HealingRules.StartShieldRepair(Item(HealingEffectKind.Shield, 40), 0));
    }

    /// <summary>Applies a heal over time frame by frame as a raid tick would, stopping once health is full.</summary>
    private static (double Health, int Applied) RunHeal(HealOverTime heal, double health, double maxHealth, double[] frames)
    {
        int applied = heal.ExecutionsDueBy(0);
        health = HealingRules.Restore(health, applied * heal.PerExecution, maxHealth);
        double elapsed = 0;
        foreach (double frame in frames)
        {
            if (applied == heal.Executions || HealingRules.IsFull(health, maxHealth))
            {
                break;
            }

            elapsed += frame;
            int due = heal.ExecutionsDueBy(elapsed);
            health = HealingRules.Restore(health, (due - applied) * heal.PerExecution, maxHealth);
            applied = due;
        }

        return (health, applied);
    }

    /// <summary>Applies a shield repair frame by frame as a raid tick would, stopping once the shield is full.</summary>
    private static double RunRepair(ShieldRepair repair, double shield, double shieldMax, double[] frames)
    {
        int applied = 0;
        double elapsed = 0;
        foreach (double frame in frames)
        {
            if (applied == repair.Steps || HealingRules.IsFull(shield, shieldMax))
            {
                break;
            }

            elapsed += frame;
            int due = repair.StepsDueBy(elapsed);
            shield = HealingRules.Restore(shield, repair.AmountAfter(due) - repair.AmountAfter(applied), shieldMax);
            applied = due;
        }

        return shield;
    }

    /// <summary>The one place tests build healing items; parameters the tests do not vary keep neutral values.</summary>
    private static HealingItemDefinition Item(
        HealingEffectKind kind,
        double amount,
        bool overTime = false,
        double duration = 0,
        ArmorOverTimeConfig? repair = null,
        double cooldown = 0,
        bool infiniteUses = false,
        bool stopWhenAtMax = true)
    {
        return new HealingItemDefinition(
            $"Test_{kind}",
            $"/Game/Test/{kind}.{kind}_C",
            kind,
            amount,
            overTime,
            duration,
            repair,
            3,
            300,
            cooldown,
            infiniteUses,
            !infiniteUses,
            stopWhenAtMax,
            false,
            false,
            false,
            false,
            null,
            null,
            HealingItemDefaults.FinishUseEffectSource);
    }
}
