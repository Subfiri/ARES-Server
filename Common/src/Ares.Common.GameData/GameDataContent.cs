using System.Collections.Immutable;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Cosmetics;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Experience;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Skills;
using Ares.Structs.Game.World;

namespace Ares.Common.GameData;

/// <summary>
/// The rows of every global table (<see cref="GameTables"/>) and of each map's tables, as read from a game data
/// directory or written by hand for a test. <see cref="GameDataSet.Create"/> checks and indexes them.
/// </summary>
/// <remarks>Each member is named after its table and holds its rows in the table's order.</remarks>
public sealed record GameDataContent
{
    /// <summary><see cref="GameTables.UsableItems"/>.</summary>
    public required ImmutableArray<ItemDefinition> UsableItems { get; init; }

    /// <summary><see cref="GameTables.ItemValues"/>.</summary>
    public ImmutableArray<ItemValue> ItemValues { get; init; } = [];

    /// <summary><see cref="GameTables.ItemDisplayTags"/>.</summary>
    public ImmutableArray<ItemDisplayTags> ItemDisplayTags { get; init; } = [];

    /// <summary><see cref="GameTables.ItemDisplayNames"/>.</summary>
    public ImmutableArray<ItemDisplayName> ItemDisplayNames { get; init; } = [];

    /// <summary><see cref="GameTables.WorldItemList"/>.</summary>
    public ImmutableArray<string> WorldItemList { get; init; } = [];

    /// <summary><see cref="GameTables.Augments"/>.</summary>
    public ImmutableArray<AugmentDefinition> Augments { get; init; } = [];

    /// <summary><see cref="GameTables.LoadoutFrames"/>.</summary>
    public ImmutableArray<LoadoutFrameDefinition> LoadoutFrames { get; init; } = [];

    /// <summary><see cref="GameTables.Firearms"/>.</summary>
    public ImmutableArray<FirearmDefinition> Firearms { get; init; } = [];

    /// <summary><see cref="GameTables.WeaponMods"/>.</summary>
    public ImmutableArray<WeaponModDefinition> WeaponMods { get; init; } = [];

    /// <summary>The one row of <see cref="GameTables.SpreadSettings"/>.</summary>
    public required SpreadSettings SpreadSettings { get; init; }

    /// <summary><see cref="GameTables.AmmoTypes"/>.</summary>
    public ImmutableArray<string> AmmoTypes { get; init; } = [];

    /// <summary><see cref="GameTables.Shields"/>.</summary>
    public ImmutableArray<ShieldDefinition> Shields { get; init; } = [];

    /// <summary><see cref="GameTables.HealingItems"/>.</summary>
    public ImmutableArray<HealingItemDefinition> HealingItems { get; init; } = [];

    /// <summary><see cref="GameTables.GadgetItems"/>, empty when the table is missing.</summary>
    public ImmutableArray<GadgetItemDefinition> GadgetItems { get; init; } = [];

    /// <summary><see cref="GameTables.Cameras"/>, empty when the table is missing: no photo can be taken then.</summary>
    public ImmutableArray<CameraItemDefinition> Cameras { get; init; } = [];

    /// <summary><see cref="GameTables.JumpMines"/>, empty when the table is missing: no mine can be put down then.</summary>
    public ImmutableArray<JumpMineDefinition> JumpMines { get; init; } = [];

    /// <summary><see cref="GameTables.Barricades"/>, empty when the table is missing: no barricade can be put up then.</summary>
    public ImmutableArray<BarricadeDefinition> Barricades { get; init; } = [];

    /// <summary><see cref="GameTables.DeployableZiplines"/>, empty when the table is missing: no zipline can be put up then.</summary>
    public ImmutableArray<DeployableZiplineDefinition> DeployableZiplines { get; init; } = [];

    /// <summary><see cref="GameTables.DeployableTraps"/>, empty when the table is missing: no extracted deployable trap definitions are loaded then.</summary>
    public ImmutableArray<DeployableTrapDefinition> DeployableTraps { get; init; } = [];

    /// <summary><see cref="GameTables.DoorBlockers"/>, empty when the table is missing: no door can be barred then.</summary>
    public ImmutableArray<DoorBlockerDefinition> DoorBlockers { get; init; } = [];

