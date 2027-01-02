namespace Ares.Structs.Game;

/// <summary>
/// Game names of everything a server treats specially: the maps it runs, the items, inventory structures, animation
/// containers, customization tree roots, ARC part tags, network tags and character graph tags its rules name. Hand-written; the values themselves (asset ids, usable
/// indices, tag network indices, timings, bits) come from the game data extracted from the operator's install, where a server looks these names up
/// once at startup and refuses to start when one is missing.
/// </summary>
/// <remarks>
/// A game update that renames or removes one of these needs a code change here; everything else follows from the
/// extracted data. The downed and death names are in <c>GameNames.Downed.cs</c>.
/// </remarks>
public static partial class GameNames
{
    /// <summary>The maps, by world name (the persistent level's package name).</summary>
    public static class Maps
    {
        /// <summary>Every new player's first raid, alone. It is no raid map: players do not pick it, and its levels are copied for each of them.</summary>
        public const string Onboarding = "OnboardingArray";

        /// <summary>Dam Battlegrounds.</summary>
        public const string Dam = "TheDam_02_P";

        /// <summary>Buried City.</summary>
        public const string BuriedCity = "BuriedCity_01_P";

        /// <summary>Spaceport.</summary>
        public const string Spaceport = "Spaceport_01_P";

        /// <summary>Blue Gate.</summary>
        public const string BlueGate = "TheBlueGate_01_P";

        /// <summary>Stella Montis.</summary>
        public const string StellaMontis = "MountainCompound_P";

        /// <summary>Riven Tides.</summary>
        public const string RivenTides = "RivenTides_01_P";

        /// <summary>Pendola Pass.</summary>
        public const string PendolaPass = "FrozenTrail_01_P";

        /// <summary>Every raid map.</summary>
        public static IReadOnlyList<string> All { get; } = [Dam, BuriedCity, Spaceport, BlueGate, StellaMontis, RivenTides, PendolaPass];

        /// <summary>Every map the game data has: the raid maps, then <see cref="Onboarding"/>.</summary>
        public static IReadOnlyList<string> Extracted { get; } = [.. All, Onboarding];
    }

    /// <summary>Items of the usable-item catalogue, by technical name (the item data asset's name).</summary>
    public static class Items
    {
        /// <summary>The empty-handed item every character holds when nothing else is equipped.</summary>
        public const string Unarmed = "DA_Item_Unarmed";

        /// <summary>The Raider Tool, the melee weapon every loadout starts with.</summary>
        public const string RaiderTool = "DA_Item_BasicMeleeWeapon";

        /// <summary>The Ferro I battle rifle.</summary>
        public const string FerroI = "DA_Item_BattleRifle_BreachAction_01";

        /// <summary>Heavy Ammo, the Ferro's ammunition.</summary>
        public const string HeavyAmmo = "DA_Item_HeavyAmmo";

        /// <summary>The Snap Hook mobility gadget.</summary>
        public const string SnapHook = "DA_Item_SnapHook";

        /// <summary>The Grappling Hook, the mobility gadget with a rope to climb and swing on.</summary>
        public const string GrapplingHook = "DA_Item_GrapplingHook";

        /// <summary>The Light Shield.</summary>
        public const string LightShield = "DA_Item_Armor_LightBody";

        /// <summary>Coins, the currency item.</summary>
        public const string Coins = "DA_Item_GrindCurrency";

        /// <summary>Skill points, the item whose owned amount the skill tree shows as the points left to spend.</summary>
        public const string SkillPoints = "DA_Item_Currency_SkillPoints";

        /// <summary>The Combat Mk. 1 augment.</summary>
        public const string CombatMk1 = "DA_Item_Augment_Combat_T1";

        /// <summary>The Looting Mk. 1 augment.</summary>
        public const string LootingMk1 = "DA_Item_Augment_Looting_T1";

        /// <summary>The Tactical Mk. 1 augment.</summary>
        public const string TacticalMk1 = "DA_Item_Augment_Utility_T1";

        /// <summary>The Zipline deployable.</summary>
        public const string Zipline = "DA_Item_Zipline";

