namespace Ares.Structs.Game.Inventory;

/// <summary>
/// The authored values of a firearm item class (a Blueprint deriving from <c>UFirearmItem</c> or <c>ULauncherItem</c>): its
/// class default object's members, inherited from its parent Blueprint classes, or <see cref="WeaponItemDefaults"/> where
/// none sets them. What a gun in a raid fires with takes the modifiers of its quality, its upgrades and its mods on top.
/// </summary>
/// <param name="ItemClass">Class path of the firearm item, as <see cref="ItemDefinition.ItemClass"/> names it.</param>
/// <param name="ClipSize">Rounds the magazine holds (<c>BaseClipSize</c>).</param>
/// <param name="FireRate">Shots per minute (<c>BaseFireRate</c>); the time between shots is 60 / FireRate seconds.</param>
/// <param name="BaseReloadSeconds">Full reload time, in seconds (<c>BaseReloadTime</c>).</param>
/// <param name="ZoomSeconds">Zoom time, in seconds (<c>BaseCameraZoomTime</c>).</param>
/// <param name="ZoomRetriggerSeconds">Time after an aim before the next one can start, in seconds (<c>ZoomRetriggerDelay</c>); 0 for none.</param>
/// <param name="PartialReloadSeconds">Authored partial reload time, in seconds (<c>PartialReloadDuration</c>).</param>
/// <param name="ReloadGraceSeconds">
/// A reload interrupted with less than this left completes instead (<c>ReloadGraceTime</c>), in seconds.
/// </param>
/// <param name="AutoReloadDelaySeconds">Wait between a dry fire and the reload it starts (<c>AutoReloadDelay</c>), in seconds.</param>
/// <param name="InputBufferSeconds">
/// A press between two shots waits for the next one when it is due within this time (<c>InputBufferMaxWaitTime</c>), in
/// seconds; an earlier press is lost.
/// </param>
/// <param name="PartialReload">
/// Whether an interrupted reload keeps the last step it passed and resumes from it (<c>bPartialReload</c>).
/// </param>
/// <param name="PartialReloadSteps">The steps of a partial reload, in order (<c>PartialReloadSteps</c>).</param>
/// <param name="PartialReloadAnimationScale">Speed of the partial reload timeline (<c>PartialReloadAnimationScale</c>).</param>
/// <param name="ModSlots">Asset ids of the firearm's mod slots, in slot order.</param>
/// <param name="Damage">What one projectile does to what it hits.</param>
/// <param name="AmmoType">
/// Technical name of the ammunition item the firearm loads (<c>AmmoType</c>); null when its class chain names none.
/// </param>
/// <param name="ScriptClass">The script class the firearm's Blueprint chain derives from, with its prefix (for example <c>UFirearmItem</c>).</param>
/// <param name="FiringMode">How the trigger fires (<c>FiringMode</c>).</param>
/// <param name="BurstSize">Shots of one burst of a <see cref="FiringMode.Burst"/> firearm (<c>BurstSize</c>).</param>
/// <param name="ProjectilesPerShot">
/// Projectiles one shot fires, for example a shotgun's pellets (<c>ProjectilesPerShot</c>, or those of <c>MultiShot</c>
/// together for a firearm with a spread of its own); one round each shot.
/// </param>
/// <param name="CooldownSeconds">
/// Wait after a burst, or the bolt cycle of a <see cref="FiringMode.BoltAction"/> firearm, in seconds (<c>BaseCooldownTime</c>).
/// </param>
/// <param name="OneAmmoReloadsFullClip">Whether a reload takes one round from the reserve and fills the magazine (<c>bOneAmmoReloadsFullClip</c>).</param>
/// <param name="LoopingReload">The round-by-round reload (<c>bLoopingReloads</c>); null for a magazine reload.</param>
/// <param name="BurnRate">Durability a shot takes, 0 to 1 (<c>BaseBurnRate</c>, with the ratio of an upgraded variation).</param>
/// <param name="BlocksSprint">Whether firing keeps the shooter from sprinting (<c>bBlockSprintDuringPrimaryUse</c>).</param>
/// <param name="Mechanism">What the firearm does between the press of its trigger and its shot; null for one that just fires.</param>
/// <param name="Projectile">What it fires (<c>ProjectileOverride</c>); null when its class chain names none.</param>
/// <param name="AiLoudness">Gameplay tag of how loud its shots are for ARCs (<c>WeaponLoudnessAIPerception</c> of its actor).</param>
/// <param name="BaseQuality">Quality level the item has when nothing gives it another (<c>BaseQualityLevel</c>), from 0.</param>
/// <param name="Qualities">What each quality level changes, from 0 (<c>FixedWeaponQuailitySet</c>); empty when the firearm has no levels.</param>
/// <param name="Upgrades">What each upgrade built into the item changes (<c>AppliedItemUpgrades</c>).</param>
/// <param name="Spread">How far its shots stray (<c>DispersionProfile</c>).</param>
/// <param name="Recoil">How it kicks (<c>RecoilProfile</c>).</param>
public sealed record FirearmDefinition(
    string ItemClass,
    double ClipSize,
    double FireRate,
    double BaseReloadSeconds,
    double ZoomSeconds,
    double ZoomRetriggerSeconds,
    double PartialReloadSeconds,
    double ReloadGraceSeconds,
    double AutoReloadDelaySeconds,
    double InputBufferSeconds,
    bool PartialReload,
    IReadOnlyList<PartialReloadStep> PartialReloadSteps,
    double PartialReloadAnimationScale,
    IReadOnlyList<long> ModSlots,
    FirearmDamage Damage,
    string? AmmoType,
    string ScriptClass,
    FiringMode FiringMode,
    int BurstSize,
    int ProjectilesPerShot,
    double CooldownSeconds,
    bool OneAmmoReloadsFullClip,
    LoopingReload? LoopingReload,
    double BurnRate,
    bool BlocksSprint,
    FirearmMechanism? Mechanism,
    FirearmProjectile? Projectile,
    string AiLoudness,
    int BaseQuality,
    IReadOnlyList<WeaponModifiers> Qualities,
    IReadOnlyList<WeaponModifiers> Upgrades,
    SpreadProfile Spread,
    RecoilProfile Recoil);

