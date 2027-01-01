using System.Collections.Immutable;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;

namespace Ares.Structs.Game.World;

/// <summary>
/// What only the onboarding raid has: what a player starts it with, where they come back, the door they are robbed at, the
/// ARCs that come for them and the raider on the roof. Its containers, extraction point, playable area and spline paths are in
/// the tables that raid maps have too. All places are in the world, where the map's first copy puts them.
/// </summary>
/// <param name="StartingItems">The items a player starts with, in the game's order.</param>
/// <param name="Look">What a player looks like, whatever they wear elsewhere.</param>
/// <param name="RespawnSeconds">Seconds from going down until the player is back at their last checkpoint.</param>
/// <param name="Checkpoints">The checkpoints, ordered by actor name (ordinal). Before the first one a player comes back at the player start.</param>
/// <param name="Ambush">The door the player is robbed at.</param>
/// <param name="Spawners">What brings ARCs, ordered by actor name (ordinal).</param>
/// <param name="Raider">The raider on the roof.</param>
/// <param name="Pickups">The items that lie on the ground, ordered by actor name (ordinal).</param>
public sealed record OnboardingRaid(
    ImmutableArray<StartingItem> StartingItems,
    OnboardingLook Look,
    double RespawnSeconds,
    ImmutableArray<OnboardingCheckpoint> Checkpoints,
    AmbushDoor Ambush,
    ImmutableArray<OnboardingSpawner> Spawners,
    RooftopRaider Raider,
    ImmutableArray<PlacedPickup> Pickups);

/// <summary>Items a player starts a raid with.</summary>
/// <param name="DataAsset">The item's data asset (<see cref="Inventory.ItemDefinition.DataAsset"/>).</param>
/// <param name="Amount">How many.</param>
/// <param name="Durability">Durability, as a fraction.</param>
/// <param name="Quality">Quality level, from 0.</param>
public sealed record StartingItem(string DataAsset, int Amount, double Durability, int Quality);

/// <summary>The character parts everyone wears in the onboarding raid, by data asset path.</summary>
/// <param name="Skin">The parts of the outfit.</param>
/// <param name="BackpackFrame">The parts of the backpack's frame.</param>
/// <param name="BackpackContainer">The parts of the backpack's container.</param>
public sealed record OnboardingLook(ImmutableArray<string> Skin, ImmutableArray<string> BackpackFrame, ImmutableArray<string> BackpackContainer);

/// <summary>A checkpoint: who walks into its box comes back at its respawn point from then on.</summary>
/// <param name="Actor">Actor name of the checkpoint.</param>
/// <param name="Box">Its box.</param>
/// <param name="FirstTimeOnly">Whether it counts only the first time a player walks in, so that nobody goes back to it.</param>
/// <param name="RespawnLocation">Where the player comes back.</param>
/// <param name="RespawnRotation">Where the player then looks.</param>
public sealed record OnboardingCheckpoint(string Actor, TriggerBox Box, bool FirstTimeOnly, Vector3D RespawnLocation, Rotator RespawnRotation);

/// <summary>
/// The barricaded door of the ambush. Once breached it stays for <paramref name="Seconds"/>, then the door is gone and what
/// blocks the way behind it has moved up by <paramref name="Rise"/>.
/// </summary>
/// <param name="Cell">Level of both actors.</param>
/// <param name="Actor">Actor name of the door, which the map's doors list too (<see cref="DoorPlacement"/>).</param>
/// <param name="Breach">The breach: how long it is held and the animation.</param>
/// <param name="KeepsHoldProgress">Whether a player who lets go of the breach goes on from there the next time.</param>
/// <param name="Seconds">Seconds from the breach until the way is free.</param>
/// <param name="Blocker">Actor name of what blocks the way.</param>
/// <param name="BlockerLocation">Where it stands until then.</param>
/// <param name="BlockerRotation">Its rotation, in degrees.</param>
/// <param name="Rise">How far up it goes, in centimetres.</param>
public sealed record AmbushDoor(
    string Cell,
    string Actor,
    BunkerInteraction Breach,
    bool KeepsHoldProgress,
    double Seconds,
    string Blocker,
    Vector3D BlockerLocation,
    Rotator BlockerRotation,
    double Rise);

