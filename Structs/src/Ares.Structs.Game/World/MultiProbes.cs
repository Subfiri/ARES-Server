using System.Collections.Immutable;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Physics;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Game.World;

/// <summary>An interaction of a MultiProbe extraction point or of its capsule, over the standard interaction's class defaults.</summary>
/// <param name="Type">Press or hold.</param>
/// <param name="HoldSeconds">Seconds the interaction is held, after its alignment.</param>
/// <param name="AlignmentSeconds">Seconds the character lines up with the interaction before it succeeds or its hold starts.</param>
/// <param name="AnimationContainer">Package of the interaction animation container, or <see langword="null"/>.</param>
/// <param name="DownedAnimationContainer">Package of the container a downed character plays instead, or <see langword="null"/> for the same one.</param>
public readonly record struct MultiProbeInteraction(
    StandardInteractionType Type,
    double HoldSeconds,
    double AlignmentSeconds,
    string? AnimationContainer,
    string? DownedAnimationContainer)
{
    /// <summary>Server world time the hold starts, or a press succeeds.</summary>
    /// <param name="pressedAt">Server world time of the press, in seconds.</param>
    /// <returns>The time, after the alignment.</returns>
    public double HoldStartsAt(double pressedAt) => pressedAt + AlignmentSeconds;

    /// <summary>Server world time the interaction succeeds.</summary>
    /// <param name="pressedAt">Server world time of the press, in seconds.</param>
    /// <returns>The time, after the alignment and the hold.</returns>
    public double EndsAt(double pressedAt) => HoldStartsAt(pressedAt) + HoldSeconds;
}

/// <summary>
/// What the MultiProbe extraction points share: a console calls a capsule with three pods down to one of the console's
/// landing spots; players get into the pods and leave with it.
/// </summary>
/// <param name="ExtractionType">Extraction type tag of the points.</param>
/// <param name="Summon">The console's interaction, which calls the capsule.</param>
/// <param name="ArrivalDelaySeconds">Seconds from the call until the capsule's arrival animation starts.</param>
/// <param name="ArrivalSeconds">Length of the arrival animation.</param>
/// <param name="OpenSeconds">Seconds the landed capsule stays when nobody gets in.</param>
/// <param name="EarlyDepartureSeconds">Seconds the capsule still stays once a player is in a pod.</param>
/// <param name="WarningSeconds">Seconds before its departure the capsule warns of it.</param>
/// <param name="GraceSeconds">Seconds the departure waits after the latest use of a pod.</param>
/// <param name="MaxGraceSeconds">Most seconds the uses of the pods put the departure off.</param>
/// <param name="DepartureSeconds">Length of the departure animation, at whose end the capsule is gone.</param>
/// <param name="ExtractionDelaySeconds">Seconds from the start of the departure until the players on the capsule are extracted.</param>
/// <param name="AbortDelaySeconds">Seconds from a player being in a pod until they may get out again.</param>
/// <param name="ReenterDelaySeconds">Seconds from a player getting out of a pod until the open pod may be used again.</param>
/// <param name="OutsideCenter">
/// Centre of the sphere around the capsule in which players outside its pods are extracted too, relative to the landing spot,
/// as far as the capsule has risen by then.
/// </param>
/// <param name="OutsideRadius">Radius of that sphere, in centimetres.</param>
/// <param name="Enter">Gets a player into a closed pod.</param>
/// <param name="Abort">Gets a player out of their pod.</param>
/// <param name="Reenter">Gets a player into a pod another one left open.</param>
/// <param name="SeatYaws">Yaw a character faces in each pod, in degrees, on a capsule that is not turned.</param>
/// <param name="DepartureTilt">How the capsule turns as it flies off.</param>
public sealed record MultiProbeModel(
    string ExtractionType,
    MultiProbeInteraction Summon,
    double ArrivalDelaySeconds,
    double ArrivalSeconds,
    double OpenSeconds,
    double EarlyDepartureSeconds,
    double WarningSeconds,
    double GraceSeconds,
    double MaxGraceSeconds,
    double DepartureSeconds,
    double ExtractionDelaySeconds,
    double AbortDelaySeconds,
    double ReenterDelaySeconds,
    Vector3D OutsideCenter,
    double OutsideRadius,
    MultiProbeInteraction Enter,
    MultiProbeInteraction Abort,
    MultiProbeInteraction Reenter,
    ImmutableArray<double> SeatYaws,
    MultiProbeTilt DepartureTilt);

