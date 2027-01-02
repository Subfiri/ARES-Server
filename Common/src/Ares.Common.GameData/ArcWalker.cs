using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using Ares.Structs.Core.Geometry;

namespace Ares.Common.GameData;

/// <summary>The moving bodies of an ARC that walks on legs, and the joints between them.</summary>
/// <param name="ArcClass">The ARC's Blueprint class path.</param>
/// <param name="Bodies">Its moving bodies: the one the legs hang from first, then every other after its parent.</param>
public sealed record ArcWalker(string ArcClass, IReadOnlyList<ArcWalkerBody> Bodies)
{
    /// <summary>
    /// The parts that sit on a moving body without being one and that the server moves once they broke off, such as armor;
    /// none in game data extracted before there were any.
    /// </summary>
    [AllowNull]
    public IReadOnlyList<ArcWalkerPart> Carried { get; init => field = value ?? []; } = [];

    /// <summary>The shapes of its parts that shots meet, armor included; none in game data extracted before there were any.</summary>
    [AllowNull]
    public IReadOnlyList<ArcBodyShape> Shapes { get; init => field = value ?? []; } = [];

    /// <summary>The points on its parts that explosions look at; none in game data extracted before there were any.</summary>
    [AllowNull]
    public IReadOnlyList<ArcSurfacePoints> SurfacePoints { get; init => field = value ?? []; } = [];

    /// <summary>What its feet do to those near them; null for one whose feet do nothing, and in game data extracted before there was any.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ArcTrample? Trample { get; init; }

    /// <summary>What it does to players it runs into; null for one that does nothing, and in game data extracted before there was any.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ArcBodyHit? BodyHit { get; init; }

    /// <summary>How it walks by the forces on its body; null for one that a trained model moves, and in game data extracted before there was any.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ArcGait? Gait { get; init; }

    /// <summary>Where it goes by itself; null for one that does not choose that this way, and in game data extracted before there was any.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ArcMoves? Moves { get; init; }
}

/// <summary>A part that sits on a moving body of a walking ARC.</summary>
/// <param name="PartId">The part.</param>
/// <param name="BodyPartId">The part whose body it sits on.</param>
/// <param name="Location">Where it is at rest in the space of the first body, in centimetres.</param>
public sealed record ArcWalkerPart(int PartId, int BodyPartId, Vector3D Location)
{
    /// <summary>How it is turned at rest in the space of the first body; null in game data extracted before there was any.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Quaternion? Rotation { get; init; }

    /// <summary>Whether nothing can be found in it: the server moves it because it is too large for clients to let it fall by themselves.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Empty { get; init; }
}

/// <summary>One moving body of a walking ARC. Places are in centimetres in the body's own space unless said otherwise.</summary>
/// <param name="PartId">The part it moves (<see cref="Ares.Structs.Game.Enemies.ArcDamagePart.PartId"/>).</param>
/// <param name="Bone">The part's bone.</param>
/// <param name="Joint">The joint it hangs from; null for the first body.</param>
/// <param name="Rotation">How it is turned against its parent in the reference pose.</param>
/// <param name="Foot">Where the foot at its end is; null for a body without a foot.</param>
public sealed record ArcWalkerBody(int PartId, string Bone, ArcWalkerJoint? Joint, Quaternion Rotation, Vector3D? Foot)
{
    /// <summary>What it weighs, in kilograms; null for one whose weight comes from its shapes, and in game data extracted before there was any.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? Mass { get; init; }

    /// <summary>The radius of the ball its weight is spread over, in centimetres, for a body that nothing touches; null for one that has shapes, and in game data extracted before there was any.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? BallRadius { get; init; }
}

/// <summary>
/// The joint between a body and its parent. Both ends have a frame, given by where it is and its first two axes: the joint
/// twists about the first, and swings about the third (swing 1) and the second (swing 2).
/// </summary>
/// <param name="ParentPartId">The parent's part.</param>
/// <param name="Child">The frame at the body.</param>
/// <param name="Parent">The frame at the parent.</param>
/// <param name="Swing1">Farthest swing 1, in degrees; 0 when it cannot, 180 when nothing limits it.</param>
/// <param name="Swing2">Farthest swing 2, in degrees; 0 when it cannot, 180 when nothing limits it.</param>
/// <param name="Twist">Farthest twist, in degrees; 0 when it cannot, 180 when nothing limits it.</param>
public sealed record ArcWalkerJoint(int ParentPartId, ArcJointFrame Child, ArcJointFrame Parent, double Swing1, double Swing2, double Twist)
{
    /// <summary>What turns a joint to where it is wanted that can twist all the way round; null for any other joint, for one without a drive, and in game data extracted before there was any.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ArcJointSpring? Spring { get; init; }

    /// <summary>
    /// Whether the other way round is what a network that was trained with mirrored legs means by its swing 1 and its twist.
    /// Null in game data extracted before there was any.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Mirrored { get; init; }
}

/// <summary>What turns a joint to where it is wanted, measured by the turning it causes and not by force.</summary>
/// <param name="Stiffness">How hard it pulls to where the joint should be.</param>
/// <param name="Damping">How hard it brakes.</param>
/// <param name="MostForce">The most it gives; null when nothing limits it.</param>
public sealed record ArcJointSpring(double Stiffness, double Damping, double? MostForce);

/// <summary>One end of a joint, in its body's space.</summary>
/// <param name="Location">Where it is, in centimetres.</param>
/// <param name="Primary">Its first axis.</param>
/// <param name="Secondary">Its second axis.</param>
public sealed record ArcJointFrame(Vector3D Location, Vector3D Primary, Vector3D Secondary);
