using System.Collections.Immutable;
using System.Reflection;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Cosmetics;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Movement;

namespace Ares.Common.GameData;

/// <summary>
/// File names of the global JSON tables (at the root of the game data directory, see <see cref="GameDataFiles"/>) and
/// their row types in <see cref="GameDataJsonContext"/>.
/// </summary>
public static class GameTables
{
    /// <summary>Every table named here; ARES-GameDataExtract writes them all.</summary>
    public static ImmutableArray<string> All { get; } =
        [.. typeof(GameTables).GetFields(BindingFlags.Public | BindingFlags.Static).Where(field => field.IsLiteral).Select(field => (string)field.GetRawConstantValue()!)];

    /// <summary>
    /// The usable-item catalogue (<see cref="ItemDefinition"/>), by usable index: every item data asset of the asset
    /// registry, so the row count is the catalogue's size.
    /// </summary>
    public const string UsableItems = "usable-items.json";

    /// <summary>The item value cache (<see cref="ItemValue"/>), in the cache's order.</summary>
    public const string ItemValues = "item-values.json";

    /// <summary>The display tags of every item with menu metadata that has some (<see cref="ItemDisplayTags"/>), ordered by asset id.</summary>
    public const string ItemDisplayTags = "item-display-tags.json";

    /// <summary>The display name of every item with menu metadata that has one (<see cref="ItemDisplayName"/>), ordered by asset id.</summary>
    public const string ItemDisplayNames = "item-display-names.json";

    /// <summary>
    /// The world item class list (class path strings), in list order: a class's index is its bit in the game state's
    /// preload bitfield.
    /// </summary>
    public const string WorldItemList = "world-item-list.json";

    /// <summary>Every augment (<see cref="AugmentDefinition"/>), by usable index.</summary>
    public const string Augments = "augments.json";

    /// <summary>Every loadout frame (<see cref="LoadoutFrameDefinition"/>), ordered by technical name (ordinal).</summary>
    public const string LoadoutFrames = "loadout-frames.json";

    /// <summary>Every firearm item class (<see cref="FirearmDefinition"/>), ordered by class path (ordinal).</summary>
    public const string Firearms = "firearms.json";

    /// <summary>Every weapon mod item class (<see cref="WeaponModDefinition"/>), ordered by class path (ordinal).</summary>
    public const string WeaponMods = "weapon-mods.json";

    /// <summary>What the spread of every item shares (<see cref="Ares.Structs.Game.Inventory.SpreadSettings"/>), one row.</summary>
    public const string SpreadSettings = "spread-settings.json";

    /// <summary>
    /// Asset names (strings) of the ammunition the character's inventory state counts, in its order: a firearm's
    /// ammunition index is its ammunition's position here, and the reserve array follows the same order. A usable item's
    /// asset name is its technical name; the list also names ammunition that is no usable item (bow arrows).
    /// </summary>
    public const string AmmoTypes = "ammo-types.json";

    /// <summary>Every shield item class (<see cref="ShieldDefinition"/>), ordered by class path (ordinal).</summary>
    public const string Shields = "shields.json";

    /// <summary>Every healing item (<see cref="HealingItemDefinition"/>), ordered by technical name (ordinal).</summary>
    public const string HealingItems = "healing-items.json";

    /// <summary>Every gadget item (<see cref="GadgetItemDefinition"/>), ordered by technical name (ordinal).</summary>
    public const string GadgetItems = "gadget-items.json";

    /// <summary>Every camera raiders take photos with (<see cref="CameraItemDefinition"/>), ordered by technical name (ordinal).</summary>
    public const string Cameras = "cameras.json";

    /// <summary>Every mine that jumps at who comes near (<see cref="JumpMineDefinition"/>), ordered by technical name (ordinal).</summary>
    public const string JumpMines = "jump-mines.json";

    /// <summary>Every barricade raiders put up (<see cref="BarricadeDefinition"/>), ordered by technical name (ordinal).</summary>
    public const string Barricades = "barricades.json";