/// <summary>How a firearm's trigger fires (<c>EFiringMode</c>).</summary>
public enum FiringMode
{
    /// <summary>One shot each press.</summary>
    Single = 0,

    /// <summary><see cref="FirearmDefinition.BurstSize"/> shots each press, then the cooldown.</summary>
    Burst = 1,

    /// <summary>Shots while the trigger is held.</summary>
    Auto = 2,

    /// <summary>A shot after a charge.</summary>
    Charged = 3,

    /// <summary>One shot each press, fired from a hold.</summary>
    SingleHold = 4,

    /// <summary>One shot each press, then a bolt cycle.</summary>
    BoltAction = 5,
}

/// <summary>
/// A round-by-round reload (<c>bLoopingReloads</c>): an entry, then one loop per load of up to <paramref name="BaseAmount"/>
/// rounds until the magazine is full, the reserve is empty or a shot or aim press asks to stop, then an exit.
/// </summary>
/// <param name="EntrySeconds">Time before the first load (<c>LoopingReloadEntryTime</c>).</param>
/// <param name="LoopSeconds">Time of each load (<c>LoopingReloadLoopTime</c>).</param>
/// <param name="ExitSeconds">Time after the last load (<c>LoopingReloadExitTime</c>).</param>
/// <param name="BaseAmount">Rounds each load takes (<c>LoopingReloadBaseAmount</c>).</param>
public sealed record LoopingReload(double EntrySeconds, double LoopSeconds, double ExitSeconds, int BaseAmount);