        /// <summary>The Crash Mat (<c>DA_Item_CrashPad</c>), which turns into a landable mat rather than detonating as a grenade.</summary>
        public const string CrashMat = "DA_Item_CrashPad";
    }

    /// <summary>Inventory structures of the menu item tables and loadout frames, by technical name.</summary>
    public static class ItemStructures
    {
        /// <summary>The folder of the assets of a firearm's mod slots, each named by its technical name.</summary>
        public const string ModSlotFolder = "/Game/Pioneer/Items/Firearms/Shared/ModSlots";

        /// <summary>A firearm's muzzle mod slot.</summary>
        public const string MuzzleModSlot = "DA_ModSlot_Firearm_Muzzle";

        /// <summary>A firearm's under-barrel mod slot.</summary>
        public const string UnderBarrelModSlot = "DA_ModSlot_Firearm_UnderBarrel";

        /// <summary>A firearm's stock mod slot.</summary>
        public const string StockModSlot = "DA_ModSlot_Firearm_Stock";

        /// <summary>The loadout's augment slot.</summary>
        public const string AugmentSlot = "DA_Inventory_ContainerSlot_Augment";

        /// <summary>The container an equipped augment sits in.</summary>
        public const string AugmentContainer = "DA_Inventory_AugmentContainer";

        /// <summary>The content slot of the augment container.</summary>
        public const string AugmentContentSlot = "DA_Inventory_ContentSlot_Augment_Generic";

        /// <summary>The loadout frame without an augment; augment frames' branches map onto its branches.</summary>
        public const string StandardLoadoutFrame = "DA_Inventory_LF_Standard";
    }

    /// <summary>Interaction animation containers, by object path.</summary>
    public static class InteractionAnimations
    {
        /// <summary>The door breach animation.</summary>
        public const string DoorBreach = "/Game/Pioneer/Characters/Avatar/Animations/DataAssets/DA_InteractionAnimation_DoorBreach.DA_InteractionAnimation_DoorBreach";

        /// <summary>The knockout of a downed raider, the default of the knockout animations.</summary>
        public const string Knockout = "/Game/Pioneer/Characters/Avatar/Animations/DataAssets/DA_InteractionAnimation_KnockOut.DA_InteractionAnimation_KnockOut";
    }

    /// <summary>The lists of the items breaches give, by asset name; the containers' own are in the game data.</summary>
    public static class BreachItemLists
    {
        /// <summary>What a door gives.</summary>
        public const string Door = "DA_BreachItemSelection_Door";
    }

    /// <summary>Roots of the customization trees (cosmetic archetypes), by technical name (the item data asset's name).</summary>
    public static class CosmeticRoots
    {
        /// <summary>The raider's appearance: face, hair, body, outfit, backpack and Raider Tool slots.</summary>
        public const string Character = "DA_OI_Character_01";

        /// <summary>The companion Scrappy's appearance.</summary>
        public const string Companion = "DA_OI_Scrappy_Rooster";
    }

    /// <summary>Gameplay tags of ARC parts that decide how a part takes damage, by tag name; a part holds a tag or one below it.</summary>
    public static class ArcPartTags
    {
        /// <summary>The frame: its health is the ARC's life.</summary>
        public const string Frame = "Part.Decorator.ID.Frame";

        /// <summary>A thruster.</summary>
        public const string Thruster = "Part.Decorator.ID.Thruster";

        /// <summary>A leg.</summary>
        public const string Leg = "Part.Decorator.ID.Leg";

        /// <summary>A plate of armor.</summary>
        public const string Armor = "Part.Decorator.ID.Armor";

        /// <summary>A core, whose hits are critical.</summary>
        public const string Core = "Part.Decorator.ID.Core";

        /// <summary>A weak point, whose hits are critical.</summary>
        public const string Weakpoint = "Part.Decorator.Group.Weakpoint";

        /// <summary>A part damage cannot break.</summary>
        public const string Indestructible = "Part.Decorator.Group.Indestructible";

        /// <summary>A part immune to destruction, which damage cannot break either.</summary>
        public const string DestructionImmunity = "Status.Immunity.Destruction";

        /// <summary>A part that passes damage mainly to its parent part rather than the frame.</summary>
        public const string PreferParent = "Part.Decorator.Propagation.PreferParent";