    /// <summary><see cref="GameTables.Throwables"/>, empty when the table is missing: no extracted throwable definitions are loaded then.</summary>
    public ImmutableArray<ThrowableDefinition> Throwables { get; init; } = [];

    /// <summary><see cref="GameTables.GroundFires"/>, empty when the table is missing: nothing raiders use leaves a fire then.</summary>
    public ImmutableArray<GroundFireDefinition> GroundFires { get; init; } = [];

    /// <summary><see cref="GameTables.HealthSprays"/>, empty when the table is missing: such sprays can only be carried then.</summary>
    public ImmutableArray<HealthSprayDefinition> HealthSprays { get; init; } = [];

    /// <summary><see cref="GameTables.FlameSprays"/>, empty when the table is missing: such sprays can only be carried then.</summary>
    public ImmutableArray<FlameSprayDefinition> FlameSprays { get; init; } = [];

    /// <summary><see cref="GameTables.EmperorBeacons"/>, empty when the table is missing: no drop can be called then.</summary>
    public ImmutableArray<EmperorBeaconDefinition> EmperorBeacons { get; init; } = [];

    /// <summary><see cref="GameTables.MeleeAttacks"/>.</summary>
    public ImmutableArray<MeleeAttackDefinition> MeleeAttacks { get; init; } = [];

    /// <summary><see cref="GameTables.PickupBodies"/>, empty when the table is missing.</summary>
    public ImmutableArray<PickupBody> PickupBodies { get; init; } = [];

    /// <summary><see cref="GameTables.Carryables"/>, empty when the table is missing. Data with maps has to have it.</summary>
    public ImmutableArray<CarryableDefinition> Carryables { get; init; } = [];

    /// <summary><see cref="GameTables.CrashedArcs"/>, empty when the table is missing: the maps then have no crashed ARCs.</summary>
    public ImmutableArray<CrashedArc> CrashedArcs { get; init; } = [];

    /// <summary><see cref="GameTables.LandedProbes"/>, empty when the table is missing: no ARC Probes land during raids then.</summary>
    public ImmutableArray<LandedProbe> LandedProbes { get; init; } = [];

    /// <summary><see cref="GameTables.BuriedLoot"/>, null when the table is missing: nothing is buried then.</summary>
    public BuriedLoot? BuriedLoot { get; init; }

    /// <summary><see cref="GameTables.PingInfos"/>, empty when the table is missing: pings then have no name or icon of their target.</summary>
    public ImmutableArray<PingInfo> PingInfos { get; init; } = [];

    /// <summary><see cref="GameTables.ItemPingInfos"/>, empty when the table is missing: pings on items then have no name or icon.</summary>
    public ImmutableArray<ItemPingInfo> ItemPingInfos { get; init; } = [];

    /// <summary><see cref="GameTables.QuestTargets"/>, empty when the table is missing.</summary>
    public ImmutableArray<QuestTarget> QuestTargets { get; init; } = [];

    /// <summary><see cref="GameTables.QuestEnemies"/>, empty when the table is missing.</summary>
    public ImmutableArray<QuestEnemy> QuestEnemies { get; init; } = [];

    /// <summary><see cref="GameTables.QuestItemGroups"/>, empty when the table is missing.</summary>
    public ImmutableArray<QuestItemGroups> QuestItemGroups { get; init; } = [];

    /// <summary><see cref="GameTables.QuestClasses"/>, empty when the table is missing.</summary>
    public ImmutableArray<QuestClass> QuestClasses { get; init; } = [];

    /// <summary><see cref="GameTables.MenuAugments"/>.</summary>
    public ImmutableArray<MenuItem> MenuAugments { get; init; } = [];

    /// <summary><see cref="GameTables.MenuCurrency"/>.</summary>
    public ImmutableArray<MenuItem> MenuCurrency { get; init; } = [];

    /// <summary><see cref="GameTables.MenuGadgets"/>.</summary>
    public ImmutableArray<MenuItem> MenuGadgets { get; init; } = [];

    /// <summary><see cref="GameTables.MenuSalvage"/>.</summary>
    public ImmutableArray<MenuItem> MenuSalvage { get; init; } = [];

    /// <summary><see cref="GameTables.MenuShields"/>.</summary>
    public ImmutableArray<MenuItem> MenuShields { get; init; } = [];

