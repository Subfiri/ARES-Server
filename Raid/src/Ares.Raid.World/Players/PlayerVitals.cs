using Ares.Common.Game.Players;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Movement;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Players;

/// <summary>A Raider's vitals before skills and effects change them.</summary>
/// <param name="MaxHealth">Health of an unhurt character (<c>MaxHealth</c>).</param>
/// <param name="DbnoMaxHealth">Health of a character just downed (<c>DBNOMaxHealth</c>).</param>
public sealed record PlayerBaseVitals(double MaxHealth, double DbnoMaxHealth);

/// <summary>The equipped shield as the character's health component shows it.</summary>
/// <param name="Health">Shield health left.</param>
/// <param name="MaxHealth">Shield health when full; 0 without a shield or for a broken one.</param>
/// <param name="MitigationPerPlate">Fraction of incoming damage the shield absorbs; 0 without a shield or for a broken one.</param>
public readonly record struct ShieldVitals(double Health, double MaxHealth, double MitigationPerPlate);

/// <summary>
/// A player's character health, shield and life state. The raid server owns them; the player's channels keep the
/// client's attribute sets and health component equal to them on their next service. The shield is the inventory's
/// equipped shield: equipping one shows its health (its item's <see cref="ContainerItem.ArmorValue"/>, full until drained;
/// a broken one has none), unequipping clears it. How the character goes down, bleeds out, dies and is revived is in
/// <c>PlayerVitals.Downed.cs</c>.
/// <para>
/// Not thread-safe: the raid's game loop owns it. Damage from ARCs (their world advances while the players' channels are
/// serviced), from other players' bullets and from operator commands (run between packets) all arrive on that loop.
/// </para>
/// </summary>
public sealed partial class PlayerVitals
{
    private readonly PlayerDamageRules _rules;
    private readonly RaidInventory _inventory;

    /// <summary>Starts an unhurt character.</summary>
    /// <param name="baseVitals">The character's base vitals.</param>
    /// <param name="rules">The player damage rules.</param>
    /// <param name="inventory">The player's inventory, whose equipped shield the vitals show.</param>
    /// <param name="downed">The character's downed and death settings from the game data; without them it never goes down.</param>
    /// <param name="downedSettings">The downed rules the game files do not hold; the official ones by default.</param>
    /// <param name="clock">The raid's world time in seconds, which damage and crawling are timed by; without it they happen at the latest time given to <see cref="Advance"/>.</param>
    /// <param name="downedModifiers">What the character's skills change while it is downed; nothing by default.</param>
    /// <exception cref="ArgumentOutOfRangeException">A base value is not a positive finite number.</exception>
    public PlayerVitals(PlayerBaseVitals baseVitals, PlayerDamageRules rules, RaidInventory inventory, PlayerDownedDefinition? downed = null,
        PlayerDownedSettings? downedSettings = null, Func<double>? clock = null, DownedModifiers? downedModifiers = null)
    {
        ArgumentNullException.ThrowIfNull(baseVitals);
        _rules = rules ?? throw new ArgumentNullException(nameof(rules));
        _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
        _downedData = downed;
        _downedSettings = downedSettings ?? PlayerDownedSettings.Default;
        _clock = clock;
        _downedModifiers = downedModifiers ?? new DownedModifiers();
        MaxHealth = Positive(baseVitals.MaxHealth, nameof(baseVitals));
        DbnoMaxHealth = Positive(baseVitals.DbnoMaxHealth, nameof(baseVitals));
        Health = MaxHealth;
        DbnoHealth = DbnoMaxHealth;
    }

    /// <summary>Raised after a hit changed the character's health, its shield's health or its shield's durability.</summary>
    public event Action<PlayerDamageOutcome>? Damaged;

    /// <summary>The character's health.</summary>
    public double Health { get; private set; }

    /// <summary>The character's maximum health: the game data's, until skills and effects change it.</summary>
    public double MaxHealth { get; }

    /// <summary>The character's health while downed.</summary>
    public double DbnoHealth { get; private set; }

    /// <summary>The character's maximum health while downed.</summary>
    public double DbnoMaxHealth { get; }

    /// <summary>Whether the character has its maximum health.</summary>
    public bool IsFullHealth => Health >= MaxHealth;
    /// <summary>Whether a shield with positive durability is equipped.</summary>
    public bool HasShield => _inventory.ShieldType is not null;

    /// <summary>Whether a shield with positive durability is equipped and has its full shield health.</summary>
    public bool ShieldIsFull => HasShield && _inventory.ShieldHealth >= _inventory.ShieldMaxHealth;

    /// <summary>The equipped shield's health, capacity and mitigation; all 0 without a shield or for a broken one.</summary>
    public ShieldVitals Shield => new(_inventory.ShieldHealth, _inventory.ShieldMaxHealth, _inventory.ShieldMitigation);

    /// <summary>The equipped shield item, broken or not; null without one.</summary>
    public ContainerItem? ShieldItem => _inventory.Shield;

    /// <summary>The equipped shield's type while its durability is positive; otherwise null.</summary>
    public ShieldDefinition? ShieldType => _inventory.ShieldType;

    /// <summary>What a hit does to a character that takes no damage: nothing.</summary>
    /// <param name="hit">The hit.</param>
    /// <returns>The outcome, with the health and shield health as they are.</returns>
    public PlayerDamageOutcome Unhurt(PlayerHit hit)
    {
        ArgumentNullException.ThrowIfNull(hit);
        ArcDamageType dominant = hit.Damage.Count > 0 ? hit.Damage[0].Type : ArcDamageType.Blunt;
        double shield = _inventory.ShieldType is null ? 0 : _inventory.ShieldHealth;
        return new PlayerDamageOutcome(dominant, 0, 0, 0, Health, Health, false, shield, shield, 0);
    }