    /// <summary>Every zipline raiders put up (<see cref="DeployableZiplineDefinition"/>), ordered by technical name (ordinal).</summary>
    public const string DeployableZiplines = "deployable-ziplines.json";

    /// <summary>Every remaining deployable trap (<see cref="DeployableTrapDefinition"/>), ordered by technical name (ordinal).</summary>
    public const string DeployableTraps = "deployable-traps.json";

    /// <summary>Every item raiders bar doors with (<see cref="DoorBlockerDefinition"/>), ordered by technical name (ordinal).</summary>
    public const string DoorBlockers = "door-blockers.json";

    /// <summary>Every throwable item (<see cref="ThrowableDefinition"/>), ordered by technical name (ordinal).</summary>
    public const string Throwables = "throwables.json";

    /// <summary>Every kind of fire on the ground (<see cref="Ares.Structs.Game.World.GroundFireDefinition"/>), ordered by class path (ordinal).</summary>
    public const string GroundFires = "ground-fires.json";

    /// <summary>Every spray that heals (<see cref="HealthSprayDefinition"/>), ordered by technical name (ordinal).</summary>
    public const string HealthSprays = "health-sprays.json";

    /// <summary>Every spray that burns (<see cref="FlameSprayDefinition"/>), ordered by technical name (ordinal).</summary>
    public const string FlameSprays = "flame-sprays.json";

    /// <summary>
    /// Every item that calls a drop out of the sky (<see cref="Ares.Structs.Game.World.EmperorBeaconDefinition"/>), ordered by
    /// technical name (ordinal).
    /// </summary>
    public const string EmperorBeacons = "emperor-beacons.json";

    /// <summary>
    /// Every attack of every melee item and the bash of every gun (<see cref="MeleeAttackDefinition"/>), by the item's usable
    /// index, then in the item's order.
    /// </summary>
    public const string MeleeAttacks = "melee-attacks.json";

    /// <summary>
    /// The body each usable item falls with in the world (<see cref="PickupBody"/>), by usable index; an item without a
    /// pickup mesh, or whose mesh has no collision, has no row.
    /// </summary>
    public const string PickupBodies = "pickup-bodies.json";

    /// <summary>
    /// Every class of objects raiders carry in their hands (<see cref="Ares.Structs.Game.World.CarryableDefinition"/>), ordered
    /// by class path (ordinal).
    /// </summary>
    public const string Carryables = "carryables.json";

    /// <summary>
    /// The kinds of ARC wrecks that spawners put on the maps (<see cref="Ares.Structs.Game.World.CrashedArc"/>), in the order of
    /// <see cref="Ares.Structs.Game.World.CrashedArcClasses.Blueprints"/>. Older data has only Couriers and Probes.
    /// </summary>
    public const string CrashedArcs = "crashed-arcs.json";

    /// <summary>The loot that lies buried on the maps, its mine and the metal detectors (<see cref="Ares.Structs.Game.World.BuriedLoot"/>), one row.</summary>
    public const string BuriedLoot = "buried-loot.json";

    /// <summary>
    /// The kinds of ARC Probes that land during raids (<see cref="Ares.Structs.Game.World.LandedProbe"/>), in the order of
    /// <see cref="Ares.Structs.Game.World.LandedProbeClasses.Blueprints"/>.
    /// </summary>
    public const string LandedProbes = "landed-probes.json";

    /// <summary>
    /// What a ping on an object of each class that has ping information shows (<see cref="Ares.Structs.Game.World.PingInfo"/>),
    /// ordered by class path (ordinal).
    /// </summary>
    public const string PingInfos = "ping-infos.json";

    /// <summary>What a ping on each item shows (<see cref="Ares.Structs.Game.World.ItemPingInfo"/>), ordered by asset id.</summary>
    public const string ItemPingInfos = "item-ping-infos.json";

    /// <summary>
    /// The objects, areas and photo targets the goals of quests can name (<see cref="Ares.Structs.Game.World.QuestTarget"/>), ordered
    /// by name (ordinal).
    /// </summary>
    public const string QuestTargets = "quest-targets.json";

