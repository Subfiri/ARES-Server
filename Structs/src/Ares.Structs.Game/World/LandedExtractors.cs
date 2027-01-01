using System.Collections.Immutable;
using System.Text.Json.Serialization;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Physics;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Game.World;

/// <summary>What a landed extractor is doing (<c>ELandedExtractorState</c>).</summary>
public enum LandedExtractorState : byte
{
    /// <summary>Not set up yet.</summary>
    Uninitialized = 0,

    /// <summary>It comes down.</summary>
    Landing = 1,

    /// <summary>It is about to touch down.</summary>
    NearLanding = 2,

    /// <summary>It works, its hatches closed.</summary>
    Closed = 3,

    /// <summary>It works, its hatches open.</summary>
    Exposed = 4,

    /// <summary>It takes off as a whole.</summary>
    Launched = 5,

    /// <summary>Someone breaches one of its hatches.</summary>
    Breaching = 6,

    /// <summary>It stopped working.</summary>
    Stopped = 7,

    /// <summary>It shuts down.</summary>
    Disabling = 8,

    /// <summary>It is shut down.</summary>
    Disabled = 9,
}

/// <summary>
/// The extractors ARCs bring down to a map in a round, and the places they can land at. The places are in a data layer, so
/// a map has one of these for each round that brings extractors.
/// </summary>
/// <param name="DataLayer">Data layer of the places, active only in rounds that bring them.</param>
/// <param name="FirstSeconds">Seconds into the raid the first one is asked for.</param>
/// <param name="ApproachSeconds">Seconds from then until it starts to come down.</param>
/// <param name="IntervalSeconds">Seconds from when one starts to come down until the next is asked for.</param>
/// <param name="Extractor">What the extractors share.</param>
/// <param name="Spots">The places, ordered by level and actor name (ordinal).</param>
public sealed record ExtractorLandings(
    string DataLayer,
    double FirstSeconds,
    double ApproachSeconds,
    double IntervalSeconds,
    ExtractorDesign Extractor,
    ImmutableArray<ExtractorSpot> Spots);

/// <summary>A place an extractor can land at.</summary>
/// <param name="Cell">Level that places it.</param>
/// <param name="Actor">Its actor's name.</param>
/// <param name="Location">Where the extractor stands. Its heading is drawn when it comes down.</param>
public sealed record ExtractorSpot(string Cell, string Actor, Vector3D Location);

/// <summary>How a landed extractor works (<c>ALandedExtractor</c>).</summary>
/// <param name="LandingSeconds">Seconds it takes to come down.</param>
/// <param name="StartsOpen">Whether its hatches are open once it is down.</param>
/// <param name="OpenSeconds">Seconds the hatches stay open each time.</param>
/// <param name="ClosedSeconds">Seconds they stay closed each time.</param>
/// <param name="Openings">How many times they open.</param>
/// <param name="LaunchFractions">
/// Parts of its working time after which a rocket launches: that of a rocket is the one at its own index plus the number of
/// rockets raiders disabled.
/// </param>
/// <param name="Hatches">Its rockets' hatches, in the order of the rockets.</param>
/// <param name="EnemyTables">Names of the enemy group tables of the ARCs it calls; each breach brings one group, from a table not used before.</param>
/// <param name="Landing">What its touchdown does to those below, or null to use <see cref="ExtractorClasses.DefaultLandingImpact"/>.</param>
public sealed record ExtractorDesign(
    double LandingSeconds,
    bool StartsOpen,
    double OpenSeconds,
    double ClosedSeconds,
    int Openings,
    ImmutableArray<double> LaunchFractions,
    ImmutableArray<ExtractorHatch> Hatches,
    ImmutableArray<string> EnemyTables,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] BeaconImpact? Landing = null)
{
    /// <summary>Seconds it works for when nobody disturbs it.</summary>
    public double WorkingSeconds => Openings * (OpenSeconds + ClosedSeconds);
}

/// <summary>The hatch of one of an extractor's rockets: raiders breach it, which disables the rocket, and loot what is inside.</summary>
/// <param name="Interaction">Name of its search interaction.</param>
/// <param name="Container">Name of its item container.</param>
/// <param name="Location">Where the interaction is, relative to the extractor.</param>
/// <param name="AlignmentSeconds">Seconds the character takes to line up before the hold starts.</param>
/// <param name="HoldSeconds">Seconds the breach takes.</param>
/// <param name="KeepsProgress">Whether a breach goes on where the last one stopped.</param>
/// <param name="EquipsRaiderTool">Whether a breach draws the raider tool.</param>
/// <param name="AnimationContainer">Object path of the animation set the character plays, or null.</param>
/// <param name="LootType">Tag of what is inside.</param>
/// <param name="SlotCount">Slots of its item container.</param>
/// <param name="Interactions">Asset names of the interactions a search counts as for quests and experience.</param>
public sealed record ExtractorHatch(
    string Interaction,
    string Container,
    Vector3D Location,
    double AlignmentSeconds,
    double HoldSeconds,
    bool KeepsProgress,
    bool EquipsRaiderTool,
    string? AnimationContainer,
    string LootType,
    int SlotCount,
    ImmutableArray<string> Interactions);