/// <summary>How the departure animation turns a MultiProbe capsule about its landing spot: a curve in degrees over seconds for each axis.</summary>
/// <param name="Roll">Its roll.</param>
/// <param name="Pitch">Its pitch.</param>
/// <param name="Yaw">Its yaw.</param>
public sealed record MultiProbeTilt(IReadOnlyList<FloatCurveKey> Roll, IReadOnlyList<FloatCurveKey> Pitch, IReadOnlyList<FloatCurveKey> Yaw)
{
    /// <summary>The capsule's rotation at a time of the animation.</summary>
    /// <param name="seconds">Seconds since the animation started; before it the capsule stands as it landed.</param>
    /// <returns>The rotation relative to the landed capsule.</returns>
    public Rotator At(double seconds) => new(FloatCurve.Evaluate(Pitch, seconds, 0), FloatCurve.Evaluate(Yaw, seconds, 0), FloatCurve.Evaluate(Roll, seconds, 0));
}

/// <summary>A place a MultiProbe capsule can land.</summary>
/// <param name="Actor">Actor name of the spawn point.</param>
/// <param name="Location">World location, in centimetres.</param>
/// <param name="Rotation">World rotation, in degrees.</param>
public readonly record struct MultiProbeLandingSpot(string Actor, Vector3D Location, Rotator Rotation);

/// <summary>A MultiProbe extraction point of a map: the console, which its levels place.</summary>
/// <param name="Cell">Package of the level that places it (the map package or a cell package).</param>
/// <param name="Actor">Actor name.</param>
/// <param name="Location">World location, in centimetres.</param>
/// <param name="LandingSpots">Where its capsule can land, in the console's order.</param>
public sealed record MultiProbePlacement(string Cell, string Actor, Vector3D Location, ImmutableArray<MultiProbeLandingSpot> LandingSpots);

/// <summary>State of a MultiProbe capsule (<c>EMultiProbeContainerState</c>).</summary>
public enum MultiProbeCapsuleState
{
    /// <summary>It stands on the ground without having come down.</summary>
    Begin = 0,

    /// <summary>It comes down, and then stands open.</summary>
    Arriving = 1,

    /// <summary>It is about to leave.</summary>
    Warning = 2,

    /// <summary>It leaves.</summary>
    Departing = 3,
}

/// <summary>What the door of a MultiProbe pod plays (<c>EMultiProbeDoorAnimation</c>).</summary>
public enum MultiProbeDoorAnimation
{
    /// <summary>Nothing: the door is closed.</summary>
    None = 0,

    /// <summary>It opens and closes again behind a player who gets in.</summary>
    EnterCycle = 1,

    /// <summary>It opens and stays open.</summary>
    HoldOpen = 2,

    /// <summary>It closes from open behind a player who gets in.</summary>
    CloseFromOpen = 3,

    /// <summary>It closes from open behind a downed player who gets in.</summary>
    CloseFromOpenDbno = 4,
}

/// <summary>A place a dialogue line can name (<c>EDialogueLocationProperty</c>), of which the points use the compass directions.</summary>
public enum DialogueLocation
{
    /// <summary>None.</summary>
    None = 0,

    /// <summary>North.</summary>
    North = 1,

    /// <summary>North-east.</summary>
    NorthEast = 2,

    /// <summary>East.</summary>
    East = 3,

    /// <summary>South-east.</summary>
    SouthEast = 4,

    /// <summary>South.</summary>
    South = 5,

    /// <summary>South-west.</summary>
    SouthWest = 6,

    /// <summary>West.</summary>
    West = 7,

    /// <summary>North-west.</summary>
    NorthWest = 8,

    /// <summary>Left.</summary>
    Left = 9,

    /// <summary>Right.</summary>
    Right = 10,

    /// <summary>Behind.</summary>
    Behind = 11,

    /// <summary>Down.</summary>
    Down = 12,

    /// <summary>Up.</summary>
    Up = 13,

    /// <summary>Close.</summary>
    Close = 14,

    /// <summary>Far.</summary>
    Far = 15,

    /// <summary>Indoor.</summary>
    Indoor = 16,

    /// <summary>Outdoor.</summary>
    Outdoor = 17,

    /// <summary>A point of interest.</summary>
    PointOfInterest = 18,
}

/// <summary>The compass of the game's maps.</summary>
public static class Compass
{
    private const int Directions = 8;

    /// <summary>The compass direction from one place to another: north is -Y, east is +X, as on the in-game compass.</summary>
    /// <param name="from">The place it starts at.</param>
    /// <param name="to">The place it points to.</param>
    /// <returns>One of the eight directions; <see cref="DialogueLocation.None"/> for two places above each other.</returns>
    public static DialogueLocation Direction(Vector3D from, Vector3D to)
    {
        double x = to.X - from.X;
        double y = to.Y - from.Y;
        if (x == 0 && y == 0)
        {
            return DialogueLocation.None;
        }

        double clockwiseFromNorth = Math.Atan2(y, x) + (Math.PI / 2);
        int octant = (int)Math.Round(clockwiseFromNorth / (2 * Math.PI) * Directions, MidpointRounding.AwayFromZero);
        return DialogueLocation.North + (((octant % Directions) + Directions) % Directions);
    }
}

