using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;

namespace Ares.Structs.Game.World;

/// <summary>
/// The Frigate of a round (<c>AFrigateRoundManager</c>): a ship that comes down from orbit some time into the raid and stays
/// over one of the map's places for it (<see cref="FrigatePose"/>). Clients load it as a level of its own.
/// </summary>
/// <param name="Level">Package of the level the ship is.</param>
/// <param name="Ship">Name of the ship's actor in that level.</param>
/// <param name="Descent">Class path of the actor that flies the ship down.</param>
/// <param name="DescentSeconds">Seconds the ship takes to come down.</param>
/// <param name="ArrivesAfterSeconds">Seconds into the raid the ship starts to come down.</param>
/// <param name="CannonMount">Where the ship's cannon hangs, from the ship; null for a ship without one.</param>
public sealed record FrigateArrival(
    string Level,
    string Ship,
    string Descent,
    double DescentSeconds,
    double ArrivesAfterSeconds = FrigateArrival.DefaultArrivesAfterSeconds,
    Transform? CannonMount = null)
{
    /// <summary><c>UFrigateRoundTweakable.SpawnTime</c>, in seconds.</summary>
    public const double DefaultArrivesAfterSeconds = 60;

    /// <summary>Seconds into the raid the ship has come down.</summary>
    public double LandedAtSeconds => ArrivesAfterSeconds + DescentSeconds;

    /// <summary>Where wind blows on the ship, by the name of the exhaust; null in game data that does not hold it.</summary>
    public IReadOnlyList<FrigateWind>? Winds { get; init; }

    /// <summary>The hole the ship leaves in the clouds; null for a ship that leaves none, and in game data that does not hold it.</summary>
    public FrigateCloudHole? CloudHole { get; init; }

    /// <summary>What aboard has a state; null in game data that does not hold it.</summary>
    public FrigateDevices? Devices { get; init; }

    /// <summary>
    /// The loot containers aboard (<see cref="FrigateContainerClasses"/>), described like wrecks without a hatch: raiders search them
    /// right away. Their places are from the ship. Null in game data that does not hold them.
    /// </summary>
    public Husks? Containers { get; init; }

    /// <summary>The doors aboard that open for who comes near them. Null in game data that does not hold them.</summary>
    public IReadOnlyList<FrigateDoor>? Doors { get; init; }

    /// <summary>Where the ARCs that carry raiders aboard dock. Null in game data that does not hold it.</summary>
    public FrigateDocks? Docks { get; init; }
}

/// <summary>Where ARCs dock at the Frigate, from the ship.</summary>
/// <param name="Entry">Where they fly in, behind the ship.</param>
/// <param name="Points">The places they hang at, one each, in the order the ship holds them.</param>
public sealed record FrigateDocks(Transform Entry, IReadOnlyList<Transform> Points);

/// <summary>A place of a map the Frigate can stay over (<c>AFrigatePose</c>).</summary>
/// <param name="Cell">Level it is placed in.</param>
/// <param name="Actor">Its actor's name.</param>
/// <param name="Location">Where the ship is.</param>
/// <param name="Yaw">The ship's heading, in degrees from 0 up to 360.</param>
public sealed record FrigatePose(string Cell, string Actor, Vector3D Location, double Yaw)
{
    /// <summary><c>PointOrientationQuantizeSteps</c>: the number of headings in a full turn, in equal steps. The ship can take all of them.</summary>
    public const int DefaultHeadings = 16;

    /// <summary>The heading of the ship over a place: the place's own, down to the last whole step.</summary>
    /// <param name="yaw">The place's heading, in degrees.</param>
    /// <param name="headings">The number of headings in a full turn.</param>
    /// <returns>The ship's heading, in degrees from 0 up to 360.</returns>
    public static double Heading(double yaw, int headings) => Math.Floor((((yaw % 360) + 360) % 360) / 360 * headings) * 360 / headings;
}

/// <summary>The actors that bring the Frigate to a round, and their members, by script member name.</summary>
public static class FrigateMembers
{
    /// <summary>Script path of the actor (<c>AFrigateRoundManager</c>), which the Blueprint of the map condition derives from.</summary>
    public const string ActorClass = "/Script/Angelscript.FrigateRoundManager";

