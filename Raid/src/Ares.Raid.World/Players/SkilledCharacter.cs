using Ares.Common.Game;
using Ares.Common.GameData;
using Ares.Raid.World.Movement;
using Ares.Structs.Game;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Replication;

namespace Ares.Raid.World.Players;

/// <summary>What a player's skills make of their character, for the systems that run it. A skill the player does not have leaves its value at the default.</summary>
public static class SkilledCharacter
{
    /// <summary>The character's stamina.</summary>
    /// <param name="skills">The player's skills.</param>
    /// <returns>The profile, without the load the character carries.</returns>
    public static StaminaProfile Stamina(CharacterSkills skills)
    {
        ArgumentNullException.ThrowIfNull(skills);
        StaminaProfile unskilled = StaminaProfile.Default;
        return unskilled with
        {
            Maximum = skills.Has(GameNames.SkillTags.IncreasedMaxStamina) ? (float)StaminaParameters.IncreasedMaximumStamina : unskilled.Maximum,
            RechargeWeightBuffer = (float)skills.Attribute(PropertyNames.StaminaRechargeWeightBuffer, unskilled.RechargeWeightBuffer),
            CrouchedRechargeMultiplier = skills.Value(GameNames.SkillTags.CrouchedStaminaRegenMultiplier) ?? unskilled.CrouchedRechargeMultiplier,
            TraversalCostMultiplier = skills.Value(GameNames.SkillTags.TraversalStaminaCost) ?? unskilled.TraversalCostMultiplier,
            DodgeRollCostMultiplier = skills.Value(GameNames.SkillTags.DodgeRollStaminaCost) ?? unskilled.DodgeRollCostMultiplier,
            MeleeCostMultiplier = skills.Value(GameNames.SkillTags.MeleeStaminaCost) ?? unskilled.MeleeCostMultiplier,
            FreeVaults = skills.Has(GameNames.SkillTags.StaminaFreeVault),
            ExhaustedExitThreshold = skills.Value(GameNames.SkillTags.ExhaustedStateExitThreshold) ?? unskilled.ExhaustedExitThreshold,
            ExhaustedVaultsDisabled = skills.Has(GameNames.SkillTags.DisableExhaustedVault),
            RunsOnFumes = skills.Has(GameNames.SkillTags.RunOnFumes),
        };
    }

    /// <summary>The stamina recharge multiplier while a heal over time is running.</summary>
    /// <param name="skills">The player's skills.</param>
    /// <param name="healing">Whether a heal over time is currently active on the character.</param>
    /// <returns>The multiplier to apply to <see cref="StaminaProfile.RechargeMultiplier"/>.</returns>
    public static double StaminaRechargeMultiplier(CharacterSkills skills, bool healing)
    {
        ArgumentNullException.ThrowIfNull(skills);
        return healing && skills.Value(GameNames.SkillTags.HealingStaminaRegenMultiplier) is { } healingMultiplier
            ? healingMultiplier
            : 1;
    }

    /// <summary>How the character moves.</summary>
    /// <param name="skills">The player's skills.</param>
    /// <returns>The movement skills.</returns>
    public static MovementSkills Movement(CharacterSkills skills)
    {
        ArgumentNullException.ThrowIfNull(skills);
        MovementSkills none = MovementSkills.None;
        return none with
        {
            CrouchSpeedMultiplier = skills.Value(GameNames.SkillTags.CrouchMovementSpeed) ?? none.CrouchSpeedMultiplier,
            EncumberedSprinting = skills.Has(GameNames.SkillTags.EncumberedSprinting),
            EncumberedMoveSpeedMultiplier = skills.Value(GameNames.SkillTags.EncumberedMoveSpeed) ?? none.EncumberedMoveSpeedMultiplier,
            SprintBurstSeconds = skills.Value(GameNames.SkillTags.SprintBoostDuration) ?? none.SprintBurstSeconds,
            ScrambleSeconds = skills.Value(GameNames.SkillTags.ScrambleDuration) ?? none.ScrambleSeconds,
            SlideFrictionMultiplier = skills.Value(GameNames.SkillTags.SlideFriction) ?? none.SlideFrictionMultiplier,
            ClimbSpeedMultiplier = skills.Value(GameNames.SkillTags.ClimbSpeed) ?? none.ClimbSpeedMultiplier,
            CrawlSpeedMultiplier = skills.Value(GameNames.SkillTags.DownedMovementSpeed) ?? none.CrawlSpeedMultiplier,
            QuickRoll = skills.Has(GameNames.SkillTags.NinjaRoll),
            RecoveryRollHeightAddend = skills.Value(GameNames.SkillTags.RecoveryRollHeight) ?? none.RecoveryRollHeightAddend,
            FastLandingRecovery = skills.Has(GameNames.SkillTags.FallRecoveryDuration),
            KeepsFlow = skills.Has(GameNames.SkillTags.FlowState),
            VaultSpring = skills.Has(GameNames.SkillTags.VaultSpring),
            WallRun = skills.Has(GameNames.SkillTags.WallRun),
            BullRush = skills.Has(GameNames.SkillTags.BullRush),
            WallLeapSpeedMultiplier = skills.Value(GameNames.SkillTags.WallLeapSpeed) ?? none.WallLeapSpeedMultiplier,
        };
    }