/// <summary>What brings ARCs once in the onboarding raid.</summary>
/// <param name="Actor">
/// Actor name: a spawner of its own, or the extraction point (<see cref="ExtractionPointPlacement.Actor"/>), which brings them when it is
/// called.
/// </param>
/// <param name="Triggers">The boxes a player walks into to set it off; none on the extraction point.</param>
/// <param name="DelaySeconds">Seconds from then until the ARCs come.</param>
/// <param name="Location">Where they appear.</param>
/// <param name="EnemyTable">Name of the enemy group table they are drawn from (<see cref="Enemies.EnemyTable"/>).</param>
/// <param name="ReinforcementTable">Name of the enemy group table one of them can call others in from; null when none can.</param>
/// <param name="Path">Name of the spline path they patrol (<see cref="SplinePathPlacement.Name"/>).</param>
public sealed record OnboardingSpawner(
    string Actor,
    ImmutableArray<TriggerBox> Triggers,
    double DelaySeconds,
    Vector3D Location,
    string EnemyTable,
    string? ReinforcementTable,
    string Path);

/// <summary>
/// The raider on the roof. Walking into one of its boxes or shooting it wakes it: it shoots at the player, and when it still
/// lives after <paramref name="HelpSeconds"/> a scene that each client plays by itself kills it.
/// </summary>
/// <param name="Cell">Level that places it.</param>
/// <param name="Actor">Actor name.</param>
/// <param name="Blueprint">Its Blueprint.</param>
/// <param name="Location">Where it stands.</param>
/// <param name="Rotation">Its rotation, in degrees.</param>
/// <param name="Triggers">The boxes that wake it.</param>
/// <param name="Health">Its health.</param>
/// <param name="Weapon">Data asset of its weapon (<see cref="Inventory.ItemDefinition.DataAsset"/>).</param>
/// <param name="WeaponDamage">Damage of a shot that hits.</param>
/// <param name="Accuracy">Chance that a shot hits, from 0 to 1.</param>
/// <param name="MostHits">How often it hits the player at most.</param>
/// <param name="FirstShotSeconds">Seconds from waking until it can shoot.</param>
/// <param name="HelpSeconds">Seconds from waking until the scene that kills it.</param>
/// <param name="DeathSeconds">Seconds from the start of that scene until it is dead.</param>
/// <param name="MuzzleHeight">How far above <paramref name="Location"/> its shots come from, in centimetres.</param>
public sealed record RooftopRaider(
    string Cell,
    string Actor,
    ArchetypeClass Blueprint,
    Vector3D Location,
    Rotator Rotation,
    ImmutableArray<TriggerBox> Triggers,
    double Health,
    string Weapon,
    double WeaponDamage,
    double Accuracy,
    int MostHits,
    double FirstShotSeconds,
    double HelpSeconds,
    double DeathSeconds,
    double MuzzleHeight);

/// <summary>An item the map places on the ground.</summary>
/// <param name="Cell">Level that places it.</param>
/// <param name="Actor">Actor name.</param>
/// <param name="Location">Where it lies.</param>
/// <param name="Rotation">Its rotation, in degrees.</param>
/// <param name="DataAsset">The item's data asset (<see cref="Inventory.ItemDefinition.DataAsset"/>).</param>
/// <param name="Amount">How many.</param>
public sealed record PlacedPickup(string Cell, string Actor, Vector3D Location, Rotator Rotation, string DataAsset, int Amount);

/// <summary>The classes and script members the onboarding raid is read from, and the values its scripts keep to themselves.</summary>
public static class OnboardingClasses
{
    /// <summary>
    /// Tags of what is inside the containers of the raid's map: the backpacks (each has one of its own below it), the downed raider, the
    /// medical bag, the container to breach and the torch ginger.
    /// </summary>
    public static IReadOnlyList<string> LootTypes { get; } =
    [
        "Loot.Container.OnboardingBackpack", "Loot.Container.OnboardingDownedRaider", "Loot.Container.OnboardingMedicalBag",
        "Loot.Container.OnboardingTutorialContainer", "Loot.Container.TorchGinger",
    ];

    /// <summary>Script class of the checkpoints.</summary>
    public const string Checkpoint = "/Script/Angelscript.PioneerCheckpointVolume";

    /// <summary><c>APioneerCheckpointVolume.TriggerVolume</c>: the checkpoint's box component.</summary>
    public const string CheckpointBox = "TriggerVolume";

    /// <summary>Class default of <see cref="CheckpointBox"/>, which has the size of every box component's class default.</summary>
    public const string CheckpointBoxDefault = "/Script/Angelscript.Default__PioneerCheckpointVolume:TriggerVolume";

    /// <summary><c>APioneerCheckpointVolume.RespawnPoint</c>: the respawn point actor.</summary>
    public const string RespawnPoint = "RespawnPoint";

    /// <summary>Root component of a respawn point.</summary>
    public const string RespawnRoot = "Root";

    /// <summary>Class of <see cref="RespawnRoot"/>.</summary>
    public const string RespawnComponent = "/Script/Angelscript.PioneerRespawnPointComponent";

