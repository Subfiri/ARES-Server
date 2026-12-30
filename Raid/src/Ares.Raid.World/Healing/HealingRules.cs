using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Healing;

/// <summary>
/// Decides whether a healing item can be used on a raider and works out what it restores, without keeping any state:
/// callers pass the raider's vitals and apply the results. Health and shield charge are restored up to their maximum.
/// </summary>
public static class HealingRules
{
    /// <summary>Seconds between two heals of a heal over time.</summary>
    public const double HealOverTimePeriod = HealingItemDefaults.HealOverTimePeriod;

    /// <summary>How close a value must be to its maximum to count as full.</summary>
    private const double FullTolerance = 1e-8;

    /// <summary>Slack on a step boundary, so elapsed time summed from many frames still reaches it.</summary>
    private const double StepTolerance = 1e-9;

    /// <summary>
    /// Why <paramref name="item"/> cannot be used on a raider with <paramref name="vitals"/>, or
    /// <see cref="HealingRefusal.None"/> when it can. <paramref name="secondsSinceLastUse"/> is the time since this item's
    /// last completed use (<see cref="double.PositiveInfinity"/> when it has none); it matters only for items with
    /// infinite uses and a cooldown.
    /// </summary>
    public static HealingRefusal CanUse(HealingItemDefinition item, RaiderVitals vitals, double secondsSinceLastUse)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item is { InfiniteUses: true, Cooldown: > 0 } && secondsSinceLastUse < item.Cooldown)
        {
            return HealingRefusal.OnCooldown;
        }

        if (item.Kind == HealingEffectKind.Revive)
        {
            return vitals.IsDowned ? HealingRefusal.None : HealingRefusal.NotDowned;
        }

        if (vitals.IsDowned)
        {
            return HealingRefusal.Downed;
        }

        return item.Kind switch
        {
            HealingEffectKind.Shield => CanRepairShield(item, vitals),
            HealingEffectKind.Stamina => CanRestoreStamina(item, vitals),
            _ => CanHeal(item, vitals),
        };
    }

    private static HealingRefusal CanRepairShield(HealingItemDefinition item, RaiderVitals vitals) =>
        item.OverTime && vitals.ShieldRepairRunning ? HealingRefusal.ShieldRepairRunning
        : !vitals.HasShield ? HealingRefusal.NoShield
        : IsFull(vitals.ShieldHealth, vitals.ShieldMax) ? HealingRefusal.ShieldFull
        : HealingRefusal.None;

    private static HealingRefusal CanRestoreStamina(HealingItemDefinition item, RaiderVitals vitals) =>
        item.BlockUseWhileStaminaRechargeBlocked && vitals.StaminaRechargeBlocked ? HealingRefusal.StaminaRechargeBlocked
        : item.StopWhenAtMax && vitals.MaxStamina is { } most && IsFull(vitals.Stamina, most) ? HealingRefusal.AtMax
        : HealingRefusal.None;

    private static HealingRefusal CanHeal(HealingItemDefinition item, RaiderVitals vitals) =>
        item.StopWhenAtMax && IsFull(vitals.Health, vitals.MaxHealth) ? HealingRefusal.AtMax
        : item.BlockUseWhenBeingHealedOverTime && vitals.HealOverTimeRunning ? HealingRefusal.HealingOverTime
        : HealingRefusal.None;

    /// <summary>Whether <paramref name="value"/> has reached <paramref name="max"/>.</summary>
    public static bool IsFull(double value, double max)
    {
        return value >= max - FullTolerance;
    }

    /// <summary><paramref name="value"/> raised by <paramref name="amount"/>, at most <paramref name="max"/>.</summary>
    public static double Restore(double value, double amount, double max)
    {
        if (!double.IsFinite(amount) || amount <= 0)
        {
            return value;
        }

        return Math.Max(value, Math.Min(max, value + amount));
    }

    /// <summary>
    /// The heal over time a health item with <c>bOverTime</c> starts on a raider with <paramref name="health"/>: its
    /// <c>Duration</c> rounded to whole periods, one heal more for the application, the <c>Healing</c> split evenly.
    /// </summary>
    public static HealOverTime StartHealOverTime(HealingItemDefinition item, double health)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Kind != HealingEffectKind.Health || !item.OverTime)
        {
            throw new ArgumentException($"{item.TechnicalName} does not heal over time.", nameof(item));
        }

        int periods = (int)Math.Floor((item.Duration / HealOverTimePeriod) + 0.5);
        int executions = Math.Max(periods, 0) + 1;
        return new HealOverTime(executions, item.Amount / executions, health + item.Amount);
    }

    /// <summary>
    /// The shield repair a shield item with <c>bRepairOverTime</c> starts on a shield at <paramref name="shieldHealth"/>: its
    /// <c>ArmorToRepair</c> in steps of its <c>RepairOverTimeConfig</c>, shown heading for the start charge plus that amount
    /// (not capped at the shield's maximum; the repair ends once the shield is full).
    /// </summary>
    public static ShieldRepair StartShieldRepair(HealingItemDefinition item, double shieldHealth)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Kind != HealingEffectKind.Shield || !item.OverTime || item.RepairOverTime is null)
        {
            throw new ArgumentException($"{item.TechnicalName} does not repair shields over time.", nameof(item));
        }

        ArmorOverTimeConfig config = item.RepairOverTime;
        return new ShieldRepair(
            item.Amount,
            config.ArmorPerSecond * config.ReceivePeriod,
            config.ReceivePeriod,
            config.InitialExtraDelay,
            shieldHealth + item.Amount);
    }

    /// <summary>
    /// The charge-up a newly equipped shield (<see cref="ShieldDefinition.EquipChargeUp"/>) starts when its charge is below
    /// <see cref="ShieldDefinition.MaxArmorHealth"/>: restores the missing charge in steps of
    /// <c>ArmorPerSecond × ReceivePeriod</c> every <c>ReceivePeriod</c> seconds after <c>InitialExtraDelay</c>.
    /// </summary>
    public static ShieldRepair StartShieldChargeUp(ShieldDefinition shield, double shieldHealth)
    {
        ArgumentNullException.ThrowIfNull(shield);
        double missing = Math.Max(0, shield.MaxArmorHealth - shieldHealth);
        ShieldChargeUp config = shield.EquipChargeUp;
        return new ShieldRepair(
            missing,
            config.ArmorPerSecond * config.ReceivePeriod,
            config.ReceivePeriod,
            config.InitialExtraDelay,
            shield.MaxArmorHealth);
    }

    /// <summary>
    /// Health of a downed raider at <paramref name="health"/> once a revive item's use completes: raised by
    /// <c>ReviveWithHealth</c> when below it, unchanged otherwise.
    /// </summary>
    public static double HealthAfterRevive(HealingItemDefinition item, double health, double maxHealth)
    {
        ArgumentNullException.ThrowIfNull(item);
        return health < item.Amount ? Restore(health, item.Amount, maxHealth) : health;
    }

    /// <summary>
    /// How many of <paramref name="count"/> steps are due by <paramref name="elapsedSeconds"/> when the first falls at
    /// <paramref name="firstAt"/> and the rest follow every <paramref name="period"/> seconds.
    /// </summary>
    internal static int StepsDueBy(double elapsedSeconds, double firstAt, double period, int count)
    {
        if (count <= 0 || !double.IsFinite(elapsedSeconds) || elapsedSeconds < firstAt - StepTolerance)
        {
            return 0;
        }

        if (period <= 0)
        {
            return count;
        }

        double due = Math.Floor(((elapsedSeconds - firstAt) / period) + StepTolerance) + 1;
        return (int)Math.Min(count, due);
    }
}
