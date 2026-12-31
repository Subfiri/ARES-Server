namespace Ares.Structs.Game;

/// <summary>The game names of a raider in a cloud of gas.</summary>
public static partial class GameNames
{
    /// <summary>What a raider in a cloud of gas has, by class path.</summary>
    public static class GassedEffects
    {
        /// <summary>The gameplay effect of the gas that takes stamina.</summary>
        public const string StaminaDrain = "/Game/Pioneer/Core/Gameplay/StatusEffects/GE_StaminaDotGrenade.GE_StaminaDotGrenade_C";
    }

    /// <summary>Gameplay tags of a raider in a cloud of gas, by tag name.</summary>
    public static class GassedTags
    {
        /// <summary>The tags the gas that takes stamina grants, in the order the effect stores them.</summary>
        public static IReadOnlyList<string> StaminaDrainGranted { get; } = ["Status.StaminaDrain", "Ability.Block.Sprint", "Status.Gassed"];
    }

    /// <summary>The clouds of gas, by class path.</summary>
    public static class GasClouds
    {
        /// <summary>The cloud a Gas Mine leaves.</summary>
        public const string GasMine = "/Game/Pioneer/Items/Deployables/JumpMine_StaminaDoT/BP_WItem_Spread_JumpMine_StaminaDoT.BP_WItem_Spread_JumpMine_StaminaDoT_C";

        /// <summary>The small smoke cloud Emergency Smoke drops when a shield breaks.</summary>
        public const string EmergencySmoke = "/Game/Pioneer/Items/Throwable/SmokeGrenade_Small/BP_WItem_Throwable_SmokeGrenade_Small.BP_WItem_Throwable_SmokeGrenade_Small_C";

        /// <summary>The Gas Grenade, which is its own cloud.</summary>
        public const string GasGrenade = "/Game/Pioneer/Items/Throwable/StaminaDoTGrenade/BP_WItem_Throwable_StaminaDoTGrenade.BP_WItem_Throwable_StaminaDoTGrenade_C";

        /// <summary>The Smoke Grenade, which is its own cloud.</summary>
        public const string SmokeGrenade = "/Game/Pioneer/Items/Throwable/SmokeGrenade/BP_WItem_SmokeGrenade_NEW.BP_WItem_SmokeGrenade_NEW_C";

        /// <summary>The Li'l Smoke Grenade, which is its own cloud.</summary>
        public const string SmallSmokeGrenade = "/Game/Pioneer/Items/Throwable/SmokeGrenade_Small/BP_WItem_Throwable_SmokeGrenade_Small.BP_WItem_Throwable_SmokeGrenade_Small_C";

        /// <summary>The fire spread left by an Incendiary Grenade (<c>AreaSpreadRadius</c> = 750 cm, <c>ApplyGameplayEffectTickRate</c> = 0.5 s, <c>WithDelay</c> = 10 s).</summary>
        public const string IncendiaryGrenade = "/Game/Pioneer/Items/Throwable/DoTGrenade/BP_WItem_IncendiaryGrenade.BP_WItem_IncendiaryGrenade_C";
    }
}