/// <summary>A step of a partial reload (<c>FPartialReloadStep</c>).</summary>
/// <param name="EntrySeconds">Time the reload resumed from this step spends before its point (<c>EntryTime</c>; negative skips ahead).</param>
/// <param name="PartialSeconds">The step's point on the partial reload timeline, in seconds (<c>PartialTime</c>).</param>
/// <param name="Resizes">Whether the step takes a share of the time a longer full reload adds (<c>bResizes</c>).</param>
/// <param name="ResizeWeight">The step's weight in that share (<c>ResizeWeight</c>).</param>
public sealed record PartialReloadStep(double EntrySeconds, double PartialSeconds, bool Resizes, double ResizeWeight);

/// <summary>
/// The class defaults of the weapon item scripts (<c>UWeaponItem</c>, <c>UModifiableItemBase</c> for the cooldown and
/// <c>UItemBase</c> for the zoom time) that a
/// firearm item class whose class default object sets none of them takes.
/// </summary>
public static class WeaponItemDefaults
{
    /// <summary><c>BaseClipSize</c>.</summary>
    public const double ClipSize = 5;

    /// <summary><c>BaseFireRate</c>, in shots per minute.</summary>
    public const double FireRate = 120;

    /// <summary><c>BaseReloadTime</c>, in seconds.</summary>
    public const double BaseReloadSeconds = 1;

    /// <summary><c>BaseCameraZoomTime</c>, in seconds.</summary>
    public const double ZoomSeconds = 0.35;

    /// <summary><c>ZoomRetriggerDelay</c>, in seconds.</summary>
    public const double ZoomRetriggerSeconds = 0;

    /// <summary><c>PartialReloadDuration</c>, in seconds.</summary>
    public const double PartialReloadSeconds = 1;

    /// <summary><c>ReloadGraceTime</c>, in seconds.</summary>
    public const double ReloadGraceSeconds = 0.5;

    /// <summary><c>AutoReloadDelay</c>, in seconds.</summary>
    public const double AutoReloadDelaySeconds = 0.4;

    /// <summary><c>InputBufferMaxWaitTime</c>, in seconds.</summary>
    public const double InputBufferSeconds = 0.01;

    /// <summary><c>bPartialReload</c>.</summary>
    public const bool PartialReload = false;

    /// <summary><c>PartialReloadAnimationScale</c>.</summary>
    public const double PartialReloadAnimationScale = 1;

    /// <summary><c>BasePhysicalDamage</c>.</summary>
    public const double BasePhysicalDamage = 20;

    /// <summary><c>AIArmorDamageMultiplier</c>.</summary>
    public const double AiArmorDamageMultiplier = 1;

    /// <summary><c>AIArmorPropagationMultiplier</c>.</summary>
    public const double AiArmorPropagationMultiplier = 0.4;

    /// <summary><c>AIWeakSpotDamageMultiplier</c>.</summary>
    public const double AiWeakSpotDamageMultiplier = 1;

    /// <summary><c>FiringMode</c>.</summary>
    public const FiringMode Firing = FiringMode.Single;

    /// <summary><c>BurstSize</c>.</summary>
    public const int BurstSize = 3;

    /// <summary><c>ProjectilesPerShot</c>.</summary>
    public const int ProjectilesPerShot = 1;

    /// <summary><c>BaseCooldownTime</c> (<c>UModifiableItemBase</c>), in seconds.</summary>
    public const double CooldownSeconds = 0;

    /// <summary><c>bOneAmmoReloadsFullClip</c>.</summary>
    public const bool OneAmmoReloadsFullClip = false;

    /// <summary><c>bLoopingReloads</c>.</summary>
    public const bool LoopingReloads = false;

    /// <summary><c>LoopingReloadEntryTime</c>, in seconds.</summary>
    public const double LoopingReloadEntrySeconds = 0.5;

    /// <summary><c>LoopingReloadLoopTime</c>, in seconds.</summary>
    public const double LoopingReloadLoopSeconds = 0.5;

    /// <summary><c>LoopingReloadExitTime</c>, in seconds.</summary>
    public const double LoopingReloadExitSeconds = 0.5;