    /// <summary>What the goals of quests can name each ARC by (<see cref="Ares.Structs.Game.World.QuestEnemy"/>), ordered by class path (ordinal).</summary>
    public const string QuestEnemies = "quest-enemies.json";

    /// <summary>The groups of every item that is in one for quests (<see cref="Ares.Structs.Game.World.QuestItemGroups"/>), by usable index.</summary>
    public const string QuestItemGroups = "quest-item-groups.json";

    /// <summary>The classes whose objects count for quests when used (<see cref="Ares.Structs.Game.World.QuestClass"/>), ordered by class path (ordinal).</summary>
    public const string QuestClasses = "quest-classes.json";

    /// <summary>
    /// Menu definitions (<see cref="MenuItem"/>) of every augment and the inventory structures of their loadout
    /// frames and augment slot, ordered by asset id.
    /// </summary>
    public const string MenuAugments = "menu-augments.json";

    /// <summary>Menu definitions (<see cref="MenuItem"/>) of the currency items.</summary>
    public const string MenuCurrency = "menu-currency.json";

    /// <summary>Menu definitions (<see cref="MenuItem"/>) of the gadget items.</summary>
    public const string MenuGadgets = "menu-gadgets.json";

    /// <summary>Menu definitions (<see cref="MenuItem"/>) of the salvage materials, by usable index.</summary>
    public const string MenuSalvage = "menu-salvage.json";

    /// <summary>Menu definitions (<see cref="MenuItem"/>) of the shield items.</summary>
    public const string MenuShields = "menu-shields.json";

    /// <summary>
    /// Menu definitions (<see cref="MenuItem"/>) of the firearm and ammunition items, then the firearms' higher quality levels,
    /// then the firearms' mod slots in slot order.
    /// </summary>
    public const string MenuWeapons = "menu-weapons.json";

    /// <summary>The dodge-roll variants (<see cref="DodgeRollSequence"/>), in <see cref="DodgeRollKind"/> order.</summary>
    public const string DodgeRolls = "dodge-rolls.json";

    /// <summary>
    /// The vault definition sets (<see cref="VaultDefinitionSet"/>), in the order of <see cref="MovementAssets.VaultPackages"/>:
    /// armed, unarmed, armed exhausted, unarmed exhausted.
    /// </summary>
    public const string VaultDefinitions = "vault-definitions.json";

    /// <summary>The levels of an ordinary heavy landing (<see cref="HeavyLandingLevel"/>), lowest fall height first.</summary>
    public const string HeavyLandingLevels = "heavy-landing-levels.json";

    /// <summary>The levels of a heavy landing softened by a recovery roll (<see cref="HeavyLandingLevel"/>), lowest fall height first.</summary>
    public const string RecoveryLandingLevels = "recovery-landing-levels.json";

    /// <summary>The knockback levels (<see cref="KnockbackLevel"/>), in the order the character graph makes their clip nodes.</summary>
    public const string KnockbackLevels = "knockback-levels.json";

    /// <summary>The ram of the Bull Rush skill (<see cref="RamSequence"/>), one row.</summary>
    public const string Ram = "ram.json";

    /// <summary>
    /// The gameplay tags the character graph tracks (strings), in bit order: tag <c>k</c> is bit <c>k % 64</c> of tag
    /// word <c>k / 64</c> (see <see cref="MovementAssets.GraphTagWordBits"/>).
    /// </summary>
    public const string GraphStateTags = "graph-state-tags.json";

    /// <summary>
    /// The character graph's node list (strings): each node's data class, in id order (see
    /// <see cref="CharacterGraphLayout"/>).
    /// </summary>
    public const string CharacterGraph = "character-graph.json";

    /// <summary>
    /// The game's network tag list (strings): every gameplay tag its config files declare and each of their parents, in the
    /// order the engine numbers them, so a tag's position is its network index (see <see cref="GameplayTagTable"/>).
    /// </summary>
    public const string GameplayTags = "gameplay-tags.json";

