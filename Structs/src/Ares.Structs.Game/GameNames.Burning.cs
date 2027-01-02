namespace Ares.Structs.Game;

/// <summary>The game names of a burning raider.</summary>
public static partial class GameNames
{
    /// <summary>Gameplay effect classes that burn a raider, by class path.</summary>
    public static class BurningEffects
    {
        /// <summary>The burn of a Firefly's flame.</summary>
        public const string FireflyFlame =
            "/Game/Pioneer/Enemies/EliteDrone/Flamethrower/Capabilities/GE_EliteDrone_Flamethrower_Burning.GE_EliteDrone_Flamethrower_Burning_C";

        /// <summary>The burn of everyone near a charging Bully.</summary>
        public const string BullyCharge = "/Game/Pioneer/Enemies/Tarragon/Capabilities/Stampede/GE_Tarragon_Stampede_Burning.GE_Tarragon_Stampede_Burning_C";

        /// <summary>The common burn: fire on the ground.</summary>
        public const string Fire = "/Game/Pioneer/Core/Gameplay/StatusEffects/GE_Burning.GE_Burning_C";

        /// <summary>The burn of incendiary rounds.</summary>
        public const string IncendiaryRounds = "/Game/Pioneer/Core/Gameplay/StatusEffects/GE_Burning_Small.GE_Burning_Small_C";

        /// <summary>The burn of ground a Queen's laser scorched.</summary>
        public const string LaserScorch = "/Game/Pioneer/Enemies/Shared/GE_LaserScorchDamage.GE_LaserScorchDamage_C";

        /// <summary>The burn of ground a Vaporizer's laser scorched.</summary>
        public const string VaporizerScorch =
            "/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Capabilities/GE_HeavyDrone_LaserScorchDamage.GE_HeavyDrone_LaserScorchDamage_C";

        /// <summary>The burn of a room closed to a raider who glitched into it.</summary>
        public const string ExploitArea = "/Game/Pioneer/Core/Gameplay/StatusEffects/GE_ExploitingPlayerKiller.GE_ExploitingPlayerKiller_C";

        /// <summary>The burn of a raider at the core of a Harvester that vents.</summary>
        public const string HarvesterVenting = "/Game/Pioneer/Core/Gameplay/StatusEffects/GE_HarvesterVenting.GE_HarvesterVenting_C";
    }

    /// <summary>Gameplay tags of a burning raider, by tag name.</summary>
    public static class BurningTags
    {
        /// <summary>A burning raider has it: the client shows the fire on the character and on the HUD.</summary>
        public const string Burning = "Status.Burning";

        /// <summary>The damage cue of a burn's execution.</summary>
        public const string ThermalDamage = "GameplayCue.Damage.Thermal";

        /// <summary>The gameplay cue of a flamethrower's flame.</summary>
        public const string Flame = "GameplayCue.Steam.Constructable.Signal";

        /// <summary>What the source of a flamethrower's flame is tagged with, besides its part's own tags.</summary>
        public const string Flamethrower = "Ability.FireWeapon.Flamethrower";
    }
}