/// <summary>The classes of the MultiProbe extraction points, their components and the enums they use.</summary>
public static class MultiProbeClasses
{
    private const string Folder = "/Game/Pioneer/Core/GameModes/Scavenge/MultiProbe/";

    /// <summary>Package of the console's Blueprint.</summary>
    public const string PointPackage = Folder + "BP_SalvageExtractionPoint_MultiProbe";

    /// <summary>Package of the capsule's Blueprint.</summary>
    public const string CapsulePackage = Folder + "BP_SalvageExtractionContainer_MultiProbe";

    /// <summary>Number of pods of a capsule.</summary>
    public const int Pods = 3;

    /// <summary>The console's Blueprint, with its class default.</summary>
    public static ArchetypeClass Point { get; } = new(
        PointPackage + ".BP_SalvageExtractionPoint_MultiProbe_C",
        PointPackage + ".Default__BP_SalvageExtractionPoint_MultiProbe_C");

    /// <summary>The capsule's Blueprint, with its class default.</summary>
    public static ArchetypeClass Capsule { get; } = new(
        CapsulePackage + ".BP_SalvageExtractionContainer_MultiProbe_C",
        CapsulePackage + ".Default__BP_SalvageExtractionContainer_MultiProbe_C");

    /// <summary>Class whose replication layout the console uses.</summary>
    public const string PointClass = ClassPaths.SalvageExtractionPointMultiProbe;

    /// <summary>Class whose replication layout the capsule uses.</summary>
    public const string CapsuleClass = ClassPaths.SalvageExtractionMultiProbeContainer;

    /// <summary>Class of all the interactions.</summary>
    public const string InteractionClass = ClassPaths.StandardInteractionComponent;

    /// <summary>The console's interaction, which calls the capsule.</summary>
    public const string SummonComponent = "SummonInteraction";

    /// <summary>The capsule's interactions that get a player into a closed pod, by pod.</summary>
    public static ImmutableArray<string> EnterComponents { get; } = ["ExtractionInteraction_01", "ExtractionInteraction_02", "ExtractionInteraction_03"];

    /// <summary>The capsule's interactions that get a player out of their pod, by pod.</summary>
    public static ImmutableArray<string> AbortComponents { get; } = ["AbortInteraction_01", "AbortInteraction_02", "AbortInteraction_03"];

    /// <summary>The capsule's interactions that get a player into an open pod, by pod.</summary>
    public static ImmutableArray<string> ReenterComponents { get; } = ["ExtractQuickInteraction_01", "ExtractQuickInteraction_02", "ExtractQuickInteraction_03"];

    /// <summary>The replicated door animation of each pod.</summary>
    public static ImmutableArray<string> DoorAnimations { get; } = [PropertyNames.DoorAnimation01, PropertyNames.DoorAnimation02, PropertyNames.DoorAnimation03];

    /// <summary>The capsule-state enum (<see cref="MultiProbeCapsuleState"/>) as replication needs it.</summary>
    public static EnumDefinition CapsuleStateEnum { get; } = new(EnumPaths.EMultiProbeContainerState, 4, Enum.GetNames<MultiProbeCapsuleState>());

    /// <summary>The door-animation enum (<see cref="MultiProbeDoorAnimation"/>) as replication needs it.</summary>
    public static EnumDefinition DoorAnimationEnum { get; } = new(EnumPaths.EMultiProbeDoorAnimation, 5,
        ["None", "EnterCycle", "HoldOpen", "CloseFromOpen", "CloseFromOpenDBNO"]);

    /// <summary>The dialogue-location enum (<see cref="DialogueLocation"/>) as replication needs it.</summary>
    public static EnumDefinition DirectionEnum { get; } = new(EnumPaths.EDialogueLocationProperty, 19, Enum.GetNames<DialogueLocation>());
}

/// <summary>Script members and components the MultiProbe tables read, by name.</summary>
public static class MultiProbeMembers
{
    /// <summary><c>ASalvageExtractionPointMultiProbe.ExtractionContainerType</c>: the capsule's class.</summary>
    public const string CapsuleType = "ExtractionContainerType";

    /// <summary><c>ASalvageExtractionPointMultiProbe.LandingSpots</c>: the spawn points the capsule can land at.</summary>
    public const string LandingSpots = "LandingSpots";

    /// <summary>The console's root component.</summary>
    public const string PointRoot = "Mesh";

    /// <summary>The root component of a spawn point.</summary>
    public const string LandingSpotRoot = "Root";

    /// <summary><c>ASalvageExtractionPointMultiProbe.ArrivalAnimationDelayOnInteraction</c>.</summary>
    public const string ArrivalDelay = "ArrivalAnimationDelayOnInteraction";

