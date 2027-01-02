using System.Collections.Immutable;
using System.Text.Json.Serialization;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Physics;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Game.World;

/// <summary>What a landed ARC Probe is doing (<c>ELandedProbeOperatingState</c>). Its light and its sounds follow from it.</summary>
public enum LandedProbeState : byte
{
    /// <summary>Not set up yet.</summary>
    Uninitialized = 0,

    /// <summary>It comes down.</summary>
    Landing = 1,

    /// <summary>It stands and works, with a blue light and a ping now and then.</summary>
    Active = 2,

    /// <summary>It is nearly done, with a yellow light.</summary>
    Finalizing = 3,

    /// <summary>It is about to leave, with a red light and an alarm.</summary>
    Leaving = 4,

    /// <summary>It takes off.</summary>
    Launched = 5,

    /// <summary>Someone breaches it.</summary>
    Breaching = 6,

    /// <summary>It is open, and stays.</summary>
    Breached = 7,
}

/// <summary>A kind of ARC Probe that lands on the maps during a raid, and leaves again when nobody breaches it.</summary>
/// <param name="Probe">Its class, its breach, what can be searched on it and its alarm, which work as on a crashed one.</param>
/// <param name="LandingSeconds">Seconds it takes to come down.</param>
/// <param name="LiftoffSeconds">Seconds it takes to disappear once it takes off.</param>
/// <param name="Landing">What its touchdown does to those below, or null to use <see cref="LandedProbeClasses.DefaultLandingImpact"/>.</param>
public sealed record LandedProbe(
    CrashedArc Probe,
    double LandingSeconds,
    double LiftoffSeconds,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] BeaconImpact? Landing = null);

/// <summary>
/// The ARC Probes that land on a map one after another. A map has several of these, each for some rounds. They share the places:
/// one that a probe came down to is not used again in the raid.
/// </summary>
/// <param name="Id">Activity node and position of the activity within it.</param>
/// <param name="Rounds">Round configurations it is for.</param>
/// <param name="ActivationEvent">The session event it starts at (an <c>ESessionEvent</c> name), or null to start with the raid.</param>
/// <param name="Class">Class path of the probes (<see cref="LandedProbe.Probe"/>).</param>
/// <param name="MinSeconds">Fewest seconds from its start, or from the last probe, to the next one.</param>
/// <param name="MaxSeconds">Most seconds to the next one.</param>
/// <param name="ApproachSeconds">Seconds from then until that probe starts to come down.</param>
/// <param name="Spots">The places, ordered by level and actor name (ordinal).</param>
public sealed record ProbeLandings(
    string Id,
    ImmutableArray<string> Rounds,
    string? ActivationEvent,
    string Class,
    double MinSeconds,
    double MaxSeconds,
    double ApproachSeconds,
    ImmutableArray<ProbeSpot> Spots);

/// <summary>A place an ARC Probe can land at.</summary>
/// <param name="Cell">Level that places it.</param>
/// <param name="DataLayer">Data layer it is part of, or null when it is always there.</param>
/// <param name="Actor">Its actor's name.</param>
/// <param name="Location">Where the probe stands. Its heading is drawn when it comes down.</param>
public sealed record ProbeSpot(string Cell, string? DataLayer, string Actor, Vector3D Location);

/// <summary>The classes of the landed probes and the script members the tables read.</summary>
public static class LandedProbeClasses
{
    private const string Folder = "/Game/Pioneer/Environment/Props/Interactables/Probe_01/";

    /// <summary>Package of the Blueprint of the probes that land in nearly any raid.</summary>
    public const string Common = Folder + "BP_Probe_01_B";

    /// <summary>Package of the Blueprint of the probes with better loot, which always call ARCs.</summary>
    public const string HighTier = Folder + "BP_Probe_01_C";

    /// <summary>Tag of what is inside <see cref="Common"/>.</summary>
    public const string CommonLoot = "Loot.Activity.ARCProbeLanded";

    /// <summary>Tag of what is inside <see cref="HighTier"/>.</summary>
    public const string HighTierLoot = "Loot.Activity.ARCProbeLandedHighTier";

    /// <summary>Class whose replication layout a probe uses: its Blueprint adds no replicated member.</summary>
    public const string ProbeClass = ClassPaths.LandedProbe;

    /// <summary>Class whose replication layout the actor that lands it uses.</summary>
    public const string DescentClass = ClassPaths.LaunchableSpawnOrchestrator;

    /// <summary><c>ULandedProbeSettingsDataAsset.OperatingStateDurations</c>, which its asset leaves alone: seconds a probe is <see cref="LandedProbeState.Active"/>.</summary>
    public const double ActiveSeconds = 360;

    /// <summary>The same for <see cref="LandedProbeState.Finalizing"/>.</summary>
    public const double FinalizingSeconds = 60;

    /// <summary>The same for <see cref="LandedProbeState.Leaving"/>.</summary>
    public const double LeavingSeconds = 20;

