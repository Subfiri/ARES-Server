using System.Collections.Immutable;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Replication;

namespace Ares.Structs.Game.Inventory;

/// <summary>A zipline raiders put up, as its item, what it shows before that and what then stands there say.</summary>
/// <param name="TechnicalName">Asset name of its item (<see cref="ItemDefinition.TechnicalName"/>).</param>
/// <param name="ItemClass">Class path of the item in a raider's hands.</param>
/// <param name="ConsumedOnUse">Whether one put up is taken from the stack (<c>bConsumedOnUse</c>).</param>
/// <param name="Reach">Farthest a raider looks for a place for the far end, in centimetres (<c>MaxDistanceFromPlayerToPlace</c>).</param>
/// <param name="Shortest">Shortest cable, in centimetres (<c>ZiplinesDistanceLimit</c>).</param>
/// <param name="Longest">Longest cable, in centimetres.</param>
/// <param name="Start">The anchor next to the raider, which stands there first (<c>ZiplineAnchorClass</c>).</param>
/// <param name="End">The anchor at the far end (<c>RemoteAnchorClass</c>).</param>
/// <param name="LineClass">Class path of the line between them (<c>ZippableLineClass</c>).</param>
/// <param name="DeploymentTime">Seconds from the first anchor to the other one and the line.</param>
/// <param name="ThresholdHome">Distance from the end of the line within which a raider who attaches rides back (<c>ForcedTravelDirectionThresholdHome</c>).</param>
/// <param name="BlockedOn">Packages of what comes down in raids that no anchor stands on (<c>BlockedPlacementClasses</c>).</param>
public sealed record DeployableZiplineDefinition(
    string TechnicalName,
    string ItemClass,
    bool ConsumedOnUse,
    double Reach,
    double Shortest,
    double Longest,
    DeployableZiplineAnchor Start,
    DeployableZiplineAnchor End,
    string LineClass,
    double DeploymentTime,
    double ThresholdHome,
    ImmutableArray<string> BlockedOn);

/// <summary>One of the two anchors of a zipline raiders put up. The places are relative to where it stands and faces, in centimetres.</summary>
/// <param name="ActorClass">Class path of the anchor.</param>
/// <param name="Height">The room it needs above its place (<c>HeightRequired</c>).</param>
/// <param name="Cable">Where the cable is measured from when a raider looks for a place (<c>CableOffset</c>).</param>
/// <param name="LinePoint">Where the line hangs on it once it stands (<see cref="DeployableZiplines.LinePoint"/>).</param>
public sealed record DeployableZiplineAnchor(string ActorClass, double Height, Vector3D Cable, Vector3D LinePoint);

/// <summary>How the game replicates the ziplines raiders put up, and what the script of their item sets itself.</summary>
public static class DeployableZiplines
{
    /// <summary>Class whose replication layout both anchors use.</summary>
    public const string AnchorClass = ClassPaths.ZiplineAnchorActor;

    /// <summary>Name of an anchor's component that the line hangs on.</summary>
    public const string LinePoint = "AttachmentPoint";

    /// <summary>Seconds from the first anchor to the other one and the line, unless the anchor's Blueprint says otherwise.</summary>
    public const double DeploymentTime = 0.5;

    /// <summary>How far in front of the raider the near anchor stands, in centimetres.</summary>
    public const double Ahead = 120;

    /// <summary>How often the way is bent down when nothing is in reach.</summary>
    public const int Bends = 3;

    /// <summary>How far each bend turns it down, in degrees.</summary>
    public const double Bend = 4;

    /// <summary>How far below the surface found over a bend the raider then looks straight at, in centimetres.</summary>
    public const double BelowBend = 10;

    /// <summary>The upward part of a surface's normal from which on an anchor stands upright on it.</summary>
    public const double Floor = 0.1;

    /// <summary>The upward part of a surface's normal down to which it is a wall, on top of which an anchor goes if it can.</summary>
    public const double Wall = -0.28;

    /// <summary>The upward part of a surface's normal down to which an anchor stands out from it; below that it hangs.</summary>
    public const double Ceiling = -0.1;

    /// <summary>How far behind the front of a wall its top is looked for, in centimetres.</summary>
    public const double IntoWall = 10;

    /// <summary>How far above the room an anchor needs the search for the top of a wall starts, in centimetres.</summary>
    public const double AboveWall = 150;

    /// <summary>How far in front of a wall the way over its top has to be free, in centimetres.</summary>
    public const double BeforeWall = 100;

    /// <summary>The room above an anchor's foot that may be taken, in centimetres; at most half of what it needs.</summary>
    public const double Foot = 50;
}