        /// <summary>Where the weapon it hangs on fires from.</summary>
        public const string Muzzle = "Part.Decorator.Muzzle";
    }

    /// <summary>Gameplay tags of static mesh sockets that a server reads, by tag name; a socket holds a tag below the one named.</summary>
    public static class SocketTags
    {
        /// <summary>
        /// Where the server places something that blocks AI sight but nothing else (a bush or a tree canopy); the tag below
        /// it names the blocker's shape.
        /// </summary>
        public const string AiVisibilityBlocker = "Socket.AIVisibilityBlocker";
    }

    /// <summary>Gameplay tags a server sends by network index, by tag name.</summary>
    public static class NetworkTags
    {
        /// <summary>
        /// The emote ability's tag: the character has it while an emote plays, and other clients' animation graphs play the
        /// emote only then.
        /// </summary>
        public const string AbilityEmote = "Ability.Emote";

        /// <summary>The damage cue of a bullet hit: its hit reaction's damage type tag and the executed gameplay cue's tag.</summary>
        public const string GameplayCueDamageBullet = "GameplayCue.Damage.Bullet";

        /// <summary>The damage cue of a blow that is no bullet, such as an ARC running into someone.</summary>
        public const string GameplayCueDamageBlunt = "GameplayCue.Damage.Blunt";

        /// <summary>Damage cue of an electric shock, such as a lightning strike.</summary>
        public const string GameplayCueDamageElectric = "GameplayCue.Damage.Electric";

        /// <summary>Damage cue of an explosion.</summary>
        public const string GameplayCueDamageExplosive = "GameplayCue.Damage.Explosive";

        /// <summary>The damage cue of a heavy landing's fall damage: its hit reaction's damage type tag and the executed gameplay cue's tag.</summary>
        public const string GameplayCueDamageFall = "GameplayCue.Damage.Fall";

        /// <summary>The damage cue of a melee hit: its hit reaction's damage type tag and the executed gameplay cue's tag.</summary>
        public const string GameplayCueDamageMelee = "GameplayCue.Damage.Melee";

        /// <summary>
        /// The damage cue of what a consumable item causes: the damage type tag of each heal of a healing item's heal over time.
        /// </summary>
        public const string GameplayCueDamagePoison = "GameplayCue.Damage.Poison";
    }

    /// <summary>
    /// Gameplay tags of the character skills a server acts on, by tag name: the level tag of a skill with a value per level, or
    /// the tag one that is on or off grants.
    /// </summary>
    public static class SkillTags
    {
        /// <summary>The skill that raises the carrying limit (Broad Shoulders).</summary>
        public const string CarryWeightIncrease = "CharacterSkillData.CarryWeightIncrease";

        /// <summary>The skill that raises the maximum stamina (Youthful Lungs).</summary>
        public const string IncreasedMaxStamina = "CharacterSkillEffect.IncreasedMaxStamina";

        /// <summary>The skill that lets stamina recharge faster above the carrying limit (Stubborn Mule).</summary>
        public const string StaminaRegenWeightBuffer = "CharacterSkillData.StaminaRegenWeightBuffer";

        /// <summary>The skill that lets stamina recharge faster while crouched (Crouched Stamina Regen).</summary>
        public const string CrouchedStaminaRegenMultiplier = "CharacterSkillData.CrouchedStaminaRegenMultiplier";

        /// <summary>The skill that lets stamina recharge faster while a heal over time is active.</summary>
        public const string HealingStaminaRegenMultiplier = "CharacterSkillData.HealingStaminaRegenRateMultiplier";

        /// <summary>The skill that ends exhaustion at less stamina (Three Deep Breaths).</summary>
        public const string ExhaustedStateExitThreshold = "CharacterSkillData.ExhaustedStateExitThreshold";

        /// <summary>The skill that makes sprinting, jumping, vaulting and climbing cost less stamina (Marathon Runner).</summary>
        public const string TraversalStaminaCost = "CharacterSkillData.TraversalStaminaCostMultiplier";

        /// <summary>The skill that makes dodge rolls cost less stamina (Effortless Roll).</summary>
        public const string DodgeRollStaminaCost = "CharacterSkillData.DodgeRollStaminaCostMultiplier";