    /// <summary>
    /// The share of its shield's slowdown the character feels. The game data holds no value for the skill, so it is a setting.
    /// </summary>
    /// <param name="skills">The player's skills.</param>
    /// <param name="settings">The raid's settings.</param>
    /// <returns>The share, from 0 to 1.</returns>
    public static double ShieldSlowdownShare(CharacterSkills skills, RaidSettings settings)
    {
        ArgumentNullException.ThrowIfNull(skills);
        ArgumentNullException.ThrowIfNull(settings);
        return skills.Has(GameNames.SkillTags.ArmorSpeedCompensation) ? settings.ShieldSkillSlowdownPercent / 100.0 : 1;
    }

    /// <summary>What falls do to the character.</summary>
    /// <param name="skills">The player's skills.</param>
    /// <returns>The fall damage modifiers.</returns>
    public static FallDamageModifiers Falls(CharacterSkills skills)
    {
        ArgumentNullException.ThrowIfNull(skills);
        FallDamageModifiers none = FallDamageModifiers.None;
        return none with { DamageMultiplier = skills.Value(GameNames.SkillTags.FallDamage) ?? none.DamageMultiplier };
    }

    /// <summary>What falls do to the character, including active armor modifier and crash pad landing state.</summary>
    /// <param name="skills">The player's skills.</param>
    /// <param name="armorModifier">Whether the character has the fall-damage armor modifier effect.</param>
    /// <param name="crashPad">Whether the character lands on a crash pad.</param>
    /// <returns>The fall damage modifiers.</returns>
    public static FallDamageModifiers Falls(CharacterSkills skills, bool armorModifier, bool crashPad) =>
        Falls(skills) with { ArmorModifier = armorModifier, CrashPad = crashPad };

    /// <summary>How the character searches containers.</summary>
    /// <param name="skills">The player's skills.</param>
    /// <returns>The search modifiers.</returns>
    public static LootRevealModifiers Searches(CharacterSkills skills)
    {
        ArgumentNullException.ThrowIfNull(skills);
        LootRevealModifiers none = new();
        return new LootRevealModifiers(
            skills.Value(GameNames.SkillTags.LootRevealDuration) ?? none.DurationMultiplier,
            skills.Value(GameNames.SkillTags.DoubleLootReveal) ?? none.DoubleRevealChance,
            skills.Value(GameNames.SkillTags.LootingNoise) ?? none.Volume);
    }

    /// <summary>How long the character holds a breach (an interaction that needs the raider tool).</summary>
    /// <param name="skills">The player's skills.</param>
    /// <param name="holdSeconds">The interaction's own hold.</param>
    /// <returns>The hold in seconds.</returns>
    public static double BreachSeconds(CharacterSkills skills, double holdSeconds)
    {
        ArgumentNullException.ThrowIfNull(skills);
        return holdSeconds * (skills.Value(GameNames.SkillTags.BreachDuration) ?? 1);
    }

    /// <summary>
    /// Whether the character has the skill a container needs, as the client checks it: any skill with the same effect counts. It
    /// needs the skill for every search, also after another raider breached the container.
    /// </summary>
    /// <param name="skills">The player's skills.</param>
    /// <param name="catalog">The game's skills.</param>
    /// <param name="requiredSkill">Asset name of the skill, or null when the container needs none.</param>
    /// <returns>True when the character may use the container.</returns>
    public static bool MaySearch(CharacterSkills skills, CharacterSkillCatalog catalog, string? requiredSkill)
    {
        ArgumentNullException.ThrowIfNull(skills);
        ArgumentNullException.ThrowIfNull(catalog);
        return requiredSkill is null || catalog.Find(requiredSkill)?.Effect.GrantedTags.Any(skills.Has) == true;
    }

    /// <summary>What the character's melee attacks do to an ARC.</summary>
    /// <param name="skills">The player's skills.</param>
    /// <param name="damage">The attack's damage.</param>
    /// <param name="flying">Whether the ARC counts as a flying one.</param>
    /// <returns>The damage, before the ARC's resistance.</returns>
    public static double MeleeDamage(CharacterSkills skills, double damage, bool flying)
    {
        ArgumentNullException.ThrowIfNull(skills);
        return flying ? damage * (skills.Value(GameNames.SkillTags.MeleeDamageToDrones) ?? 1) : damage;
    }

    /// <summary>What the character takes and loses while it is downed.</summary>
    /// <param name="skills">The player's skills.</param>
    /// <returns>The downed modifiers.</returns>
    public static DownedModifiers Downed(CharacterSkills skills)
    {
        ArgumentNullException.ThrowIfNull(skills);
        DownedModifiers none = new();
        return new DownedModifiers(
            skills.Value(GameNames.SkillTags.DownedDamage) ?? none.DamageMultiplier,
            skills.Attribute(PropertyNames.DbnoBleedRateHealthPerSecond, none.BleedRate));
    }
}