/// <summary>The components of an extractor's hatch and where its Blueprint stores their templates.</summary>
/// <param name="Interaction">Name of the search interaction.</param>
/// <param name="InteractionTemplate">End of its template's object path.</param>
/// <param name="Container">Name of the item container.</param>
/// <param name="ContainerTemplate">End of its template's object path.</param>
public sealed record ExtractorHatchParts(string Interaction, string InteractionTemplate, string Container, string ContainerTemplate);

/// <summary>The classes of the landed extractors, their components and the script members the tables read.</summary>
public static class ExtractorClasses
{
    /// <summary>Package of the extractor's Blueprint.</summary>
    public const string ExtractorPackage = "/Game/Pioneer/Environment/Props/Interactables/Extractor/BP_Extractor";

    private const string DescentPackage = "/Game/Pioneer/Environment/Props/Interactables/Probe_02/BP_Probe_02_A_SpawnOrchestrator";

    /// <summary>Class whose replication layout the extractor uses: its Blueprint adds no replicated member.</summary>
    public const string ExtractorClass = ClassPaths.LandedExtractor;

    /// <summary>Class whose replication layout the actor that lands it uses.</summary>
    public const string DescentClass = ClassPaths.LaunchableSpawnOrchestrator;

    /// <summary>Class of the hatches' interactions.</summary>
    public const string InteractionClass = LootContainerBlueprintMembers.InteractionClassPath;

    /// <summary>Class of the hatches' item containers.</summary>
    public const string ContainerClass = LootContainerBlueprintMembers.ItemContainerClassPath;

    /// <summary>Package of the Blueprint of the places extractors can land at.</summary>
    public const string SpotPackage = "/Game/Pioneer/Core/AI/Shared/SmartObjects/Extractor/BP_SmartObject_Extractor";

    /// <summary>Name of a place's root component.</summary>
    public const string SpotRoot = "Root";

    /// <summary>Default damage and knockback when an extractor touches down.</summary>
    public static BeaconImpact DefaultLandingImpact { get; } = new(
        new BlastArea("", 500, [], Occluded: false),
        new ArcAttackDamage(ArcDamageType.Explosive, 120),
        new JumpMinePush(ForceMagnitude.VeryHeavy, ForceMagnitude.Medium, Weakens: true));

    /// <summary><c>AAIExtractorSmartObjectActor.ExtractorData</c>: the asset that names the extractor and the actor that lands it.</summary>
    public const string SpawnedAsset = "ExtractorData";

    /// <summary><c>AAIExtractorSmartObjectActor.FirstWait</c>, in seconds.</summary>
    public const string FirstWait = "FirstWait";

    /// <summary><c>AAIExtractorSmartObjectActor.PreSpawnDelay</c>, in seconds.</summary>
    public const string PreSpawnDelay = "PreSpawnDelay";

    /// <summary><c>AAIExtractorSmartObjectActor.WaitBetweenExtractors</c>, in seconds.</summary>
    public const string WaitBetween = "WaitBetweenExtractors";

    /// <summary><c>USimpleOrchestratedActorSpawnableDataAsset.ActorClass</c>: the extractor.</summary>
    public const string SpawnedExtractor = "ActorClass";

    /// <summary><c>USimpleOrchestratedActorSpawnableDataAsset.Orchestrator</c>: the actor that lands it.</summary>
    public const string SpawnedDescent = "Orchestrator";

    /// <summary><c>ALaunchableSpawnOrchestrator.Landing</c>: the way down, which lasts as long as its curve (<see cref="FrigateMembers.MotionCurve"/>).</summary>
    public const string Landing = "Landing";

    /// <summary><c>ALandedExtractor.ExposedDuration</c>, in seconds.</summary>
    public const string OpenDuration = "ExposedDuration";

    /// <summary><c>ALandedExtractor.CloseDuration</c>, in seconds.</summary>
    public const string ClosedDuration = "CloseDuration";

    /// <summary><c>ALandedExtractor.CloseDuration</c> when no Blueprint sets it.</summary>
    public const double DefaultClosedSeconds = 10;