        /// <summary>The skill that makes vaults cost no stamina (Vaults on Vaults on Vaults).</summary>
        public const string StaminaFreeVault = "GameplayEffect.StaminaFreeVault";

        /// <summary>The skill that keeps vaults at their speed while exhausted (Vigorous Vaulter).</summary>
        public const string DisableExhaustedVault = "GameplayEffect.DisableExhaustedVault";

        /// <summary>The skill that speeds up crouched movement (Agile Croucher).</summary>
        public const string CrouchMovementSpeed = "CharacterSkillData.CrouchMovementSpeedMultiplier";

        /// <summary>The skill that makes a shield slow its wearer less (Used To The Weight).</summary>
        public const string ArmorSpeedCompensation = "CharacterSkillEffect.ArmorSpeedCompensation";

        /// <summary>The skill that lets a character sprint far above its carrying limit (Mule's Gallop).</summary>
        public const string EncumberedSprinting = "CharacterSkillEffect.EncumberedSprinting";

        /// <summary>The skill that speeds up a character far above its carrying limit (Speedy Mule).</summary>
        public const string EncumberedMoveSpeed = "CharacterSkillData.EncumberedMoveSpeedMultiplier";

        /// <summary>The skill that lengthens the burst a sprint starts with (Swift Start).</summary>
        public const string SprintBoostDuration = "CharacterSkillData.SprintBoostDurationIncrease";

        /// <summary>The skill that lets a sprint up steep ground last longer (Sure-Footed Scrambler).</summary>
        public const string ScrambleDuration = "CharacterSkillData.ScrambleStateDurationIncrease";

        /// <summary>The skill that slows slides down less (Slip and Slide).</summary>
        public const string SlideFriction = "CharacterSkillData.SlideFrictionMultiplier";

        /// <summary>The skill that speeds up vaults and ladders (Nimble Climber).</summary>
        public const string ClimbSpeed = "CharacterSkillData.ClimbSpeedMultiplier";

        /// <summary>The skill that speeds up a downed character's crawl (Crawl Before You Walk).</summary>
        public const string DownedMovementSpeed = "CharacterSkillData.DBNOMovementSpeedMultiplier";

        /// <summary>The skill that makes the ordinary dodge roll a quicker one (Quick Roll).</summary>
        public const string NinjaRoll = "CharacterSkillEffect.NinjaRoll";

        /// <summary>The skill that lowers the damage of falls (Sturdy Ankles).</summary>
        public const string FallDamage = "CharacterSkillData.FallDamageMultiplier";

        /// <summary>The skill that lets a character roll out of higher falls (Stylish Landing).</summary>
        public const string RecoveryRollHeight = "CharacterSkillData.RecoveryRollHeightAddend";

        /// <summary>The skill that shortens the recovery from a heavy landing (Right Back At It).</summary>
        public const string FallRecoveryDuration = "CharacterSkillEffect.FallRecoveryDuration";

        /// <summary>The skill that reveals items faster (Looter's Instincts).</summary>
        public const string LootRevealDuration = "CharacterSkillData.LootRevealDurationMultiplier";

        /// <summary>The skill that sometimes reveals two items at once (Looter's Luck).</summary>
        public const string DoubleLootReveal = "CharacterSkillData.DoubleLootRevealProbability";

        /// <summary>The skill that makes searches quieter (Silent Scavenger).</summary>
        public const string LootingNoise = "CharacterSkillData.LootingNoiseMultiplier";

        /// <summary>The skill that shortens breaches (Proficient Pryer).</summary>
        public const string BreachDuration = "CharacterSkillData.BreachDurationMultiplier";

        /// <summary>The skill that makes breaches quieter for the players around (Gentle Pressure).</summary>
        public const string BreachVolume = "CharacterSkillData.BreachVolumeMultiplier";

        /// <summary>The skill that opens security lockers (Security Breach).</summary>
        public const string LevelTwoBreach = "CharacterSkillEffect.LevelTwoBreach";

        /// <summary>The skill that makes breaches give items (A Little Extra).</summary>
        public const string BreachGeneratesResources = "CharacterSkillEffect.BreachGeneratesResources";

