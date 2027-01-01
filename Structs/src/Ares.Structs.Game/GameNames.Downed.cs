namespace Ares.Structs.Game;

/// <summary>The game names of a raider going down and dying.</summary>
public static partial class GameNames
{
    /// <summary>
    /// Gameplay effect classes of a raider going down and dying, by class name. The Blueprint effects come from the
    /// character class's settings in the game data, which names them by class path ending in these names.
    /// </summary>
    public static class DownedEffects
    {
        /// <summary>The bleed that drains a downed raider's downed health.</summary>
        public const string Bleed = "GE_DBNOBleed_C";

        /// <summary>The extra bleed while a downed raider crawls.</summary>
        public const string MovementBleed = "GE_DBNOBleed_Movement_C";

        /// <summary>The status of a downed raider, which blocks their abilities.</summary>
        public const string Status = "GE_DBNOStatus_C";

        /// <summary>The bleed pause the character applies.</summary>
        public const string BleedBlock = "GE_DBNOBleedBlock_C";

        /// <summary>The script effect of a dead raider (<c>UDeadGameplayEffect</c>), by script path.</summary>
        public const string Dead = "/Script/Angelscript.DeadGameplayEffect";

        /// <summary>
        /// The script effect that pauses a downed raider's bleed for a duration its applier sets
        /// (<c>UStabilizedGameplayEffect</c>), by script path.
        /// </summary>
        public const string Stabilized = "/Script/Angelscript.StabilizedGameplayEffect";

        /// <summary>
        /// The script effect of a raider who cannot move (<c>UImmobilizedGameplayEffect</c>), by script path: a downed one
        /// has it while a knockout or a defibrillator is used on them.
        /// </summary>
        public const string Immobilized = "/Script/Angelscript.ImmobilizedGameplayEffect";

        /// <summary>
        /// The script effect of a raider who was revived and gets up (<c>UCharacterDeathReviveEffect</c>), by script path. Its
        /// applier sets its duration.
        /// </summary>
        public const string Revived = "/Script/Angelscript.CharacterDeathReviveEffect";
    }

    /// <summary>Actor classes spawned when a raider goes down, by class name.</summary>
    public static class DownedActors
    {
        /// <summary>The flare launcher a downed raider fires.</summary>
        public const string FlareLauncher = "BP_DBNO_FlareLauncher_C";

        /// <summary>The flare the launcher fires.</summary>
        public const string Flare = "BP_DBNO_FlareActor_C";
    }

    /// <summary>Items of the death rules, by technical name.</summary>
    public static class DeathItems
    {
        /// <summary>What a broken augment becomes when its owner dies.</summary>
        public const string RuinedAugment = "DA_Item_Salvage_RuinedAugment";
    }

    /// <summary>Gameplay tags of a raider going down and dying, by tag name.</summary>
    public static class DownedTags
    {
        /// <summary>A downed raider has it (granted by the downed status effect).</summary>
        public const string DbnoStatus = "GameplayEffect.DBNOStatus";

        /// <summary>A dead raider has it (granted by the dead effect).</summary>
        public const string DeadStatus = "GameplayEffect.DeadStatus";

        /// <summary>The bleed effects have it.</summary>
        public const string DbnoBleed = "GameplayEffect.DBNOBleed";

        /// <summary>While a raider has it, their bleed effects are inhibited: no bleed ticks.</summary>
        public const string DbnoBleedBlock = "GameplayEffect.DBNOBleed.Block";

        /// <summary>A crawling downed raider has it (granted by the movement bleed).</summary>
        public const string MovementIncreasedDbnoBleedout = "GameplayEffect.MovementIncreasedDBNOBleedout";

        /// <summary>A stabilized downed raider has it.</summary>
        public const string Stabilized = "Status.Stabilized";

        /// <summary>A raider who cannot move has it.</summary>
        public const string Immobilized = "Status.Immobilized";

        /// <summary>A raider whose controller does not turn the character has it.</summary>
        public const string DisableControllerRotation = "Player.DisableControllerRotation";

        /// <summary>A character that does not steer its animation has it.</summary>
        public const string NoSteering = "Animation.Steering.NoSteering";

        /// <summary>A heal over time has it; going down removes such effects.</summary>
        public const string HealingOverTime = "GameplayEffect.HealingOverTime";

        /// <summary>The tags the dead effect grants (<c>UDeadGameplayEffect</c>), in the order it adds them.</summary>
        public static IReadOnlyList<string> DeadEffectGrantedTags { get; } = [Immobilized, DeadStatus, DisableControllerRotation, NoSteering];

        /// <summary>The tags the stabilized effect grants (<c>UStabilizedGameplayEffect</c>), in the order it adds them.</summary>
        public static IReadOnlyList<string> StabilizedEffectGrantedTags { get; } = [DbnoBleedBlock, Stabilized];

        /// <summary>The tags the effect of a revived raider grants (<c>UCharacterDeathReviveEffect</c>), in the order it adds them.</summary>
        public static IReadOnlyList<string> RevivedEffectGrantedTags { get; } =
            [Immobilized, "Ability.Block.FirePrimary", "Ability.Block.FireSecondary", CarriedLoadEffects.JumpBlock, "Ability.Death.Revive"];

        /// <summary>The music event a defeated player's client plays as their end of round starts.</summary>
        public const string SessionDefeatMusic = "MusicEvents.SessionDefeat";
    }
}