    /// <summary><c>ASalvageExtractionPointMultiProbe.EarlyDepartureTime</c>.</summary>
    public const string EarlyDepartureTime = "EarlyDepartureTime";

    /// <summary><c>ASalvageExtractionPointMultiProbe.EarlyDepartureWarningOffset</c>.</summary>
    public const string WarningOffset = "EarlyDepartureWarningOffset";

    /// <summary><c>ASalvageExtractionPointMultiProbe.GracePeriod</c>.</summary>
    public const string GracePeriod = "GracePeriod";

    /// <summary><c>ASalvageExtractionPointMultiProbe.MaxGracePeriod</c>.</summary>
    public const string MaxGracePeriod = "MaxGracePeriod";

    /// <summary><c>DefaultExtractionTime</c> of the settings asset: the seconds the capsule stays when nobody gets in.</summary>
    public const string OpenTime = "DefaultExtractionTime";

    /// <summary><c>ASalvageExtractionMultiProbeContainer.AbortInteractionDelay</c>.</summary>
    public const string AbortDelay = "AbortInteractionDelay";

    /// <summary><c>ASalvageExtractionMultiProbeContainer.ExtractQuickInteractionDelay</c>.</summary>
    public const string ReenterDelay = "ExtractQuickInteractionDelay";

    /// <summary><c>ASalvageExtractionMultiProbeContainer.ExtractOutsidePlayersDelay</c>.</summary>
    public const string OutsideDelay = "ExtractOutsidePlayersDelay";

    /// <summary>The capsule's arrival animation component.</summary>
    public const string ArrivalAnimation = "ArrivalAnimationComponent";

    /// <summary>The capsule's departure animation component.</summary>
    public const string DepartureAnimation = "DepartureAnimationComponent";

    /// <summary>The component of the capsule its animations move.</summary>
    public const string MovingRoot = "MovableMeshesRoot";

    /// <summary>The sphere around the capsule in which players outside the pods are extracted.</summary>
    public const string OutsideSphere = "NearbyOutsidePlayersSphere";

    /// <summary><c>UStandardInteractionComponent.TagBasedOverrideAnimationContainers</c>: animation containers by a tag the character holds.</summary>
    public const string TaggedAnimationContainers = "TagBasedOverrideAnimationContainers";

    /// <summary>The tag a downed character holds, by which it plays another animation container.</summary>
    public const string DownedTag = "GameplayEffect.DBNOStatus";
}

/// <summary>Class defaults of the MultiProbe classes, which the Blueprints may override.</summary>
public static class MultiProbeDefaults
{
    /// <summary><see cref="MultiProbeMembers.ArrivalDelay"/>, in seconds.</summary>
    public const double ArrivalDelaySeconds = 5;

    /// <summary><see cref="MultiProbeMembers.EarlyDepartureTime"/>, in seconds.</summary>
    public const double EarlyDepartureSeconds = 15;

    /// <summary><see cref="MultiProbeMembers.WarningOffset"/>, in seconds.</summary>
    public const double WarningSeconds = 10;

    /// <summary><see cref="MultiProbeMembers.GracePeriod"/>, in seconds.</summary>
    public const double GraceSeconds = 2;

    /// <summary><see cref="MultiProbeMembers.MaxGracePeriod"/>, in seconds.</summary>
    public const double MaxGraceSeconds = 15;

    /// <summary><see cref="MultiProbeMembers.AbortDelay"/>, in seconds.</summary>
    public const double AbortDelaySeconds = 4.3;

    /// <summary><see cref="MultiProbeMembers.ReenterDelay"/>, in seconds.</summary>
    public const double ReenterDelaySeconds = 2.2;

    /// <summary><see cref="MultiProbeMembers.OutsideDelay"/>, in seconds.</summary>
    public const double OutsideDelaySeconds = 10;

    /// <summary>Seconds into its arrival animation at which a capsule touches down (<c>KnockbackDelayAfterArrivalStart</c>).</summary>
    public const double TouchdownSeconds = 30;

    /// <summary>How far from a capsule that touches down players are pushed away, in centimetres (<c>KnockbackRadius</c>).</summary>
    public const double LandingPushRadius = 400;

    /// <summary>How hard it pushes whoever is right below it (<c>KnockbackMaxForce</c>).</summary>
    public const ForceMagnitude HardestLandingPush = ForceMagnitude.VeryHeavy;

    /// <summary>How hard it pushes at the edge of <see cref="LandingPushRadius"/> (<c>KnockbackMinForce</c>).</summary>
    public const ForceMagnitude WeakestLandingPush = ForceMagnitude.Small;

    /// <summary>How far around it what raiders put down is cleared away, in centimetres (<c>DeployableCleanupRadius</c>).</summary>
    public const double LandingClearRadius = 600;
}