        /// <summary>The skill that lowers the damage a downed character takes (Turtle Crawl).</summary>
        public const string DownedDamage = "CharacterSkillData.DBNODamageMultiplier";

        /// <summary>The skill that slows the bleeding of a downed character (Downed But Determined).</summary>
        public const string DownedBleedRate = "CharacterSkillData.DBNOBleedRateMultiplier";

        /// <summary>The skill that halves the weight of the weapons in the weapon slots (Loaded Arms).</summary>
        public const string ReducedWeaponEncumbrance = "CharacterSkillEffect.ReducedWeaponEncumbrance";

        /// <summary>The skill that lets a character sprint on with next to no stamina left (Sprinting On Fumes).</summary>
        public const string RunOnFumes = "CharacterSkillEffect.RunForrest";

        /// <summary>The skill that makes chained moves cheaper and vaults faster (In The Flow).</summary>
        public const string FlowState = "CharacterSkillEffect.FlowState";

        /// <summary>The skill that lets a character jump on from the top of what it vaults (Vault Spring).</summary>
        public const string VaultSpring = "CharacterSkillEffect.VaultSpring";

        /// <summary>The skill that makes jumps off a wall go further (Off The Wall).</summary>
        public const string WallLeapSpeed = "CharacterSkillData.WallLeapSpeedMultiplier";

        /// <summary>The skill that lets a character run up walls (Wall Run).</summary>
        public const string WallRun = "CharacterSkillEffect.WallClimb";

        /// <summary>The skill that lets a sprinting character rush into others (Bull Rush).</summary>
        public const string BullRush = "CharacterSkillEffect.Juggernaut";

        /// <summary>The skill that gives stamina to a character that is hurt (Fight Or Flight).</summary>
        public const string DamageStaminaBoost = "CharacterSkillData.DamageStaminaBoostMagnitude";

        /// <summary>The skill that brings back a little health of a badly hurt character (Back On Your Feet).</summary>
        public const string HealthRegeneration = "CharacterSkillData.HealthRegenCeiling";

        /// <summary>The augment skill that brings back health each period (Health Regen).</summary>
        public const string HealthRegenerationBasic = "CharacterSkillData.HealthRegenMagnitudePerPeriod";

        /// <summary>The augment skill that brings back more health each period (Health Regen++).</summary>
        public const string HealthRegenerationAdvanced = "CharacterSkillData.HealthRegenMagnitudePerPeriodAdvanced";

        /// <summary>The augment skill that regenerates downed health while stationary up to 75% (Emergency Tourniquet).</summary>
        public const string FullBodyTourniquet = "CharacterSkillEffect.FullBodyTourniquet";

        /// <summary>The augment skill that automatically detaches grabbing Ticks (Anti-Tick Field).</summary>
        public const string AutomaticTickDetach = "CharacterSkillEffect.AutomaticTickDetach";

        /// <summary>The augment skill that grants a burst of stamina when the shield breaks (Emergency Adrenaline).</summary>
        public const string ArmorBreakAdrenalineShot = "CharacterSkillEffect.ArmorBreakAdrenalineShot";

        /// <summary>The augment skill that lets a Li'l Smoke Grenade fall when the shield breaks (Emergency Smoke).</summary>
        public const string EmergencySmoke = "CharacterSkillEffect.EmergencySmoke";

        /// <summary>The augment skill that speeds up equipping pistols and hand cannons (Quickdraw).</summary>
        public const string Quickdraw = "CharacterSkillEffect.Quickdraw";

        /// <summary>The augment skill that releases a healing cloud when its raider is revived (Cloud of Renewal).</summary>
        public const string RevivalTopUp = "CharacterSkillEffect.RevivalTopUp";

        /// <summary>The skill that makes melee hits stronger against flying ARCs (Sky-Clearing Swing).</summary>
        public const string MeleeDamageToDrones = "CharacterSkillData.MeleeDamageToDronesMultiplier";

        /// <summary>The skill that makes attacks with the Raider Tool cost less stamina (Effortless Swing).</summary>
        public const string MeleeStaminaCost = "CharacterSkillData.MeleeStaminaCostMultiplier";