    /// <summary><c>LoopingReloadBaseAmount</c>.</summary>
    public const int LoopingReloadBaseAmount = 1;

    /// <summary><c>BaseBurnRate</c>, in durability a shot from 0 to 1.</summary>
    public const double BurnRate = 0.001;

    /// <summary>Ratio of the burn rate of an upgraded variation of quality 0 (<c>bIsUpgradedVariation</c>).</summary>
    public const double UpgradedBurnRatio = 0.5;

    /// <summary>Ratio of the burn rate of an upgraded variation of a higher quality.</summary>
    public const double UpgradedQualityBurnRatio = 1.428571;

    /// <summary><c>bBlockSprintDuringPrimaryUse</c> (<c>UItemBase</c>).</summary>
    public const bool BlocksSprint = true;

    /// <summary><c>CriticalDamageMultiplier</c> of a <c>UFirearmItem</c>.</summary>
    public const double CriticalDamageMultiplier = 2;

    /// <summary><c>bNoHealthDamageWhileArmored</c>.</summary>
    public const bool SparesHealthWhileShielded = false;

    /// <summary><c>BaseFirePower</c>, in cm/s.</summary>
    public const double FirePower = 50;

    /// <summary><c>BulletRadius</c> of a <c>ULauncherItem</c>, in cm.</summary>
    public const double LaunchedRadius = 20;

    /// <summary><c>BulletMaxRange</c> of a <c>ULauncherItem</c>, in cm.</summary>
    public const double LaunchedMaxRange = 100000;

    /// <summary><c>ProjectileGravityScale</c> of a projectile's movement component.</summary>
    public const double ProjectileGravityScale = 1;

    /// <summary><c>NonArcImpactDamage</c> of a <c>UAntiArcLauncher</c>.</summary>
    public const double DudDamage = 10;

    /// <summary><c>WeaponLoudnessAIPerception</c> of an <c>AWeaponActor</c>.</summary>
    public const string AiLoudness = GameNames.GunshotTags.Medium;
}

/// <summary>
/// The authored values of a shield (armor) item class: its class default object's members, or the script class
/// defaults where it sets none.
/// </summary>
/// <param name="ItemClass">Class path of the shield item, as <see cref="ItemDefinition.ItemClass"/> names it.</param>
/// <param name="MaxArmorHealth">Shield health of a full shield (<c>MaxArmorHealth</c>).</param>
/// <param name="DamageMitigationPerPlate">Fraction of incoming damage the shield absorbs (<c>DamageMitigationPerPlate</c>).</param>
/// <param name="DurabilityLossFromArmorDamage">
/// Durability the shield item loses when its whole shield health is taken (<c>DurabilityLossFromArmorDamage</c>): a hit
/// taking <c>d</c> shield health costs <c>DurabilityLossFromArmorDamage × d / MaxArmorHealth</c> durability.
/// </param>
/// <param name="ArmorZones">The zones of the body the shield covers (<c>ArmorZones</c>), in stored order.</param>
/// <param name="EquipChargeUp">How the shield charges up after it is equipped (<c>EquipChargeUpConfig</c>).</param>
/// <param name="RunSpeedMultiplier">What the shield multiplies its wearer's <c>RunSpeedModifier</c> by; 1 leaves it.</param>
/// <param name="SprintSpeedMultiplier">What the shield multiplies its wearer's <c>SprintSpeedModifier</c> by; 1 leaves it.</param>
/// <param name="AllowMobileRepair">Whether Running Repair lifts the forced walk of shield rechargers with this shield equipped (<c>bAllowMobileRepair</c>).</param>
public sealed record ShieldDefinition(
    string ItemClass,
    double MaxArmorHealth,
    double DamageMitigationPerPlate,
    double DurabilityLossFromArmorDamage,
    IReadOnlyList<ArmorZone> ArmorZones,
    ShieldChargeUp EquipChargeUp,
    double RunSpeedMultiplier,
    double SprintSpeedMultiplier,
    bool AllowMobileRepair = ShieldItemDefaults.AllowMobileRepair);