    /// <summary><c>APioneerCheckpointVolume.bOnlySetRespawnPointFirstTime</c>, true unless an object says otherwise.</summary>
    public const string FirstTimeOnly = "bOnlySetRespawnPointFirstTime";

    /// <summary>Seconds a player who went down stays down (<c>APioneerGameModeOnboarding</c>).</summary>
    public const double RespawnSeconds = 3.5;

    /// <summary><c>APioneerGameModeOnboarding.StartingItemListDataAsset</c>: the list of starting items.</summary>
    public const string StartingItemList = "StartingItemListDataAsset";

    /// <summary><c>UItemListDataAsset.Items</c>.</summary>
    public const string ListItems = "Items";

    /// <summary><c>FItemListItem.ItemDataAsset</c>.</summary>
    public const string ListItem = "ItemDataAsset";

    /// <summary><c>FItemListItem.Amount</c>, also <c>FPickupItem.Amount</c>.</summary>
    public const string Amount = "Amount";

    /// <summary><c>FItemListItem.Durability</c>.</summary>
    public const string Durability = "Durability";

    /// <summary><c>FItemListItem.QualityLevel</c>.</summary>
    public const string Quality = "QualityLevel";

    /// <summary>Game mode member that holds the parts of the outfit.</summary>
    public const string SkinParts = "OnboardingPlayerSkinParts";

    /// <summary>Game mode member that holds the parts of the backpack's frame.</summary>
    public const string BackpackFrameParts = "OnboardingPlayerBackpackFrameParts";

    /// <summary>Game mode member that holds the parts of the backpack's container.</summary>
    public const string BackpackContainerParts = "OnboardingPlayerBackpackContainerParts";

    /// <summary>Blueprint of the door of the ambush.</summary>
    public const string AmbushDoor = GameplayFolder + "BP_InteractiveDoor_Onboarding";

    /// <summary>Its member that names what blocks the way behind it.</summary>
    public const string Blocker = "BlockedDoorRef";

    /// <summary>Blueprint of <see cref="Blocker"/>.</summary>
    public const string BlockerBlueprint = GameplayFolder + "BP_BlockedDoor_Onboarding";

    /// <summary>Root component of <see cref="Blocker"/>.</summary>
    public const string BlockerRoot = "DefaultSceneRoot";

    /// <summary>What each blow of the ambush takes of the health the player has left then, in the order they land.</summary>
    public static ImmutableArray<double> AmbushBlows { get; } = [0.2, 0.3, 0.65, 0.3];

    /// <summary>Seconds from the breach until the door is gone and the way behind it free.</summary>
    public const double AmbushSeconds = 14;

    /// <summary>How far up what blocks the way goes then, in centimetres.</summary>
    public const double BlockerRise = 800;

    /// <summary>Blueprint of the spawner that players walk into.</summary>
    public const string Spawner = GameplayFolder + "BP_EnemySpawner_Onboarding";

    /// <summary>Root component of <see cref="Spawner"/>.</summary>
    public const string SpawnerRoot = "DefaultSceneRoot";

    /// <summary>
    /// Enemy type of the Snitch the elevator brings. It is one of its own only for its health, its loot and the table it calls others in
    /// from.
    /// </summary>
    public const string SnitchType = "DA_EnemyType_SnitchDrone_Onboarding";

    /// <summary>The component of a spawner and of the elevator that brings the ARCs.</summary>
    public const string SpawnComponent = "SpawnEnemySequenceComponent";

    /// <summary>
    /// Where the ARCs of a spawner or of the elevator come. The spawner adds it to its own place, but the elevator subtracts it
    /// from its own.
    /// </summary>
    public const string SpawnLocation = "SpawnLocation";

    /// <summary>Member of the elevator: seconds from the call until the ARCs come.</summary>
    public const string SpawnDelay = "EnemySpawnOffset";

    /// <summary><c>FWavespawnerConfig.bUseSplineForWave</c>: whether the ARCs patrol a path.</summary>
    public const string UsesPath = "bUseSplineForWave";

    /// <summary><c>FWavespawnerConfig.SplinePath</c>: that path.</summary>
    public const string Path = "SplinePath";

    /// <summary>The handle of an ability (<c>FGameplayAbilitySpecHandle</c>), which the elevator has a member of: its number.</summary>
    public static StructSchema AbilityHandle { get; } = new("GameplayAbilitySpecHandle", [new PropertyField("Handle", PropertyType.Int32)]);

    private const string GameplayFolder = "/Game/Pioneer/Maps/Onboarding/Gameplay/";
}

/// <summary>Members of the ARC classes that tell which others they call in.</summary>
public static class ReinforcementMembers
{
    /// <summary><c>FEnemyGroupKind.EnemyType</c>'s asset names the ARC class in this member.</summary>
    public const string EnemyClass = "EnemyTypeClass";