        /// <summary>The skill that lets a character strike with the gun in hand (Weapon Bash).</summary>
        public const string FirearmBash = "CharacterSkillEffect.FirearmBash";

        /// <summary>The skill that lets a character jump and vault with an object in their hands (Vault 'n' Carry).</summary>
        public const string CarryableVaulting = "CharacterSkillEffect.CarryableVaulting";

        /// <summary>The skill that lets a character disarm the mines of others (Minesweeper).</summary>
        public const string MineDisarm = "CharacterSkillEffect.MineDisarm";

        /// <summary>The augment skill that allows Shield Rechargers to be used while running (Running Repair).</summary>
        public const string MobileRepair = "CharacterSkillEffect.MobileRepair";
    }

    /// <summary>Gameplay tags the character graph tracks that a server reads or sets, by tag name.</summary>
    public static class GraphTags
    {
        /// <summary>Tag <c>Ability.Block.ContextInteract.PendulumMelee</c>.</summary>
        public const string AbilityBlockContextInteractPendulumMelee = "Ability.Block.ContextInteract.PendulumMelee";

        /// <summary>Tag <c>Ability.Block.ContextInteract.PendulumMove</c>.</summary>
        public const string AbilityBlockContextInteractPendulumMove = "Ability.Block.ContextInteract.PendulumMove";

        /// <summary>Tag <c>Ability.Block.Crouch.PendulumMove</c>.</summary>
        public const string AbilityBlockCrouchPendulumMove = "Ability.Block.Crouch.PendulumMove";

        /// <summary>Tag <c>Ability.Block.DodgeRoll.PendulumMelee</c>.</summary>
        public const string AbilityBlockDodgeRollPendulumMelee = "Ability.Block.DodgeRoll.PendulumMelee";

        /// <summary>Tag <c>Ability.Block.DodgeRoll.PendulumMove</c>.</summary>
        public const string AbilityBlockDodgeRollPendulumMove = "Ability.Block.DodgeRoll.PendulumMove";

        /// <summary>Tag <c>Ability.Block.EquipItem.Interact</c>.</summary>
        public const string AbilityBlockEquipItemInteract = "Ability.Block.EquipItem.Interact";

        /// <summary>Tag <c>Ability.Block.EquipItem.PendulumMelee</c>.</summary>
        public const string AbilityBlockEquipItemPendulumMelee = "Ability.Block.EquipItem.PendulumMelee";

        /// <summary>Tag <c>Ability.Block.Vault.PendulumItem</c>.</summary>
        public const string AbilityBlockVaultPendulumItem = "Ability.Block.Vault.PendulumItem";

        /// <summary>Tag <c>Ability.Block.EquipItem.PendulumMove</c>.</summary>
        public const string AbilityBlockEquipItemPendulumMove = "Ability.Block.EquipItem.PendulumMove";

        /// <summary>Tag <c>Ability.Block.FirePrimary.Interact</c>.</summary>
        public const string AbilityBlockFirePrimaryInteract = "Ability.Block.FirePrimary.Interact";

        /// <summary>Tag <c>Ability.Block.FirePrimary.PendulumMove</c>.</summary>
        public const string AbilityBlockFirePrimaryPendulumMove = "Ability.Block.FirePrimary.PendulumMove";

        /// <summary>Tag <c>Ability.Block.FireSecondary.Interact</c>.</summary>
        public const string AbilityBlockFireSecondaryInteract = "Ability.Block.FireSecondary.Interact";

        /// <summary>Tag <c>Ability.Block.FireSecondary.PendulumMove</c>.</summary>
        public const string AbilityBlockFireSecondaryPendulumMove = "Ability.Block.FireSecondary.PendulumMove";

        /// <summary>Tag <c>Ability.BlockInput.Crouch.PendulumMove</c>.</summary>
        public const string AbilityBlockInputCrouchPendulumMove = "Ability.BlockInput.Crouch.PendulumMove";

        /// <summary>Tag <c>Ability.BlockInput.Sprint.FirearmBash</c>.</summary>
        public const string AbilityBlockInputSprintFirearmBash = "Ability.BlockInput.Sprint.FirearmBash";

