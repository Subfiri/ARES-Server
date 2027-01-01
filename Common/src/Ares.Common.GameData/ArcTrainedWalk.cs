using System.Collections.Immutable;
using System.Text.Json.Serialization;
using Ares.Structs.Core.Geometry;

namespace Ares.Common.GameData;

/// <summary>
/// A way of walking an ARC learned: a neural network that reads what the ARC feels and sees and sets where its joints turn,
/// and everything that was fixed while it learned. Its weights are in a file of their own (<see cref="WeightsFile"/>).
/// </summary>
/// <param name="Name">The name of the network's asset.</param>
/// <param name="ArcClass">The ARC's Blueprint class path.</param>
/// <param name="Gait">When the ARC walks this way.</param>
/// <param name="Maimed">Whether it is for an ARC that lost a part of a leg.</param>
/// <param name="PointLayers">How many values each layer gives that looks at one point of the surroundings at a time.</param>
/// <param name="Layers">How many values each layer after those gives; the last one gives the actions.</param>
/// <param name="Features">How many values <paramref name="Senses"/> give together.</param>
/// <param name="BodyLength">The length distances are measured in, in centimetres.</param>
/// <param name="DecisionsPerSecond">How often the network is asked.</param>
/// <param name="Ahead">How far ahead the place lies it is told to go to.</param>
/// <param name="Senses">What it feels, in the order the network reads it.</param>
/// <param name="Sight">How it sees the surroundings.</param>
/// <param name="Drives">How its actions move the joints.</param>
public sealed record ArcTrainedWalk(
    string Name,
    string ArcClass,
    ArcTrainedGait Gait,
    bool Maimed,
    ImmutableArray<int> PointLayers,
    ImmutableArray<int> Layers,
    int Features,
    double BodyLength,
    double DecisionsPerSecond,
    ArcWalkAhead Ahead,
    ImmutableArray<ArcWalkSense> Senses,
    ArcWalkSight Sight,
    ArcWalkDrives Drives)
{
    /// <summary>How many values a point has: where it is and which way its surface faces.</summary>
    public const int PointValues = 6;

    private const string WeightsFolder = "arc-trained-walks";
    private const string WeightsExtension = ".weights";

    /// <summary>The game data file with the weights: for each layer its weights, row by row, then what it adds, as little-endian 32-bit floats.</summary>
    [JsonIgnore]
    public string WeightsFile => $"{WeightsFolder}/{Name}{WeightsExtension}";

    /// <summary>How many actions the network gives.</summary>
    [JsonIgnore]
    public int Actions => Layers[^1];

    /// <summary>How many values each layer reads and gives, the ones that look at points first.</summary>
    /// <returns>The layers.</returns>
    public IReadOnlyList<(int Inputs, int Outputs)> Shape()
    {
        List<(int Inputs, int Outputs)> shape = [];
        int inputs = PointValues;
        foreach (int outputs in PointLayers)
        {
            shape.Add((inputs, outputs));
            inputs = outputs;
        }

        inputs += Features;
        foreach (int outputs in Layers)
        {
            shape.Add((inputs, outputs));
            inputs = outputs;
        }

        return shape;
    }

    /// <summary>How many numbers the weights file holds.</summary>
    /// <returns>The count.</returns>
    public int WeightCount() => Shape().Sum(layer => (layer.Inputs + 1) * layer.Outputs);
}

/// <summary>When an ARC walks a way it learned.</summary>
public enum ArcTrainedGait
{
    /// <summary>At the slower speeds.</summary>
    Walk = 0,

    /// <summary>At the faster speeds.</summary>
    Sprint = 1,

    /// <summary>While it turns on the spot or stands.</summary>
    Stand = 2,

    /// <summary>While it holds itself down to shell the ground.</summary>
    Siege = 3,
}

/// <summary>How far ahead the place lies an ARC is told to go to.</summary>
/// <param name="Least">The nearest it lies, in centimetres, unless the way ends before.</param>
/// <param name="Most">The farthest it lies, in centimetres.</param>
/// <param name="Arrival">How near the end of its way it has arrived, in centimetres; null where the one who sends it decides.</param>
public sealed record ArcWalkAhead(double Least, double Most, double? Arrival);

/// <summary>Something an ARC feels while it walks a way it learned.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(ArcMotionSense), "motion")]
[JsonDerivedType(typeof(ArcTouchSense), "touch")]
[JsonDerivedType(typeof(ArcPaceSense), "pace")]
[JsonDerivedType(typeof(ArcBehaviorSense), "behavior")]
[JsonDerivedType(typeof(ArcStuckSense), "stuck")]
[JsonDerivedType(typeof(ArcTurnStuckSense), "turnStuck")]
[JsonDerivedType(typeof(ArcTurnPaceSense), "turnPace")]
[JsonDerivedType(typeof(ArcGoalSense), "goal")]
[JsonDerivedType(typeof(ArcDriveSense), "drives")]
[JsonDerivedType(typeof(ArcActionSense), "actions")]
public abstract record ArcWalkSense;

/// <summary>How its body and legs are placed, turned and moving, and how high its feet are.</summary>
/// <param name="BodySpeed">The body's speed that counts as one, in cm/s.</param>
/// <param name="PartSpeed">The speed of a part against the body that counts as one, in cm/s.</param>
/// <param name="FootHeight">The height of a foot over the ground that counts as one, which is the most it feels, in centimetres.</param>
/// <param name="Touches">Whether it also feels which parts touch something.</param>
/// <param name="Missing">What every value of a part that broke off is.</param>
public sealed record ArcMotionSense(double BodySpeed, double PartSpeed, double FootHeight, bool Touches, double Missing) : ArcWalkSense;