    /// <summary>
    /// Applies a hit (<see cref="PlayerDamageCalculator.Damage"/>) with the equipped shield's health, mitigation, coverage
    /// and durability loss: the character loses the health damage (down to the rules' health floor) and the shield the
    /// shield damage and, as fast as gear wears in this raid, durability. A hit that takes the last health
    /// of a character who is up downs them when damage is lethal (<see cref="PlayerDowning.Hit"/>); a downed character's
    /// health damage comes off their downed health and kills them at 0. A dead character takes no damage. Raises
    /// <see cref="Damaged"/> when anything changed.
    /// </summary>
    /// <param name="hit">The hit.</param>
    /// <param name="taken">Where the hit came from and landed, which the death animation of a downing or killing hit reads; null when unknown.</param>
    /// <param name="cause">What a downing or killing hit counts as.</param>
    /// <param name="attacker">The player who dealt the hit, credited with the death when it kills; null when no player did.</param>
    /// <returns>What the hit did.</returns>
    public PlayerDamageOutcome ApplyDamage(PlayerHit hit, DamageTaken? taken = null, PlayerDeathCause cause = PlayerDeathCause.Damage, long? attacker = null)
    {
        ArgumentNullException.ThrowIfNull(hit);
        double now = Now();
        Advance(now);
        PlayerShield shield = _inventory.ShieldType is { } type
            ? new PlayerShield(_inventory.ShieldHealth, type.MaxArmorHealth, type.DamageMitigationPerPlate, PlayerShield.CoverageOf(type.ArmorZones),
                type.DurabilityLossFromArmorDamage)
            : PlayerShield.None;
        if (Status == PlayerStateStatus.Dead)
        {
            return Unhurt(hit);
        }

        PlayerHit dealt = IsDbno && !_downedModifiers.DamageMultiplier.Equals(1)
            ? hit with { Damage = [.. hit.Damage.Select(part => part with { Amount = part.Amount * _downedModifiers.DamageMultiplier })] }
            : hit;
        PlayerDamageOutcome outcome = PlayerDamageCalculator.Damage(_rules, dealt, shield, Health);
        bool changed = !outcome.CurrentHealth.Equals(Health);
        Health = outcome.CurrentHealth;
        if (outcome.ShieldDamage > 0)
        {
            changed |= _inventory.SetShieldHealth(outcome.CurrentShieldHealth);
        }

        if (outcome.DurabilityLost > 0 && _inventory.Shield is { } struck)
        {
            // A shield whose durability runs out breaks with whatever health it had left.
            changed |= _inventory.WearShield(outcome.DurabilityLost);
            outcome = outcome with
            {
                CurrentShieldHealth = _inventory.ShieldHealth,
                ShieldHealthForfeited = outcome.CurrentShieldHealth - _inventory.ShieldHealth,
                DurabilityLost = struck.Durability - (_inventory.Shield?.Durability ?? 0),
            };
        }

        if (outcome.RawDamage > 0 && taken is not null)
        {
            LatestDamage = taken;
        }

        changed |= Hit(outcome, now, cause, attacker);
        if (changed)
        {
            Damaged?.Invoke(outcome);
        }

        return outcome;
    }

    /// <summary>Heals the character, up to <see cref="MaxHealth"/>; a downed or dead character is not healed.</summary>
    /// <param name="amount">Health to give.</param>
    /// <returns>The health given: <paramref name="amount"/>, less what would pass the maximum.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The amount is negative or not a finite number.</exception>
    public double Heal(double amount)
    {
        if (!double.IsFinite(amount) || amount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), amount, "The healing must be a finite, non-negative number.");
        }

        if (Status != PlayerStateStatus.Alive)
        {
            return 0;
        }

        double before = Health;
        Health = Math.Min(MaxHealth, Health + amount);
        return Health - before;
    }

    /// <summary>Sets the character's health, limited to between 0 and <see cref="MaxHealth"/>.</summary>
    /// <param name="health">The new health.</param>
    /// <exception cref="ArgumentOutOfRangeException">The health is not a finite number.</exception>
    public void SetHealth(double health) => Health = Math.Clamp(Finite(health, nameof(health)), 0, MaxHealth);

    /// <summary>Sets the character's health while downed, limited to between 0 and <see cref="DbnoMaxHealth"/>.</summary>
    /// <param name="health">The new health.</param>
    /// <exception cref="ArgumentOutOfRangeException">The health is not a finite number.</exception>
    public void SetDbnoHealth(double health) => DbnoHealth = Math.Clamp(Finite(health, nameof(health)), 0, DbnoMaxHealth);

    /// <summary>Sets the equipped shield's health, limited to between 0 and its full health.</summary>
    /// <param name="health">The new shield health.</param>
    /// <returns>False when no shield with positive durability is equipped.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The health is not a finite number.</exception>
    public bool SetShieldHealth(double health) => _inventory.SetShieldHealth(health);

    /// <summary>
    /// Wears the equipped shield: lowers its durability by a fraction of its maximum durability, down to 0, where it
    /// breaks and has no shield health left. The worn shield is what the player carries home.
    /// </summary>
    /// <param name="fraction">Durability lost, as a fraction of maximum durability.</param>
    /// <returns>Whether the durability changed.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The amount is negative or not a finite number.</exception>
    public bool WearShield(double fraction) => _inventory.WearShield(fraction);

    private static double Finite(double value, string name) =>
        double.IsFinite(value) ? value : throw new ArgumentOutOfRangeException(name, value, "The value must be a finite number.");

    private static double Positive(double value, string name) =>
        double.IsFinite(value) && value > 0 ? value : throw new ArgumentOutOfRangeException(name, value, "The value must be a positive finite number.");
}