    /// <summary>The snap hook item's class defaults (<see cref="SnapHookItemDefaults"/>), one row.</summary>
    public const string SnapHookItem = "snap-hook-item.json";

    /// <summary>What every rideable zipline shares (<see cref="Structs.Game.World.ZiplineLineDefaults"/>), one row.</summary>
    public const string ZiplineDefaults = "zipline-defaults.json";

    /// <summary>The sprint burst alpha curve over elapsed seconds (<see cref="WeightedCurveKey"/>), in key order.</summary>
    public const string SprintBurstCurve = "sprint-burst-curve.json";

    /// <summary>The loot container types the game registers (<see cref="LootContainerType"/>), ordered by tag (ordinal).</summary>
    public const string LootContainerTypes = "loot-container-types.json";

    /// <summary>
    /// The loot container classes the container types and the maps name (<see cref="LootContainerClass"/>), ordered by
    /// class path (ordinal). It lists every class that decodes, also those a server does not serve.
    /// </summary>
    public const string LootContainerClasses = "loot-container-classes.json";

    /// <summary>The value loot tables (<see cref="StaticValueLootTable"/>), ordered by package (ordinal).</summary>
    public const string StaticValueLootTables = "static-value-loot-tables.json";

    /// <summary>The skill loot tables (<see cref="SkillLootTable"/>), ordered by package (ordinal).</summary>
    public const string SkillLootTables = "skill-loot-tables.json";

    /// <summary>The lists of the items breaches give (<see cref="BreachItemList"/>), ordered by package (ordinal).</summary>
    public const string BreachItemLists = "breach-item-lists.json";

    /// <summary>
    /// The interaction animation containers that change character movement (<see cref="InteractionAnimationContainer"/>):
    /// those of the character's fallback list and knockout, the door breaches, the elevator buttons and the search
    /// animations of every loot container class that decodes, ordered by the last segment of their path (ordinal).
    /// </summary>
    public const string InteractionAnimationContainers = "interaction-animation-containers.json";

    /// <summary>
    /// The character's fallback interaction animation containers (<see cref="TaggedInteractionAnimationContainer"/>), in
    /// list order: an interaction without a container of its own uses the first entry whose tags it has, else the first.
    /// </summary>
    public const string TaggedInteractionAnimationContainers = "tagged-interaction-animation-containers.json";

    /// <summary>
    /// The interaction animation containers the character graph's interact node supports (<see cref="InteractNodeContainer"/>),
    /// in the node's list order, which numbers its clip nodes.
    /// </summary>
    public const string InteractNodeContainers = "interact-node-containers.json";

    /// <summary>
    /// The damage models of the ARCs the servers spawn (<see cref="ArcDamageModel"/>), ordered by ARC class path (ordinal).
    /// </summary>
    public const string ArcDamageModels = "arc-damage-models.json";

    /// <summary>
    /// The cosmetic items (<see cref="CosmeticItem"/>) of the character visual net registry, ordered by asset id: a row's
    /// position is its net index.
    /// </summary>
    public const string Cosmetics = "cosmetics.json";

    /// <summary>
    /// The weapons of the ARCs the servers spawn that have any (<see cref="ArcWeaponSet"/>), ordered by ARC class path (ordinal).
    /// </summary>
    public const string ArcWeapons = "arc-weapons.json";

    /// <summary>
    /// The explosions of the ARCs the servers spawn that have any (<see cref="ArcExplosionSet"/>), ordered by ARC class path (ordinal).
    /// </summary>
    public const string ArcExplosions = "arc-explosions.json";

    /// <summary>
    /// The flamethrowers of the ARCs the servers spawn that have any (<see cref="ArcFlameSet"/>), ordered by ARC class path (ordinal).
    /// </summary>
    public const string ArcFlames = "arc-flames.json";

    /// <summary>
    /// The lasers of the ARCs the servers spawn that have any (<see cref="ArcLaserSet"/>), ordered by ARC class path (ordinal).
    /// </summary>
    public const string ArcLasers = "arc-lasers.json";