    /// <summary>The component of an ARC class with its capabilities.</summary>
    public const string CapabilityService = "CapabilityService";

    /// <summary>Its list of them.</summary>
    public const string Capabilities = "CapabilityDefinitions";

    /// <summary>The ability a capability runs.</summary>
    public const string Ability = "GrantedAbilityType";

    /// <summary><c>UPioneerAirStrikeAbility.EnemyTable</c>: the enemy group table the called ARCs are drawn from.</summary>
    public const string EnemyTable = "EnemyTable";
}

/// <summary>The raider on the roof (<c>AWorldNPC</c>): its Blueprint, its members and their class defaults.</summary>
public static class RooftopRaiderClasses
{
    /// <summary>Package of the Blueprint.</summary>
    public const string Package = "/Game/Pioneer/Characters/Avatar/Animations/Cinematics/BackgroundCharacters/Characters/BP_Onboarding_RooftopRaider";

    /// <summary>The Blueprint.</summary>
    public static ArchetypeClass Blueprint { get; } = new(Package + ".BP_Onboarding_RooftopRaider_C", Package + ".Default__BP_Onboarding_RooftopRaider_C");

    /// <summary>Root component.</summary>
    public const string Root = "SceneRoot";

    /// <summary>The component with its health.</summary>
    public const string Health = "HealthComponent";

    /// <summary><c>UActorHealthComponent.MaxHealth</c>.</summary>
    public const string MaxHealth = "MaxHealth";

    /// <summary>Data asset of its weapon.</summary>
    public const string Weapon = "WeaponToSpawn";

    /// <summary>Damage of a shot that hits.</summary>
    public const string WeaponDamage = "WeaponDamage";

    /// <summary>Default of <see cref="WeaponDamage"/>.</summary>
    public const double DefaultWeaponDamage = 15;

    /// <summary>Chance that a shot hits.</summary>
    public const string Accuracy = "Accuracy";

    /// <summary>Default of <see cref="Accuracy"/>.</summary>
    public const double DefaultAccuracy = 0.5;

    /// <summary>How often it hits the player at most.</summary>
    public const string MostHits = "NumberOfAllowedPlayerHits";

    /// <summary>Default of <see cref="MostHits"/>.</summary>
    public const int DefaultMostHits = 3;

    /// <summary>Seconds from waking until the scene that kills it.</summary>
    public const string HelpSeconds = "TimeBeforeSecondaryEventIfAlive";

    /// <summary>Default of <see cref="HelpSeconds"/>.</summary>
    public const double DefaultHelpSeconds = 12;

    /// <summary>Seconds from the start of that scene until it is dead.</summary>
    public const string DeathSeconds = "TimeBeforeForcedDeathInSecondaryEvent";

    /// <summary>Default of <see cref="DeathSeconds"/>.</summary>
    public const double DefaultDeathSeconds = 3.3;

    /// <summary>Seconds from waking until it can shoot. Not a reflected member.</summary>
    public const double FirstShotSeconds = 3.2;

    /// <summary>How far above its place its shots come from, in centimetres.</summary>
    public const double MuzzleHeight = 66;
}

/// <summary>The items a map places on the ground (<c>APickup</c>).</summary>
public static class PlacedPickupClasses
{
    /// <summary>Blueprint of the placed ones.</summary>
    public const string Blueprint = "/Game/Pioneer/Items/BP_Placeable_Pickup";

    /// <summary><c>APickup.RootCollider</c>: the root component.</summary>
    public const string Root = "RootCollider";

    /// <summary><c>APickup.DefaultPickupDataAsset</c>: the item's data asset.</summary>
    public const string DataAsset = "DefaultPickupDataAsset";

    /// <summary><c>APickup.SpawnItems</c>: the items it holds.</summary>
    public const string Items = "SpawnItems";

    /// <summary>Script type name of the stack a pickup replicates, which is stored before <see cref="Items"/>.</summary>
    public const string StackName = "FBBItemContainerItem";

    /// <summary>That stack, up to its amount; the members after it are never stored.</summary>
    public static StructSchema Stack { get; } = new("BBItemContainerItem",
    [
        new PropertyField("DataAssetIndex", PropertyType.UInt16),
        new PropertyField("Quality", PropertyType.Int8),
        new PropertyField("Amount", PropertyType.StructOf(new StructSchema("ABInt",
        [
            new PropertyField("Quantization", PropertyType.StructOf(StructSchema.UnknownStruct("ABIntQuantization"))),
            new PropertyField("Value", PropertyType.Int32),
        ]))),
    ]);
}
