using Ares.Common.GameData;
using Ares.Structs.Game;
using Ares.Structs.Game.Skills;

namespace Ares.Raid.World.Players;

/// <summary>
/// The character skills Raid acts on. The client predicts its character with every skill the raid shows it, and other
/// clients predict it too: with a skill Raid does not act on, they would move the character or take damage differently from
/// the server. So the other skills a player has do nothing in a raid and no client is shown them. A skill joins by its tag
/// in <see cref="Tags"/>, once Raid does all that the client does with it.
/// </summary>
public sealed class AppliedSkills
{
    private readonly HashSet<long> _assetIds = [];

    /// <summary>Finds the skills in the game data.</summary>
    /// <param name="catalog">The game's skills.</param>
    /// <param name="tags">A tag of each skill (see <see cref="TagsOf"/>).</param>
    /// <exception cref="GameDataException">The game has no skill with one of the tags.</exception>
    public AppliedSkills(CharacterSkillCatalog catalog, IEnumerable<string> tags)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(tags);
        ILookup<string, long> skills = catalog.Registry.Levelable.Concat(catalog.Registry.Switched)
            .SelectMany(skill => TagsOf(skill).Select(tag => (Tag: tag, skill.AssetId))).ToLookup(pair => pair.Tag, pair => pair.AssetId, StringComparer.Ordinal);
        foreach (string tag in tags)
        {
            if (!skills.Contains(tag))
            {
                throw new GameDataException($"The game data has no character skill with the tag {tag}. If the game renamed it, ARES needs an update.");
            }

            _assetIds.UnionWith(skills[tag]);
        }
    }

    /// <summary>A tag of each skill Raid acts on: the only place to add one.</summary>
    public static IReadOnlyList<string> Tags { get; } =
    [
        GameNames.SkillTags.CarryWeightIncrease,

        // Crafting, salvaging and repairs.
        GameNames.FieldWorkTags.UnlockCrafting,
        GameNames.FieldWorkTags.BonusRecipes,
        GameNames.FieldWorkTags.SuperCrafting,
        GameNames.FieldWorkTags.ExpertScavenging,
        GameNames.FieldWorkTags.FieldRepair,

        // Stamina.
        GameNames.SkillTags.IncreasedMaxStamina,
        GameNames.SkillTags.StaminaRegenWeightBuffer,
        GameNames.SkillTags.CrouchedStaminaRegenMultiplier,
        GameNames.SkillTags.HealingStaminaRegenMultiplier,
        GameNames.SkillTags.ExhaustedStateExitThreshold,
        GameNames.SkillTags.TraversalStaminaCost,
        GameNames.SkillTags.DodgeRollStaminaCost,
        GameNames.SkillTags.StaminaFreeVault,
        GameNames.SkillTags.DisableExhaustedVault,
        GameNames.SkillTags.RunOnFumes,

        // Movement and falls.
        GameNames.SkillTags.CrouchMovementSpeed,
        GameNames.SkillTags.ArmorSpeedCompensation,
        GameNames.SkillTags.EncumberedSprinting,
        GameNames.SkillTags.EncumberedMoveSpeed,
        GameNames.SkillTags.SprintBoostDuration,
        GameNames.SkillTags.ScrambleDuration,
        GameNames.SkillTags.SlideFriction,
        GameNames.SkillTags.ClimbSpeed,
        GameNames.SkillTags.DownedMovementSpeed,
        GameNames.SkillTags.NinjaRoll,
        GameNames.SkillTags.FallDamage,
        GameNames.SkillTags.RecoveryRollHeight,
        GameNames.SkillTags.FallRecoveryDuration,
        GameNames.SkillTags.FlowState,
        GameNames.SkillTags.VaultSpring,
        GameNames.SkillTags.WallLeapSpeed,
        GameNames.SkillTags.WallRun,
        GameNames.SkillTags.CarryableVaulting,
        GameNames.SkillTags.BullRush,

        // Searches and breaches. Clients play a breach as loud as the frames' skills say, and ARCs hear it as before.
        GameNames.SkillTags.LootRevealDuration,
        GameNames.SkillTags.DoubleLootReveal,
        GameNames.SkillTags.LootingNoise,
        GameNames.SkillTags.BreachDuration,
        GameNames.SkillTags.BreachVolume,
        GameNames.SkillTags.LevelTwoBreach,
        GameNames.SkillTags.BreachGeneratesResources,

        // Mines.
        GameNames.SkillTags.MineDisarm,

        // Downed characters, and the carried weight.
        GameNames.SkillTags.DownedDamage,
        GameNames.SkillTags.DownedBleedRate,
        GameNames.SkillTags.FullBodyTourniquet,
        GameNames.SkillTags.AutomaticTickDetach,
        GameNames.SkillTags.ReducedWeaponEncumbrance,
        GameNames.SkillTags.MobileRepair,

        // Hurt characters.
        GameNames.SkillTags.DamageStaminaBoost,
        GameNames.SkillTags.ArmorBreakAdrenalineShot,
        GameNames.SkillTags.EmergencySmoke,
        GameNames.SkillTags.RevivalTopUp,
        GameNames.SkillTags.HealthRegeneration,
        GameNames.SkillTags.HealthRegenerationBasic,
        GameNames.SkillTags.HealthRegenerationAdvanced,

        // Weapons and melee attacks.
        GameNames.SkillTags.Quickdraw,
        GameNames.SkillTags.MeleeDamageToDrones,
        GameNames.SkillTags.MeleeStaminaCost,
        GameNames.SkillTags.FirearmBash,
    ];

    /// <summary>Whether Raid acts on <paramref name="skill"/>.</summary>
    /// <param name="skill">The skill.</param>
    public bool Contains(CharacterSkillDefinition skill)
    {
        ArgumentNullException.ThrowIfNull(skill);
        return _assetIds.Contains(skill.AssetId);
    }

    /// <summary>The tags game code knows a skill by: the level tag of one with a value per level, else the tags its effect grants.</summary>
    /// <param name="skill">The skill.</param>
    internal static IReadOnlyList<string> TagsOf(CharacterSkillDefinition skill) => skill.LevelTag is { } levelTag ? [levelTag] : skill.Effect.GrantedTags;
}