        /// <summary>Tag <c>Ability.BlockInput.Sprint.PendulumMove</c>.</summary>
        public const string AbilityBlockInputSprintPendulumMove = "Ability.BlockInput.Sprint.PendulumMove";

        /// <summary>Tag <c>Ability.Block.Jump.Interact</c>.</summary>
        public const string AbilityBlockJumpInteract = "Ability.Block.Jump.Interact";

        /// <summary>Tag <c>Ability.Block.Knockback.PendulumMove</c>.</summary>
        public const string AbilityBlockKnockbackPendulumMove = "Ability.Block.Knockback.PendulumMove";

        /// <summary>Tag <c>Ability.Block.Reload.Interact</c>.</summary>
        public const string AbilityBlockReloadInteract = "Ability.Block.Reload.Interact";

        /// <summary>Tag <c>Ability.Block.Reload.PendulumMove</c>.</summary>
        public const string AbilityBlockReloadPendulumMove = "Ability.Block.Reload.PendulumMove";

        /// <summary>Tag <c>Ability.Crouch</c>.</summary>
        public const string AbilityCrouch = "Ability.Crouch";

        /// <summary>Tag <c>Ability.DodgeRoll.Active</c>.</summary>
        public const string AbilityDodgeRollActive = "Ability.DodgeRoll.Active";

        /// <summary>Tag <c>Ability.FirePrimary.PendulumWep</c>.</summary>
        public const string AbilityFirePrimaryPendulumWep = "Ability.FirePrimary.PendulumWep";

        /// <summary>Tag <c>Ability.Flashlight.Active</c>.</summary>
        public const string AbilityFlashlightActive = "Ability.Flashlight.Active";

        /// <summary>Tag <c>Ability.Jump</c>.</summary>
        public const string AbilityJump = "Ability.Jump";

        /// <summary>Tag <c>Ability.Jump.Pending</c>.</summary>
        public const string AbilityJumpPending = "Ability.Jump.Pending";

        /// <summary>Tag <c>Ability.Knockback</c>.</summary>
        public const string AbilityKnockback = "Ability.Knockback";

        /// <summary>Tag <c>Ability.Landing.Heavy</c>.</summary>
        public const string AbilityLandingHeavy = "Ability.Landing.Heavy";

        /// <summary>Tag <c>Ability.Landing.Recovery</c>.</summary>
        public const string AbilityLandingRecovery = "Ability.Landing.Recovery";

        /// <summary>Tag <c>Ability.Ram</c>.</summary>
        public const string AbilityRam = "Ability.Ram";

        /// <summary>Tag <c>Ability.ShoulderSwap</c>: the camera is over the left shoulder.</summary>
        public const string AbilityShoulderSwap = "Ability.ShoulderSwap";

        /// <summary>Tag <c>Ability.Sprint.Active</c>.</summary>
        public const string AbilitySprintActive = "Ability.Sprint.Active";

        /// <summary>Tag <c>Ability.Vault</c>.</summary>
        public const string AbilityVault = "Ability.Vault";

        /// <summary>Tag <c>Ability.Zooming</c>.</summary>
        public const string AbilityZooming = "Ability.Zooming";

        /// <summary>Tag <c>Animation.Ability.Jump.Started</c>.</summary>
        public const string AnimationAbilityJumpStarted = "Animation.Ability.Jump.Started";

        /// <summary>Tag <c>Animation.Pendulum.DisplaySyncedPose</c>.</summary>
        public const string AnimationPendulumDisplaySyncedPose = "Animation.Pendulum.DisplaySyncedPose";

        /// <summary>Tag <c>Animation.PendulumState.Death</c>.</summary>
        public const string AnimationPendulumStateDeath = "Animation.PendulumState.Death";

        /// <summary>Tag <c>Animation.PendulumState.DBNO</c>.</summary>
        public const string AnimationPendulumStateDbno = "Animation.PendulumState.DBNO";

        /// <summary>Tag <c>Animation.PendulumState.DBNOToBaseMove</c>.</summary>
        public const string AnimationPendulumStateDbnoToBaseMove = "Animation.PendulumState.DBNOToBaseMove";

        /// <summary>Tag <c>Animation.PendulumState.DeathToDBNO</c>.</summary>
        public const string AnimationPendulumStateDeathToDbno = "Animation.PendulumState.DeathToDBNO";

