using System.Collections.Immutable;
using System.Text.Json.Serialization;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Game.World;

/// <summary>
/// The loot that lies buried on the maps: raiders find it with a metal detector and dig it up. Its containers are placed by the
/// spawners of free-standing loot containers.
/// </summary>
/// <param name="Containers">The buried containers, ordered by class path (ordinal).</param>
/// <param name="Mine">The mine that can lie at one.</param>
/// <param name="Detectors">The metal detectors, ordered by technical name (ordinal).</param>
public sealed record BuriedLoot(ImmutableArray<BuriedContainer> Containers, StepOnMine Mine, ImmutableArray<MetalDetector> Detectors);

/// <summary>A class of buried container, over what <see cref="LootContainerClass"/> says of it once it is dug up.</summary>
/// <param name="Class">Class path of its Blueprint.</param>
/// <param name="Dig">How a raider digs it up.</param>
/// <param name="Place">Where that is, seen from the container.</param>
/// <param name="KeepsProgress">Whether digging goes on where it last stopped.</param>
/// <param name="TrapChance">Chance that something waits in it, 0 to 1.</param>
/// <param name="Traps">What can wait there.</param>
/// <param name="ItemTable">
/// Name of the value loot table one item is drawn from, which lies on the ground once it is dug up; null for one that is searched
/// like any container.
/// </param>
public sealed record BuriedContainer(
    string Class,
    BunkerInteraction Dig,
    HuskPlace Place,
    bool KeepsProgress,
    double TrapChance,
    ImmutableArray<BuriedTrap> Traps,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ItemTable = null);

/// <summary>What can wait at a buried container: one ARC, or a mine.</summary>
/// <param name="Weight">Its weight among the others.</param>
/// <param name="Enemy">Name of the ARC's enemy type (<see cref="ArcClass.EnemyType"/>); null for the mine.</param>
public sealed record BuriedTrap(double Weight, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Enemy = null);

/// <summary>
/// A mine that counts down once a raider stands on it (<c>AStepOnMine</c>). It can be disarmed meanwhile.
/// </summary>
/// <param name="Class">Class path of its Blueprint.</param>
/// <param name="CountdownSeconds">Seconds until it goes off.</param>
/// <param name="Health">Its health; a hit that takes all of it destroys the mine.</param>
/// <param name="Touch">Where a raider stands on it.</param>
/// <param name="Disarm">How a raider disarms it.</param>
/// <param name="DisarmPlace">Where that is, seen from the mine.</param>
/// <param name="Blast">The sphere its blast reaches.</param>
/// <param name="BlastOffset">Where the blast starts, seen from the mine.</param>
/// <param name="Damage">What the blast does.</param>
public sealed record StepOnMine(
    string Class,
    double CountdownSeconds,
    double Health,
    MineTouch Touch,
    BunkerInteraction Disarm,
    HuskPlace DisarmPlace,
    BlastArea Blast,
    Vector3D BlastOffset,
    ArcAttackDamage Damage);

/// <summary>The upright capsule around a mine that a raider touches by standing on it.</summary>
/// <param name="Center">Its middle, seen from the mine.</param>
/// <param name="Radius">Its radius, in centimetres.</param>
/// <param name="HalfHeight">Half its height with its round ends, in centimetres.</param>
public sealed record MineTouch(Vector3D Center, double Radius, double HalfHeight);

/// <summary>A metal detector: a gadget that beeps faster the nearer something buried is.</summary>
/// <param name="TechnicalName">Its item.</param>
/// <param name="NearRange">Distance at which it has found something, in centimetres.</param>
/// <param name="FarRange">Distance from which it notices something, in centimetres.</param>
/// <param name="ActivationCost">Gadget power that switching it on takes.</param>
/// <param name="PowerPerSecond">Gadget power it takes while it is on.</param>
/// <param name="WearPerUse">Durability it loses each time it is switched on, as a fraction of its maximum.</param>
/// <param name="WearPerSecond">Durability it loses while it is on, a second.</param>
/// <param name="FindsDirection">Whether it also shows which way the find is.</param>
/// <param name="WalkOnPrimaryUse">Whether a raider can only walk while it is on.</param>
public sealed record MetalDetector(
    string TechnicalName,
    double NearRange,
    double FarRange,
    double ActivationCost,
    double PowerPerSecond,
    double WearPerUse,
    double WearPerSecond,
    bool FindsDirection,
    bool WalkOnPrimaryUse);

