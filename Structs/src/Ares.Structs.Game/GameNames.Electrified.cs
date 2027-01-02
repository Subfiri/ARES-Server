namespace Ares.Structs.Game;

/// <summary>The game names of an electrified raider.</summary>
public static partial class GameNames
{
    /// <summary>Gameplay effect classes of a raider an electric shock stuns, by class path.</summary>
    public static class ElectrifiedEffects
    {
        /// <summary>The stun of a Hornet's stun bolt.</summary>
        public const string HornetStun = "/Game/Pioneer/Enemies/EliteDrone/Hornet/Capabilities/GE_EliteDrone_Stun.GE_EliteDrone_Stun_C";

        /// <summary>The stun of a Jolt Mine.</summary>
        public const string JoltMineStun = "/Game/Pioneer/Items/Deployables/JumpMine_Stun/GE_JoltMine_Stun_Players.GE_JoltMine_Stun_Players_C";

        /// <summary>The stun of a Showstopper.</summary>
        public const string ShowstopperStun = "/Game/Pioneer/Items/_GENERATED_/ExplosionThrowable/StunGrenade/GE_StunGrenade_Stun_Players.GE_StunGrenade_Stun_Players_C";

        /// <summary>The stun of a Surge Coil's shock.</summary>
        public const string SurgeCoilStun = "/Game/Pioneer/Items/Deployables/EmitterTrap_TeslaCoil_01/GE_Stun_Initial_EmitterTrap_TeslaCoil.GE_Stun_Initial_EmitterTrap_TeslaCoil_C";

        /// <summary>The slow a Surge Coil's stun applies with itself.</summary>
        public const string SurgeCoilSlow = "/Game/Pioneer/Items/Deployables/EmitterTrap_TeslaCoil_01/GE_ElectrifiedSlow_EmitterTrap_TeslaCoil.GE_ElectrifiedSlow_EmitterTrap_TeslaCoil_C";

        /// <summary>The immunity a Surge Coil's stun leaves.</summary>
        public const string SurgeCoilImmunity = "/Game/Pioneer/Items/Deployables/EmitterTrap_TeslaCoil_01/GE_ElectrifiedImmunity_EmitterTrap_TeslaCoil.GE_ElectrifiedImmunity_EmitterTrap_TeslaCoil_C";

        /// <summary>The weak stun of an ARC, which a Surge Coil applies.</summary>
        public const string WeakArcStun = "/Game/Pioneer/Enemies/Shared/Effects/StunHitGameplayEffects/GE_ArcStunHit_Low.GE_ArcStunHit_Low_C";

        /// <summary>The stun of a Queen's shockwave.</summary>
        public const string GiantStun = "/Game/Pioneer/Enemies/MintType/Shared/Capabilities/GE_MintType_Stun.GE_MintType_Stun_C";

        /// <summary>The stun of the lightning of a Turbine's trails.</summary>
        public const string TrailStun = "/Game/Pioneer/Enemies/Monolith/Monolith/Capabilities/ScatterAttack_Prototype/GE_Monolith_StunPlayer.GE_Monolith_StunPlayer_C";

        /// <summary>The strong stun of an ARC, which a Jolt Mine and a Showstopper apply too.</summary>
        public const string StrongArcStun = "/Game/Pioneer/Enemies/Shared/Effects/StunHitGameplayEffects/GE_ArcStunHit_High.GE_ArcStunHit_High_C";

        /// <summary>The slow the stun applies with itself.</summary>
        public const string Slow = "/Game/Pioneer/Core/Gameplay/StatusEffects/GE_ElectrifiedSlow_Base.GE_ElectrifiedSlow_Base_C";

        /// <summary>The immunity the stun leaves when it has run its time.</summary>
        public const string Immunity = "/Game/Pioneer/Core/Gameplay/StatusEffects/GE_ElectrifiedImmunity_Base.GE_ElectrifiedImmunity_Base_C";
    }

    /// <summary>Gameplay tags of an electrified raider, by tag name.</summary>
    public static class ElectrifiedTags
    {
        /// <summary>An electrified raider has it: the client shows the shock and turns the flashlight off.</summary>
        public const string Electrified = "Status.Electrified";

        /// <summary>A raider who was just electrified has it: the stun and the slow end and cannot be applied.</summary>
        public const string Immunity = "Status.Immunity.Electrified";

        /// <summary>The tags the stun grants, in the order the effect stores them.</summary>
        public static IReadOnlyList<string> StunGrantedTags { get; } =
        [
            Electrified,
            "Ability.Block.ContextInteract",
            "Ability.Block.ContextMovement",
            "Ability.Block.Crouch",
            "Ability.Block.DodgeRoll",
            "Ability.Block.Jump",
            "Status.Block.EquipItem",
            "Ability.Block.ItemUse",
            "Player",
            "Ability.Block.Sprint",
            "Ability.Block.FirePrimary",
            "Ability.Block.FireSecondary",
            "Ability.Block.Reload",
        ];
    }
}