    /// <summary><see cref="GameTables.MenuWeapons"/>.</summary>
    public ImmutableArray<MenuItem> MenuWeapons { get; init; } = [];

    /// <summary><see cref="GameTables.DodgeRolls"/>, one row per <see cref="DodgeRollKind"/>.</summary>
    public required ImmutableArray<DodgeRollSequence> DodgeRolls { get; init; }

    /// <summary><see cref="GameTables.VaultDefinitions"/>, the four sets of <see cref="MovementAssets.VaultPackages"/>.</summary>
    public required ImmutableArray<VaultDefinitionSet> VaultDefinitions { get; init; }

    /// <summary><see cref="GameTables.HeavyLandingLevels"/>.</summary>
    public ImmutableArray<HeavyLandingLevel> HeavyLandingLevels { get; init; } = [];

    /// <summary><see cref="GameTables.RecoveryLandingLevels"/>.</summary>
    public ImmutableArray<HeavyLandingLevel> RecoveryLandingLevels { get; init; } = [];

    /// <summary><see cref="GameTables.KnockbackLevels"/>, empty when the table is missing.</summary>
    public ImmutableArray<KnockbackLevel> KnockbackLevels { get; init; } = [];

    /// <summary>The one row of <see cref="GameTables.Ram"/>, null when the table is missing.</summary>
    public RamSequence? Ram { get; init; }

    /// <summary><see cref="GameTables.GraphStateTags"/>.</summary>
    public ImmutableArray<string> GraphStateTags { get; init; } = [];

    /// <summary><see cref="GameTables.CharacterGraph"/>.</summary>
    public ImmutableArray<string> CharacterGraph { get; init; } = [];

    /// <summary><see cref="GameTables.RaidMaps"/>.</summary>
    public ImmutableArray<RaidMap> RaidMaps { get; init; } = [];

    /// <summary><see cref="GameTables.MapConditions"/>, empty when the table is missing.</summary>
    public ImmutableArray<RoundConfiguration> MapConditions { get; init; } = [];

    /// <summary><see cref="GameTables.GameplayTags"/>.</summary>
    public ImmutableArray<string> GameplayTags { get; init; } = [];

    /// <summary>The one row of <see cref="GameTables.SnapHookItem"/>.</summary>
    public required SnapHookItemDefaults SnapHookItem { get; init; }

    /// <summary>The one row of <see cref="GameTables.ZiplineDefaults"/>.</summary>
    public required ZiplineLineDefaults ZiplineDefaults { get; init; }

    /// <summary><see cref="GameTables.SprintBurstCurve"/>.</summary>
    public ImmutableArray<WeightedCurveKey> SprintBurstCurve { get; init; } = [];

    /// <summary><see cref="GameTables.LootContainerTypes"/>.</summary>
    public ImmutableArray<LootContainerType> LootContainerTypes { get; init; } = [];

    /// <summary><see cref="GameTables.LootContainerClasses"/>.</summary>
    public ImmutableArray<LootContainerClass> LootContainerClasses { get; init; } = [];

    /// <summary><see cref="GameTables.StaticValueLootTables"/>.</summary>
    public ImmutableArray<StaticValueLootTable> StaticValueLootTables { get; init; } = [];

    /// <summary><see cref="GameTables.SkillLootTables"/>.</summary>
    public ImmutableArray<SkillLootTable> SkillLootTables { get; init; } = [];

    /// <summary><see cref="GameTables.BreachItemLists"/>.</summary>
    public ImmutableArray<BreachItemList> BreachItemLists { get; init; } = [];

    /// <summary><see cref="GameTables.InteractionAnimationContainers"/>.</summary>
    public ImmutableArray<InteractionAnimationContainer> InteractionAnimationContainers { get; init; } = [];

    /// <summary><see cref="GameTables.TaggedInteractionAnimationContainers"/>.</summary>
    public ImmutableArray<TaggedInteractionAnimationContainer> TaggedInteractionAnimationContainers { get; init; } = [];

    /// <summary><see cref="GameTables.InteractNodeContainers"/>.</summary>
    public ImmutableArray<InteractNodeContainer> InteractNodeContainers { get; init; } = [];