/// <summary>The state of a mine raiders step on (<c>EStepOnMineState</c>), from which a client shows its light and its sound.</summary>
public enum StepOnMineState : byte
{
    /// <summary>The server has said nothing yet.</summary>
    Uninitialized = 0,

    /// <summary>Nobody has stepped on it.</summary>
    Armed = 1,

    /// <summary>Somebody stands on it, and it counts down.</summary>
    Triggered = 2,

    /// <summary>A raider disarmed it.</summary>
    Disarmed = 3,

    /// <summary>It was shot.</summary>
    Destroyed = 4,

    /// <summary>It went off.</summary>
    Detonated = 5,
}

/// <summary>The classes of buried loot, their components and the script members the tables read.</summary>
public static class BuriedLootClasses
{
    private const string Folder = "/Game/Pioneer/Interactables/LootActivity/";

    /// <summary>Name prefix of the Blueprint packages of buried containers.</summary>
    public const string ContainerPrefix = "BP_BuriedDetectableItem_";

    /// <summary>Whether a class is that of a buried container.</summary>
    /// <param name="classPath">Class path.</param>
    /// <returns>True for a buried container, also with game data that has none.</returns>
    public static bool IsContainer(string classPath)
    {
        ArgumentNullException.ThrowIfNull(classPath);
        return classPath.StartsWith(Folder + ContainerPrefix, StringComparison.Ordinal);
    }

    /// <summary>Package of the Blueprint every buried container derives from.</summary>
    public const string BaseBlueprint = Folder + "BP_BuriedDetectableItemBase";

    /// <summary>Script class of that Blueprint.</summary>
    public const string ScriptActor = "ABuriedDetectableSalvageContainer";

    /// <summary>
    /// Packages of the Blueprints that place buried containers, in snow or not. What one of a map does not set itself is as its
    /// Blueprint has it.
    /// </summary>
    public static IReadOnlyList<string> Spawners { get; } = [$"{Folder}BP_ActorSpawner_BuriedDetectableItem", $"{Folder}BP_ActorSpawner_BuriedDetectableItem_Blizzard"];

    /// <summary>
    /// How far a container comes up when it is dug up, and with it where it is searched, in centimetres. A container that gives
    /// one item stays down.
    /// </summary>
    public const double Depth = 64;

    /// <summary>Name of the interaction that digs a container up.</summary>
    public const string DigInteraction = "DigUpInteractionComponent";

    /// <summary>Class of that interaction.</summary>
    public const string DigInteractionClass = ClassPaths.StandardInteractionComponent;

    /// <summary>Script class of that interaction.</summary>
    public const string DigScriptClass = "UStandardInteractionComponent";

    /// <summary><c>ABuriedDetectableSalvageContainer.bSpawnSingleItem</c>.</summary>
    public const string SingleItem = "bSpawnSingleItem";

    /// <summary><c>ABuriedDetectableSalvageContainer.LootConfig</c>: what a single item is drawn from.</summary>
    public const string LootConfig = "LootConfig";

    /// <summary><c>FLootPlacementHandlerLootConfiguration.ValueLootTablePools</c>.</summary>
    public const string TablePools = "ValueLootTablePools";

    /// <summary>The tables of one of them.</summary>
    public const string PoolTables = "ValueBasedLootTables";

    /// <summary>The table one of those names.</summary>
    public const string PoolTable = "LootTable";

    /// <summary><c>ABuriedDetectableSalvageContainer.TrapChance</c>.</summary>
    public const string TrapChance = "TrapChance";

    /// <summary><see cref="TrapChance"/> when no Blueprint sets it.</summary>
    public const double DefaultTrapChance = 0.05;

    /// <summary><c>ABuriedDetectableSalvageContainer.TrapSpawnList</c>.</summary>
    public const string Traps = "TrapSpawnList";