        /// <summary>Tag <c>Animation.PendulumState.SnapHookActive</c>.</summary>
        public const string AnimationPendulumStateSnapHookActive = "Animation.PendulumState.SnapHookActive";

        /// <summary>Tag <c>Animation.PendulumState.StationaryInteraction.NonRootMotion</c>.</summary>
        public const string AnimationPendulumStateStationaryInteractionNonRootMotion = "Animation.PendulumState.StationaryInteraction.NonRootMotion";

        /// <summary>Tag <c>Animation.PendulumState.StationaryInteraction.RootMotion</c>.</summary>
        public const string AnimationPendulumStateStationaryInteractionRootMotion = "Animation.PendulumState.StationaryInteraction.RootMotion";

        /// <summary>Tag <c>Attribute.Movement.Heavy</c>.</summary>
        public const string AttributeMovementHeavy = "Attribute.Movement.Heavy";

        /// <summary>Tag <c>Attribute.Movement.SuperHeavy</c>.</summary>
        public const string AttributeMovementSuperHeavy = "Attribute.Movement.SuperHeavy";

        /// <summary>Tag <c>Attribute.Power.BlockRecharge.PendulumItem</c>.</summary>
        public const string AttributePowerBlockRechargePendulumItem = "Attribute.Power.BlockRecharge.PendulumItem";

        /// <summary>Tag <c>Attribute.Stamina.BlockDrain.ForrestRun</c>.</summary>
        public const string AttributeStaminaBlockDrainForrestRun = "Attribute.Stamina.BlockDrain.ForrestRun";

        /// <summary>Tag <c>Attribute.Stamina.BlockRecharge.ForrestRun</c>.</summary>
        public const string AttributeStaminaBlockRechargeForrestRun = "Attribute.Stamina.BlockRecharge.ForrestRun";

        /// <summary>Tag <c>Attribute.Stamina.BlockRecharge.PendulumMove</c>.</summary>
        public const string AttributeStaminaBlockRechargePendulumMove = "Attribute.Stamina.BlockRecharge.PendulumMove";

        /// <summary>Tag <c>GameplayCue.Ability.Ladder.Slide</c>.</summary>
        public const string GameplayCueAbilityLadderSlide = "GameplayCue.Ability.Ladder.Slide";

        /// <summary>Tag <c>GameplayEffect.AttachedTraversal.Ladder</c>.</summary>
        public const string GameplayEffectAttachedTraversalLadder = "GameplayEffect.AttachedTraversal.Ladder";

        /// <summary>Tag <c>GameplayEffect.AttachedTraversal.Zipline</c>.</summary>
        public const string GameplayEffectAttachedTraversalZipline = "GameplayEffect.AttachedTraversal.Zipline";

        /// <summary>Tag <c>Status.Exhausted</c>.</summary>
        public const string StatusExhausted = "Status.Exhausted";

        /// <summary>Tag <c>Status.Immobilized.Interact</c>.</summary>
        public const string StatusImmobilizedInteract = "Status.Immobilized.Interact";

        /// <summary>Tag <c>Status.Immunity.Damage.PendulumMove</c>.</summary>
        public const string StatusImmunityDamagePendulumMove = "Status.Immunity.Damage.PendulumMove";

        /// <summary>Tag <c>Status.Scrambling</c>.</summary>
        public const string StatusScrambling = "Status.Scrambling";

        /// <summary>Tag <c>Status.Tumbling</c>.</summary>
        public const string StatusTumbling = "Status.Tumbling";

        /// <summary>Tag <c>UI.SkillState.Active.FirearmBash</c>.</summary>
        public const string UiSkillStateActiveFirearmBash = "UI.SkillState.Active.FirearmBash";

        /// <summary>Tag <c>UI.SkillState.Active.SprintBoost</c>.</summary>
        public const string UiSkillStateActiveSprintBoost = "UI.SkillState.Active.SprintBoost";

        /// <summary>Tag <c>UI.SkillState.Available.FirearmBash</c>.</summary>
        public const string UiSkillStateAvailableFirearmBash = "UI.SkillState.Available.FirearmBash";
    }
}