    /// <summary>Default damage and knockback when a probe lands on the ground.</summary>
    public static BeaconImpact DefaultLandingImpact { get; } = new(
        new BlastArea("", 400, [], Occluded: false),
        new ArcAttackDamage(ArcDamageType.Explosive, 100),
        new JumpMinePush(ForceMagnitude.VeryHeavy, ForceMagnitude.Small, Weakens: true));

    /// <summary>Session event some of the landings start at: a random moment about the middle of the raid (<c>ESessionEvent.RandomizedMidpoint</c>).</summary>
    public const string MidpointEvent = "RandomizedMidpoint";

    /// <summary><c>APioneerGameState.RandomizedMidpointIntervalAsTimeBeforeEnd</c>, its lower end: seconds before the raid's end.</summary>
    public const double MidpointMinSecondsBeforeEnd = 780;

    /// <summary>The upper end of the same.</summary>
    public const double MidpointMaxSecondsBeforeEnd = 1020;

    /// <summary>Script class of the activities that come back again and again (<c>URecurrentActivityContainer</c>).</summary>
    public const string ActivityClass = "/Script/Angelscript.RecurrentActivityContainer";

    /// <summary><c>URecurrentActivityContainer.RecurrentActivityDataAsset</c>.</summary>
    public const string ActivityAsset = "RecurrentActivityDataAsset";

    /// <summary><c>URecurrentActivityContainer.LocationMarkerQuery</c>: which places it uses, by their tags.</summary>
    public const string ActivityPlaces = "LocationMarkerQuery";

    /// <summary><c>URecurrentActivityContainer.bOverrideSpawnPeriod</c>: whether it has a period of its own instead of the asset's.</summary>
    public const string OwnPeriod = "bOverrideSpawnPeriod";

    /// <summary><c>URecurrentActivityContainer.PeriodMinOverride</c>, in seconds.</summary>
    public const string OwnMinSeconds = "PeriodMinOverride";

    /// <summary><c>URecurrentActivityContainer.PeriodMaxOverride</c>, in seconds.</summary>
    public const string OwnMaxSeconds = "PeriodMaxOverride";

    /// <summary><c>UARCCargoDropDataAsset.CargoDropActorClass</c>: what lands.</summary>
    public const string DroppedClass = "CargoDropActorClass";

    /// <summary><c>UARCCargoDropDataAsset.SpawnOrchestratorClass</c>: the actor that lands it.</summary>
    public const string DroppedBy = "SpawnOrchestratorClass";

    /// <summary><c>UARCCargoDropDataAsset.MinTimeBetweenDrops</c>, in seconds.</summary>
    public const string MinSeconds = "MinTimeBetweenDrops";

    /// <summary><c>UARCCargoDropDataAsset.MaxTimeBetweenDrops</c>, in seconds.</summary>
    public const string MaxSeconds = "MaxTimeBetweenDrops";

    /// <summary><c>UARCCargoDropDataAsset.TimeToDrop</c>, in seconds.</summary>
    public const string ApproachSeconds = "TimeToDrop";

    /// <summary><c>UARCCargoDropDataAsset.TimeToDrop</c> when the asset leaves it alone.</summary>
    public const double DefaultApproachSeconds = 30;

    /// <summary>Script class of the places, by their tags (<c>AGameModeLocationMarker</c>).</summary>
    public const string SpotClass = "/Script/Angelscript.GameModeLocationMarker";

    /// <summary>Name of a place's root component.</summary>
    public const string SpotRoot = "DefaultSceneRoot";

    /// <summary><c>AGameModeLocationMarker.GameplayTags</c>.</summary>
    public const string SpotTags = "GameplayTags";

    /// <summary><c>ALaunchableSpawnOrchestrator.Liftoff</c>: the way up, which lasts as long as its curve (<see cref="FrigateMembers.MotionCurve"/>).</summary>
    public const string Liftoff = "Liftoff";

    /// <summary>The Blueprint of the actor that lands the probes, with its class default.</summary>
    public static ArchetypeClass Descent { get; } = new($"{Folder}BP_Probe01_A_SpawnOrchestrator.BP_Probe01_A_SpawnOrchestrator_C",
        $"{Folder}BP_Probe01_A_SpawnOrchestrator.Default__BP_Probe01_A_SpawnOrchestrator_C");

    /// <summary>Packages of the probes' Blueprints.</summary>
    public static IReadOnlyList<string> Blueprints { get; } = [Common, HighTier];

    /// <summary>Tags of what is inside.</summary>
    public static IReadOnlyList<string> LootTypes { get; } = [CommonLoot, HighTierLoot];

    /// <summary>Names of the mesh components of the hatches a breach blows off.</summary>
    public static IReadOnlyList<string> PartsOfBreach { get; } = ["HatchMesh_Front", "HatchMesh_Left", "HatchMesh_Right"];

    /// <summary>The state enum (<see cref="LandedProbeState"/>) as replication needs it.</summary>
    public static EnumDefinition StateEnum { get; } = new(EnumPaths.ELandedProbeOperatingState, 8, Enum.GetNames<LandedProbeState>());
}