    /// <summary><see cref="GameTables.ArcDamageModels"/>.</summary>
    public ImmutableArray<ArcDamageModel> ArcDamageModels { get; init; } = [];

    /// <summary><see cref="GameTables.Cosmetics"/>.</summary>
    public ImmutableArray<CosmeticItem> Cosmetics { get; init; } = [];

    /// <summary><see cref="GameTables.ArcWeapons"/>.</summary>
    public ImmutableArray<ArcWeaponSet> ArcWeapons { get; init; } = [];

    /// <summary><see cref="GameTables.ArcExplosions"/>.</summary>
    public ImmutableArray<ArcExplosionSet> ArcExplosions { get; init; } = [];

    /// <summary><see cref="GameTables.ArcFlames"/>.</summary>
    public ImmutableArray<ArcFlameSet> ArcFlames { get; init; } = [];

    /// <summary><see cref="GameTables.ArcLasers"/>; empty for game data extracted by a version without it.</summary>
    public ImmutableArray<ArcLaserSet> ArcLasers { get; init; } = [];

    /// <summary><see cref="GameTables.ArcRams"/>.</summary>
    public ImmutableArray<ArcRamSet> ArcRams { get; init; } = [];

    /// <summary><see cref="GameTables.ArcJumps"/>.</summary>
    public ImmutableArray<ArcJumpSet> ArcJumps { get; init; } = [];

    /// <summary><see cref="GameTables.ArcShrapnel"/>.</summary>
    public ImmutableArray<ArcShrapnelSet> ArcShrapnel { get; init; } = [];

    /// <summary><see cref="GameTables.ArcHazards"/>; empty for a folder extracted before there were any.</summary>
    public ImmutableArray<ArcHazardSet> ArcHazards { get; init; } = [];

    /// <summary><see cref="GameTables.ArcWalkers"/>; empty for a folder extracted before there were any.</summary>
    public ImmutableArray<ArcWalker> ArcWalkers { get; init; } = [];

    /// <summary><see cref="GameTables.ArcTrainedWalks"/>; empty for a folder extracted before there were any.</summary>
    public ImmutableArray<ArcTrainedWalk> ArcTrainedWalks { get; init; } = [];

    /// <summary><see cref="GameTables.EnemyTables"/>.</summary>
    public ImmutableArray<EnemyTable> EnemyTables { get; init; } = [];

    /// <summary><see cref="GameTables.ArcSpawnCosts"/>.</summary>
    public ImmutableArray<ArcSpawnCost> ArcSpawnCosts { get; init; } = [];

    /// <summary>The one row of <see cref="GameTables.PlayerHealth"/>.</summary>
    public required PlayerHealthDefinition PlayerHealth { get; init; }

    /// <summary>The one row of <see cref="GameTables.PlayerDowned"/>.</summary>
    public required PlayerDownedDefinition PlayerDowned { get; init; }

    /// <summary>The one row of <see cref="GameTables.Emotes"/>.</summary>
    public required EmoteTable Emotes { get; init; }

    /// <summary>The one row of <see cref="GameTables.ItemSkins"/>, empty for a folder extracted before there were any.</summary>
    public ItemSkinTable ItemSkins { get; init; } = ItemSkinTable.Empty;

    /// <summary>The one row of <see cref="GameTables.ExperienceAssets"/>.</summary>
    public required ExperienceAssets Experience { get; init; }

    /// <summary><see cref="GameTables.CharacterSkills"/>.</summary>
    public required ImmutableArray<CharacterSkillDefinition> CharacterSkills { get; init; }

    /// <summary>The one row of <see cref="GameTables.DeathAnimations"/>, empty when the table is missing.</summary>
    public DeathAnimationTable DeathAnimations { get; init; } = DeathAnimationTable.Empty;

    /// <summary>The tables of each loaded map.</summary>
    public ImmutableArray<MapContent> Maps { get; init; } = [];

    /// <summary>World names of the maps the game data has that were left out (<see cref="MapSelection"/>).</summary>
    public ImmutableArray<string> LeftOutMaps { get; init; } = [];

    /// <summary>World names of the maps that were not loaded: <see cref="LeftOutMaps"/>, and the raid maps the game data does not have.</summary>
    public ImmutableArray<string> OtherMaps { get; init; } = [];
}