/// <summary>How its body moves, and what pushes each part and where.</summary>
public sealed record ArcTouchSense : ArcWalkSense;

/// <summary>How fast it should go.</summary>
/// <param name="MostSpeed">The speed that counts as one, in cm/s.</param>
/// <param name="Way">Whether it also feels which way along the ground.</param>
/// <param name="Facing">Whether it also feels which way to face along the ground.</param>
public sealed record ArcPaceSense(double MostSpeed, bool Way, bool Facing) : ArcWalkSense;

/// <summary>Which of some things it is doing.</summary>
/// <param name="Behaviors">Their names.</param>
public sealed record ArcBehaviorSense(ImmutableArray<string> Behaviors) : ArcWalkSense
{
    /// <summary>It turns on the spot.</summary>
    public const string Turning = "Rotate";

    /// <summary>It stands.</summary>
    public const string Standing = "Stop";
}

/// <summary>How long it has not been getting anywhere.</summary>
/// <param name="Radius">How far it has to get from where it was stuck to be free, in centimetres.</param>
/// <param name="Seconds">The time that counts as one, which is the most it feels.</param>
/// <param name="LeastSpeed">The mean speed toward its goal below which it is stuck, in cm/s.</param>
public sealed record ArcStuckSense(double Radius, double Seconds, double LeastSpeed) : ArcWalkSense;

/// <summary>How long it has not been able to turn.</summary>
/// <param name="Angle">How far it has to turn from where it was stuck to be free, in degrees.</param>
/// <param name="Seconds">The time that counts as one, which is the most it feels.</param>
/// <param name="LeastSpeed">The mean turning speed below which it is stuck, in degrees per second.</param>
/// <param name="Facing">How near the way it should face it is done, in degrees.</param>
public sealed record ArcTurnStuckSense(double Angle, double Seconds, double LeastSpeed, double Facing) : ArcWalkSense;

/// <summary>How fast it should turn and which way; 0 while it faces near enough where it should.</summary>
/// <param name="MostSpeed">The turning speed that counts as one, in degrees per second.</param>
/// <param name="Facing">How near the way it should face that is, in degrees.</param>
public sealed record ArcTurnPaceSense(double MostSpeed, double Facing) : ArcWalkSense;

/// <summary>Where the places are it goes to and looks at.</summary>
/// <param name="Lengths">The distance that counts as one, which is the most it feels, in body lengths.</param>
/// <param name="Frames">How many of the last decisions it remembers the places of.</param>
/// <param name="Place">Whether it feels where it goes.</param>
/// <param name="Focus">Whether it feels what it looks at.</param>
public sealed record ArcGoalSense(double Lengths, int Frames, bool Place, bool Focus) : ArcWalkSense;

/// <summary>How far the damping of its joints had risen while it learned, which is all the way.</summary>
public sealed record ArcDriveSense : ArcWalkSense;

/// <summary>What it decided last.</summary>
public sealed record ArcActionSense : ArcWalkSense;

/// <summary>How an ARC sees its surroundings: it looks along a few random ways at a time and remembers the last points it saw.</summary>
/// <param name="Points">How many points it remembers.</param>
/// <param name="RaysPerStep">How many ways it looks each step of the physics.</param>
/// <param name="Reach">How far it looks, in centimetres.</param>
/// <param name="Lengths">The distance that counts as one, which is the most it sees, in body lengths.</param>
/// <param name="Lead">How many seconds of its own way ahead it looks from.</param>
/// <param name="Cones">Where it looks; each is as likely as the others.</param>
public sealed record ArcWalkSight(int Points, int RaysPerStep, double Reach, double Lengths, double Lead, ImmutableArray<ArcWalkCone> Cones);

/// <summary>Where an ARC looks, in the space of its body: angles on a ball around a place, in degrees.</summary>
/// <param name="Offset">The place, in centimetres.</param>
/// <param name="Turn">How the ball is turned.</param>
/// <param name="LeastAround">The least angle around the ball's up axis, from its front.</param>
/// <param name="MostAround">The largest angle around it.</param>
/// <param name="LeastDown">The least angle down from the up axis.</param>
/// <param name="MostDown">The largest angle down from it.</param>
public sealed record ArcWalkCone(Vector3D Offset, Rotator Turn, double LeastAround, double MostAround, double LeastDown, double MostDown);

/// <summary>How the actions of a way of walking move the joints.</summary>
/// <param name="Stiffness">How hard the drive of a joint pulls it to where it should be.</param>
/// <param name="Damping">How hard it brakes.</param>
/// <param name="MostForce">The most it gives.</param>
/// <param name="Range">How much of its limit a joint turns at an action of one.</param>
/// <param name="Mirrored">Whether the legs on the left turn the other way in the two swings that are not along them.</param>
/// <param name="Seconds">How long a joint takes to get where an action wants it.</param>
/// <param name="Twist">How hard the body can be turned by itself; 0 for a walk that does not.</param>
public sealed record ArcWalkDrives(double Stiffness, double Damping, double MostForce, double Range, bool Mirrored, double Seconds, double Twist)
{
    /// <summary>The swing 1 of a hip in degrees that <see cref="Range"/> is a share of; null where that is the limit of the joint, which stops it there in any case.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? Swing1 { get; init; }

    /// <summary>How well the lower parts of its legs hold on the ground, which the first actions decide, one for each leg; null for a walk that does not decide that.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ArcWalkGrip? Grip { get; init; }
}

/// <summary>How an action sets the friction of a part. The ground's own friction counts where that is larger.</summary>
/// <param name="Least">The friction at an action of minus one.</param>
/// <param name="Most">The friction at an action of one.</param>
public sealed record ArcWalkGrip(double Least, double Most);