    /// <summary><c>FrigateDynamicLevelInstance</c>: the level the ship is.</summary>
    public const string Level = "FrigateDynamicLevelInstance";

    /// <summary><c>EntryOrchestratorClass</c>: the class of the actor that flies the ship down.</summary>
    public const string Descent = "EntryOrchestratorClass";

    /// <summary>Script path of the ship (<c>AFrigate</c>), which the Blueprint of the ship's level derives from.</summary>
    public const string ShipClass = "/Script/Angelscript.Frigate";

    /// <summary>Class path of the ship's component that knows the places aboard where things appear.</summary>
    public const string SpawnComponentClass = "/Script/PioneerGameplay.PioneerRuntimeSpawnComponent";

    /// <summary>The places of that component. Its own names of its members and those of a place are not known.</summary>
    public const string SpawnPlaces = "Places";

    /// <summary>Where a place is, from the ship.</summary>
    public const string SpawnPlaceTransform = "Transform";

    /// <summary>What a place is for.</summary>
    public const string SpawnPlaceTag = "Tag";

    /// <summary><c>AirToGroundSpawnTag</c>: the tag of the place the ship's cannon appears at.</summary>
    public const string CannonTag = "Spawn_AirToGround";

    /// <summary>The tag of the place ARCs fly in at to dock.</summary>
    public const string DockEntryTag = "DockingEntry";

    /// <summary>The tag of the places they dock at.</summary>
    public const string DockTag = "DockingPoint";

    /// <summary>The actors attached to the ship, by path, in the order <c>GetAttachedActors</c> gives them.</summary>
    public const string Attached = "AttachedActors";

    /// <summary>The ship's component that knows the places aboard, up to what is attached to the ship.</summary>
    public static StructSchema SpawnComponent { get; } = new("PioneerRuntimeSpawnComponent",
    [
        new PropertyField(SpawnPlaces, PropertyType.ArrayOf(PropertyType.StructOf(new StructSchema("RuntimeSpawnPlace",
        [
            new PropertyField(SpawnPlaceTransform, PropertyType.StructOf(EngineStructs.Transform)),
            new PropertyField(SpawnPlaceTag, PropertyType.Name),
        ])))),
        null,
        new PropertyField("AttachedCollision", PropertyType.SoftObject),
        new PropertyField(Attached, PropertyType.ArrayOf(PropertyType.SoftObject)),
    ]);

    /// <summary><c>AMultiStageSpawnOrchestrator.SpawnStages</c>: the parts of the descent, one after the other.</summary>
    public const string Stages = "SpawnStages";

    /// <summary><c>FMultiStageSpawnOrchestratorStage.MotionData</c>.</summary>
    public const string Motion = "MotionData";

    /// <summary><c>FSpawnMotionData.Curve</c>: the way of the ship in one part, which lasts as long as the curve.</summary>
    public const string MotionCurve = "Curve";

    /// <summary>Script type name of the handle of an effect being played, which a part of the descent holds.</summary>
    public const string EffectHandleName = "FEmbarkFXHandle";

    /// <summary>The handle of an effect being played: its number, which no asset sets.</summary>
    public static StructSchema EffectHandle { get; } = new("EmbarkFXHandle", [new PropertyField("Handle", PropertyType.UInt64)]);

    /// <summary>Package of the Blueprint of the places the ship can stay over.</summary>
    public const string PosePackage = "/Game/Pioneer/MapConditions/Frigate/BP_FrigatePose";

    /// <summary>Class path of the places the ship can stay over.</summary>
    public const string PoseClass = PosePackage + ".BP_FrigatePose_C";

    /// <summary>Name of the ship's root component.</summary>
    public const string ShipRoot = "Root";

    /// <summary>Name of a place's root component.</summary>
    public const string PoseRoot = "DefaultSceneRoot";

    /// <summary><c>AFrigatePose.bIsMuted</c>: whether the place is out of use.</summary>
    public const string Muted = "bIsMuted";

    /// <summary><c>AFrigatePose.PointOrientationQuantizeSteps</c>.</summary>
    public const string Headings = "PointOrientationQuantizeSteps";
}