    /// <summary><c>FBuriedSalvageContainerTrapSpawnData.EnemyToSpawn</c>.</summary>
    public const string TrapEnemy = "EnemyToSpawn";

    /// <summary><c>FBuriedSalvageContainerTrapSpawnData.WorldItemToSpawn</c>.</summary>
    public const string TrapWorldItem = "WorldItemToSpawn";

    /// <summary><c>FBuriedSalvageContainerTrapSpawnData.Weight</c>.</summary>
    public const string TrapWeight = "Weight";

    /// <summary>Tag of what is in a buried suitcase.</summary>
    public const string SuitcaseLoot = "Loot.Activity.BuriedTreasure";
}

/// <summary>The class of the mine raiders step on, its components and the script members the tables read.</summary>
public static class StepOnMineClasses
{
    /// <summary>Package of the Blueprint of the mine buried containers can have.</summary>
    public const string Blueprint = "/Game/Pioneer/Interactables/Mine/BP_StepOnMine_BuriedDetectableItem";

    /// <summary>The state enum (<see cref="StepOnMineState"/>) as replication needs it.</summary>
    public static EnumDefinition StateEnum { get; } = new(EnumPaths.EStepOnMineState, 6, Enum.GetNames<StepOnMineState>());

    /// <summary><c>AStepOnMine.StepOnCountdown</c>.</summary>
    public const string Countdown = "StepOnCountdown";

    /// <summary><see cref="Countdown"/> when no Blueprint sets it, in seconds.</summary>
    public const double DefaultCountdown = 8;

    /// <summary>Name of the mine's health component.</summary>
    public const string HealthComponent = "HealthComponent";

    /// <summary><c>UActorHealthComponent.MaxHealth</c>.</summary>
    public const string MaxHealth = "MaxHealth";

    /// <summary><see cref="MaxHealth"/> when nothing sets it.</summary>
    public const double DefaultHealth = 20;

    /// <summary>Name of the capsule that notices a raider.</summary>
    public const string TouchComponent = "PlayerOverlap";

    /// <summary>Name of the interaction that disarms the mine.</summary>
    public const string DisarmInteraction = "DisarmInteraction";

    /// <summary>Name of the component that hurts those around it.</summary>
    public const string DamageComponent = "DamageApplierComponent";

    /// <summary><c>AMineBase.DamageSoureOffset</c>, as the game spells it.</summary>
    public const string BlastOffset = "DamageSoureOffset";

    /// <summary><c>UPioneerNoAttributeDamageEffect.Damage</c>: the damage of its effect, by type.</summary>
    public const string EffectDamage = "Damage";

    /// <summary>The effect one entry of a component's area effects applies.</summary>
    public const string Effect = "GameplayEffect";

    /// <summary>Name of the mesh the mine shows.</summary>
    public const string Mesh = "Mesh";

    /// <summary>Class of the mesh.</summary>
    public const string MeshClass = ClassPaths.StaticMeshComponent;

    /// <summary>Distance within which a mine is relevant to a player, in centimetres: that of any actor whose class sets none.</summary>
    public const double NetCullDistance = 15000;
}

/// <summary>The script members of a metal detector the tables read, with the script's defaults.</summary>
public static class MetalDetectorDefaults
{
    /// <summary>The script class of a metal detector.</summary>
    public const string ScriptClass = "UMetalDetectorItem";

    /// <summary><c>UMetalDetectorItem.MinDetectionRange</c>, in centimetres.</summary>
    public const double NearRange = 200;

    /// <summary><c>UMetalDetectorItem.MaxDetectionRange</c>, in centimetres.</summary>
    public const double FarRange = 2500;

    /// <summary><c>UGadgetItem.ActivationCost</c>, as a metal detector sets it.</summary>
    public const double ActivationCost = 20;

    /// <summary><c>UGadgetItem.ContinuousCost</c>, as a metal detector sets it.</summary>
    public const double PowerPerSecond = 1.25;

    /// <summary><c>UItemBase.bWalkOnPrimaryUse</c>, as a metal detector sets it.</summary>
    public const bool WalkOnPrimaryUse = true;
}