    /// <summary><c>ALandedExtractor.TimesToBeExposed</c>.</summary>
    public const string Openings = "TimesToBeExposed";

    /// <summary><c>ALandedExtractor.bStartExposed</c>.</summary>
    public const string StartsOpen = "bStartExposed";

    /// <summary><c>ALandedExtractor.bStartExposed</c> when no Blueprint sets it.</summary>
    public const bool DefaultStartsOpen = true;

    /// <summary><c>ALandedExtractor.LaunchFractionTimes</c>.</summary>
    public const string LaunchFractions = "LaunchFractionTimes";

    /// <summary><c>ALandedExtractor.PrepareTime</c>, which no Blueprint can set: the seconds before its launch a rocket gets ready.</summary>
    public const double PrepareSeconds = 10;

    /// <summary><c>ALandedExtractor.NetworkAlertness</c>, which the Blueprint leaves alone: how much ARCs learn of a raider who breaches it, from 0 to 1.</summary>
    public const double Alertness = 0.8;

    /// <summary><c>ALandedExtractor.NearbyAgentNetworkRange</c>, which the Blueprint leaves alone: how far from it ARCs learn of them, in centimetres.</summary>
    public const double AlertRadius = 10000;

    /// <summary><c>ALandedExtractor.DeployBeforeLandingComplete</c>, which the Blueprint leaves alone: the seconds before it touches down it folds its legs out.</summary>
    public const double NearLandingSeconds = 6;

    /// <summary>The extractor's component that calls ARCs in.</summary>
    public const string WaveComponent = "SpawnEnemySequenceComponent";

    /// <summary><c>UTrackedWaveSpawnEnemySequenceComponent.WaveSpawns</c>: the classes that spawn a group each.</summary>
    public const string Waves = "WaveSpawns";

    /// <summary>The extractor's component that says what a search counts as.</summary>
    public const string QuestComponent = "LootQuestComponent";

    /// <summary><c>UStandardInteractionComponent.bPersistHoldProgress</c>.</summary>
    public const string PersistHoldProgress = "bPersistHoldProgress";

    /// <summary>The extractor's Blueprint, with its class default.</summary>
    public static ArchetypeClass Extractor { get; } = new($"{ExtractorPackage}.BP_Extractor_C", $"{ExtractorPackage}.Default__BP_Extractor_C");

    /// <summary>Script path of the class of its body, a skeletal mesh.</summary>
    public const string MeshComponentClass = "/Script/Angelscript.SkeletalMeshStyleComponent";

    /// <summary>Index of the scene part in <see cref="MeshComponentClass"/>, fitted to the attach parent and the place the extractor's stores.</summary>
    public const int MeshComponentScenePart = 219;

    /// <summary>Collision profile of its body.</summary>
    public const string MeshProfile = "BlockAllDynamic";

    /// <summary>Bone whose body closes the middle of the extractor to players once it has landed.</summary>
    public const string PlayerBlockerBone = "CenterPlayerBlocker";

    /// <summary>Collision profile of the body of <see cref="PlayerBlockerBone"/>.</summary>
    public const string PlayerBlockerProfile = "PlayerBlocker";

    /// <summary>What the names of the bones that move after the landing start with: the rockets, and the two halves of the hatches over them.</summary>
    public static IReadOnlyList<string> MovingBones { get; } = ["Rocket_", "Platform_"];

    /// <summary>The Blueprint of the actor that lands it, with its class default.</summary>
    public static ArchetypeClass Descent { get; } = new($"{DescentPackage}.BP_Probe_02_A_SpawnOrchestrator_C", $"{DescentPackage}.Default__BP_Probe_02_A_SpawnOrchestrator_C");

    /// <summary>The rockets' hatches, in the order of the rockets.</summary>
    public static IReadOnlyList<ExtractorHatchParts> Hatches { get; } =
    [
        new("LootInteraction", ".Default__BP_Extractor_C:LootInteraction", "ItemContainerComponent", ".Default__BP_Extractor_C:ItemContainerComponent"),
        new("LootInteraction2", ":LootInteraction2_GEN_VARIABLE", "ItemContainerComponent1", ":ItemContainerComponent1_GEN_VARIABLE"),
        new("LootInteraction3", ":LootInteraction3_GEN_VARIABLE", "ItemContainerComponent2", ":ItemContainerComponent2_GEN_VARIABLE"),
    ];

    /// <summary>The state enum (<see cref="LandedExtractorState"/>) as replication needs it.</summary>
    public static EnumDefinition StateEnum { get; } = new(EnumPaths.ELandedExtractorState, 10, Enum.GetNames<LandedExtractorState>());
}