/// <summary>Shield health given over time (<c>FArmorOverTimeConfig</c>).</summary>
/// <param name="ArmorPerSecond">Shield health given per second (<c>ArmorPerSecond</c>).</param>
/// <param name="ReceivePeriod">Seconds between two gifts (<c>ReceivePeriod</c>).</param>
/// <param name="InitialExtraDelay">Seconds before the first gift (<c>InitialExtraDelay</c>).</param>
public sealed record ShieldChargeUp(double ArmorPerSecond, double ReceivePeriod, double InitialExtraDelay);

/// <summary>A zone of a raider's body a shield can cover (<c>EArmorZone</c>).</summary>
public enum ArmorZone : byte
{
    /// <summary>The head.</summary>
    Head = 0,

    /// <summary>The body.</summary>
    Body = 1,

    /// <summary>The legs.</summary>
    Legs = 2,
}

/// <summary>
/// The class defaults of the armor item script (<c>UArmorItemBase</c>) and its over-time struct that a shield item class
/// whose class default objects set none of them takes.
/// </summary>
public static class ShieldItemDefaults
{
    /// <summary><c>DurabilityLossFromArmorDamage</c>.</summary>
    public const double DurabilityLossFromArmorDamage = 0.2;

    /// <summary><c>ArmorPerSecond</c> of <c>EquipChargeUpConfig</c>.</summary>
    public const double ChargeUpArmorPerSecond = 2;

    /// <summary><c>ReceivePeriod</c> of <c>EquipChargeUpConfig</c>, in seconds.</summary>
    public const double ChargeUpReceivePeriod = 1;

    /// <summary><c>InitialExtraDelay</c> of <c>EquipChargeUpConfig</c>, in seconds.</summary>
    public const double ChargeUpInitialExtraDelay = 1;

    /// <summary><c>ArmorZones</c>: the body only.</summary>
    public static IReadOnlyList<ArmorZone> ArmorZones { get; } = [ArmorZone.Body];

    /// <summary><c>bAllowMobileRepair</c>.</summary>
    public const bool AllowMobileRepair = false;
}

/// <summary>An augment: the loadout frame it gives the raider, its carrying limit and the skills it attaches.</summary>
/// <param name="TechnicalName">Name of the augment's item data asset.</param>
/// <param name="AssetId">The augment's menu asset id (<see cref="ItemDefinition.AssetId"/>).</param>
/// <param name="FrameAssetId">Asset id of the loadout frame it selects.</param>
/// <param name="MaxWeight">Carrying limit while it is equipped (<c>MaxWeight</c>).</param>
public sealed record AugmentDefinition(string TechnicalName, long AssetId, long FrameAssetId, double MaxWeight)
{
    /// <summary>Asset ids of the character skills this augment attaches (<c>AttachedSkills</c>).</summary>
    public IReadOnlyList<long> AttachedSkillAssetIds { get; init; } = [];

    /// <summary>
    /// Menu asset ids of the items built into this augment (<c>IntegratedItems</c>): a raid adds one of each to the auxiliary
    /// slots, in this order.
    /// </summary>
    public IReadOnlyList<long> IntegratedItemAssetIds { get; init; } = [];
}

/// <summary>A loadout frame: the container slots of a raider's equipment, one per container type.</summary>
/// <param name="TechnicalName">Name of the frame's data asset.</param>
/// <param name="AssetId">The frame's asset id.</param>
/// <param name="Containers">Its container slots, in the frame's order.</param>
public sealed record LoadoutFrameDefinition(string TechnicalName, long AssetId, IReadOnlyList<LoadoutFrameContainer> Containers);

/// <summary>A container slot of a loadout frame.</summary>
/// <param name="Type">Container type (<c>EInventoryContainerType</c>); slots of the same type in different frames hold the same equipment.</param>
/// <param name="ContainerSlotAssetId">Asset id of the frame's container slot of that type.</param>
public sealed record LoadoutFrameContainer(int Type, long ContainerSlotAssetId);