    /// <summary>
    /// The rams of the ARCs the servers spawn that charge at their target (<see cref="ArcRamSet"/>), ordered by ARC class path (ordinal).
    /// </summary>
    public const string ArcRams = "arc-rams.json";

    /// <summary>
    /// The jumps of the ARCs the servers spawn that jump at their target (<see cref="ArcJumpSet"/>), ordered by ARC class path (ordinal).
    /// </summary>
    public const string ArcJumps = "arc-jumps.json";

    /// <summary>
    /// The shrapnel blasts of the ARCs the servers spawn that have any (<see cref="ArcShrapnelSet"/>), ordered by ARC class path (ordinal).
    /// </summary>
    public const string ArcShrapnel = "arc-shrapnel.json";

    /// <summary>
    /// What the ARCs the servers spawn that land use against the people around them, such as mines (<see cref="ArcHazardSet"/>), ordered by
    /// ARC class path (ordinal).
    /// </summary>
    public const string ArcHazards = "arc-hazards.json";

    /// <summary>
    /// The moving bodies and joints of the ARCs the servers spawn that walk on legs (<see cref="ArcWalker"/>), ordered by
    /// ARC class path (ordinal).
    /// </summary>
    public const string ArcWalkers = "arc-walkers.json";

    /// <summary>
    /// The ways of walking the ARCs learned (<see cref="ArcTrainedWalk"/>), ordered by name (ordinal); empty without an older
    /// copy of the game to read them from. The weights of each are in a file of their own (<see cref="ArcTrainedWalk.WeightsFile"/>).
    /// </summary>
    public const string ArcTrainedWalks = "arc-trained-walks.json";

    /// <summary>What the game's ARC spawners can spawn (<see cref="EnemyTable"/>), ordered by name (ordinal).</summary>
    public const string EnemyTables = "enemy-tables.json";

    /// <summary>
    /// What the ARCs the servers spawn take of a raid's spawn budget (<see cref="ArcSpawnCost"/>), ordered by ARC class path (ordinal).
    /// </summary>
    public const string ArcSpawnCosts = "arc-spawn-costs.json";

    /// <summary>The raider character's health settings (<see cref="PlayerHealthDefinition"/>), one row.</summary>
    public const string PlayerHealth = "player-health.json";

    /// <summary>
    /// The raider character's downed and death settings (<see cref="PlayerDownedDefinition"/>): revive time, the downed
    /// effects and what becomes of the items of a dead raider and of one who extracts; one row.
    /// </summary>
    public const string PlayerDowned = "player-downed.json";

    /// <summary>The emotes and the default emote lists (<see cref="EmoteTable"/>), one row.</summary>
    public const string Emotes = "emotes.json";

    /// <summary>The skins of items and the slots that hold them (<see cref="ItemSkinTable"/>), one row.</summary>
    public const string ItemSkins = "item-skins.json";

    /// <summary>The death animation database (<see cref="DeathAnimationTable"/>), one row.</summary>
    public const string DeathAnimations = "death-animations.json";

    /// <summary>The experience item and categories (<see cref="Ares.Structs.Game.Experience.ExperienceAssets"/>), one row.</summary>
    public const string ExperienceAssets = "experience-assets.json";

    /// <summary>The character skills and their effects (<see cref="Ares.Structs.Game.Skills.CharacterSkillDefinition"/>), ordered by name (ordinal).</summary>
    public const string CharacterSkills = "character-skills.json";

    /// <summary>
    /// The raid maps matchmaking knows (<see cref="Structs.Game.World.RaidMap"/>), in <see cref="Structs.Game.GameNames.Maps.All"/> order.
    /// </summary>
    public const string RaidMaps = "raid-maps.json";

    /// <summary>
    /// The round configurations of the map conditions (<see cref="Structs.Game.World.RoundConfiguration"/>), in
    /// <see cref="Structs.Game.World.RoundConfigurationAssets.MapConditions"/> order. Those of regular raids are with each map
    /// (<see cref="MapTables.Rounds"/>).
    /// </summary>
    public const string MapConditions = "map-conditions.json";
}
