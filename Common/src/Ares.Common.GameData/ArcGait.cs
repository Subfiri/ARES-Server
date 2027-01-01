using System.Diagnostics.CodeAnalysis;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;

namespace Ares.Common.GameData;

/// <summary>
/// How a giant walks: no trained model moves it but forces on its body, worked out from the height it is to keep, the speed it is
/// to have and where its feet stand. Distances are in centimetres, times in seconds, and angles in degrees unless said otherwise.
/// Values without a stored one are the defaults of the game's classes.
/// </summary>
/// <param name="Heights">How high it carries its body.</param>
/// <param name="Speeds">What the speeds it is told to go at mean.</param>
/// <param name="Rhythm">When its legs step.</param>
/// <param name="Bob">How its body moves along with its steps.</param>
/// <param name="Groups">The groups its legs step in, in the order of their turns.</param>
/// <param name="Legs">Its legs.</param>
/// <param name="Stances">The states of how it stands.</param>
public sealed record ArcGait(
    ArcGaitHeights Heights,
    ArcGaitSpeeds Speeds,
    ArcGaitRhythm Rhythm,
    ArcGaitBob Bob,
    IReadOnlyList<ArcGaitSteps> Groups,
    ArcGaitLimbs Legs,
    ArcGaitStances Stances)
{
    /// <summary>How it finds the ground under it.</summary>
    public ArcGaitGround Ground { get; init; } = new();

    /// <summary>The force that holds it up.</summary>
    public ArcGaitSuspension Suspension { get; init; } = new();

    /// <summary>The force that gives it its speed.</summary>
    public ArcGaitMomentum Momentum { get; init; } = new();

    /// <summary>How it turns, and keeps itself upright.</summary>
    public ArcGaitOrientation Orientation { get; init; } = new();

    /// <summary>The force that moves its body along with its steps.</summary>
    public ArcGaitAnimation Animation { get; init; } = new();

    /// <summary>The force that pushes it off what its body touches.</summary>
    public ArcGaitAvoidance Avoidance { get; init; } = new();

    /// <summary>How it moves for a stomp, or null for one that has none.</summary>
    public ArcGaitStomp? Stomp { get; init; }

    /// <summary>What it feels the ground with below its body.</summary>
    [AllowNull]
    public IReadOnlyList<ArcGaitFeeler> Feelers { get; init => field = value ?? []; } = [];
}

/// <summary>How high a giant carries its body above the ground.</summary>
/// <param name="Least">The least height it is comfortable at.</param>
/// <param name="Most">The most height it is comfortable at.</param>
/// <param name="Reach">Above this its legs do not reach the ground any more.</param>
/// <param name="Panic">Below this it is close to the ground; negative for <paramref name="Least"/>.</param>
public sealed record ArcGaitHeights(double Least, double Most, double Reach, double Panic = -1);

/// <summary>The speeds a giant is told to go at, in centimetres per second.</summary>
/// <param name="VerySlow">The slowest.</param>
/// <param name="Slow">The one above it.</param>
/// <param name="Normal">The middle one.</param>
/// <param name="Fast">The one above it.</param>
/// <param name="VeryFast">The fastest.</param>
public sealed record ArcGaitSpeeds(double VerySlow, double Slow, double Normal, double Fast, double VeryFast)
{
    /// <summary>The speeds of the game's class.</summary>
    public static ArcGaitSpeeds Default { get; } = new(200, 500, 1000, 1500, 2000);
}

/// <summary>When the legs of a giant step.</summary>
/// <param name="CycleSeconds">How long all its legs take to step once, before its speed changes that.</param>
/// <param name="ByTurn">What the rhythm is multiplied with, by how fast it turns (radians per second).</param>
/// <param name="BySpeed">What the rhythm is multiplied with, by how fast it goes.</param>
/// <param name="Phased">Whether the groups share a cycle evenly.</param>
/// <param name="Scaled">Whether lifting and standing are shortened to a group's share of the cycle.</param>
/// <param name="Sharpness">How fast the rhythm follows its speed, per second.</param>
public sealed record ArcGaitRhythm(
    double CycleSeconds,
    IReadOnlyList<FloatCurveKey> ByTurn,
    IReadOnlyList<FloatCurveKey> BySpeed,
    bool Phased,
    bool Scaled,
    double Sharpness);

/// <summary>A place over time.</summary>
/// <param name="X">Its first number: forward, or the angle about that.</param>
/// <param name="Y">Its second number: to the right, or the angle about that.</param>
/// <param name="Z">Its third number: up, or the angle about that.</param>
public sealed record ArcGaitCurves(IReadOnlyList<FloatCurveKey> X, IReadOnlyList<FloatCurveKey> Y, IReadOnlyList<FloatCurveKey> Z);

/// <summary>A move and a turn over time.</summary>
/// <param name="Move">The move.</param>
/// <param name="Turn">The turn, in degrees about each axis.</param>
public sealed record ArcGaitMotion(ArcGaitCurves Move, ArcGaitCurves Turn);

/// <summary>How the body of a giant moves along with its steps.</summary>
/// <param name="FullSpeed">From this speed on it moves the most.</param>
/// <param name="Least">How fast that moves it while it stands, along each of its axes.</param>
/// <param name="Most">How fast that moves it at <paramref name="FullSpeed"/>, along each of its axes.</param>
/// <param name="Motion">The move over a cycle.</param>
/// <param name="ByShare">What it is multiplied with, by the share of <paramref name="FullSpeed"/> it has.</param>
public sealed record ArcGaitBob(double FullSpeed, Vector3D Least, Vector3D Most, ArcGaitMotion Motion, ArcGaitMotion ByShare);

/// <summary>
/// How a giant moves for a stomp, by the time since it began as a share of what its foot takes to come down. It goes on after
/// that. The leg that stomps points to the target, and this is for one that turns to the right for that: a mirror of it is for the left.
/// </summary>
/// <param name="Body">How far its body moves as seen along the way to the target, its height above the ground included, and how it is turned from that way.</param>
/// <param name="Along">The share of its way the foot has done.</param>
/// <param name="Height">How high the foot is above that way.</param>
/// <param name="Distance">How far from the target its middle goes.</param>
public sealed record ArcGaitStomp(ArcGaitMotion Body, IReadOnlyList<FloatCurveKey> Along, IReadOnlyList<FloatCurveKey> Height, IReadOnlyList<FloatCurveKey> Distance);

/// <summary>How the legs of a group step.</summary>
/// <param name="Lift">The share of a cycle a foot is in the air.</param>
/// <param name="Plant">The share of a cycle after which the foot of the group's first leg comes down.</param>
/// <param name="Stagger">How much later each next leg of the group steps, as a share of the cycle.</param>
/// <param name="Path">The way of a foot through the air: how far along it is, how far to the side and how high.</param>
/// <param name="Height">What the height is multiplied with, by the share of <see cref="PathDistance"/> the step is long.</param>
/// <param name="Towards">How much of <paramref name="Path"/>'s forward part is used, by the same.</param>
/// <param name="Outwards">What the way to the side is multiplied with, by the same.</param>
public sealed record ArcGaitSteps(
    double Lift,
    double Plant,
    double Stagger,
    ArcGaitCurves Path,
    IReadOnlyList<FloatCurveKey> Height,
    IReadOnlyList<FloatCurveKey> Towards,
    IReadOnlyList<FloatCurveKey> Outwards)
{
    /// <summary>How much of the way between hip and foot the reach of a leg is centred on, while standing.</summary>
    public double ReachStanding { get; init; } = 1;

    /// <summary>The same while running.</summary>
    public double ReachRunning { get; init; } = 0.75;

    /// <summary>From this speed on the reach changes.</summary>
    public double ReachFrom { get; init; } = 500;

    /// <summary>At this speed it changed fully.</summary>
    public double ReachTo { get; init; } = 1750;

    /// <summary>What the width of its stance is multiplied with.</summary>
    public double Width { get; init; } = 1;

    /// <summary>The share of the time a foot stands after which the place it stands on is where it belongs.</summary>
    public double Bias { get; init; } = 0.5;

    /// <summary>The most speed of a foot.</summary>
    public double Speed { get; init; } = 4000;

    /// <summary>How fast the place a foot comes down at may move.</summary>
    public double AdjustSpeed { get; init; } = 500;

    /// <summary>The square of how far a standing foot has to be from where it belongs to step.</summary>
    public double CareSquared { get; init; } = 160000;

    /// <summary>The square of how far a foot in the air has to be off to come down elsewhere.</summary>
    public double AdjustCareSquared { get; init; } = 6400;

    /// <summary>The most a foot lifts more than its path, as a share of the path's height.</summary>
    public double ExtraLift { get; init; } = 0.7;

    /// <summary>How many places of the way are looked at for what a foot has to clear, at most.</summary>
    public int LiftSamples { get; init; } = 8;

    /// <summary>How far apart they are, at least.</summary>
    public double LiftSpacing { get; init; } = 100;

    /// <summary>How far above what it clears a foot goes.</summary>
    public double LiftPadding { get; init; } = 10;

    /// <summary>How far from the middle of a leg the point is that its knee points to.</summary>
    public double PoleLength { get; init; } = 3000;

    /// <summary>From this length on a step has its full height.</summary>
    public double PathDistance { get; init; } = 1000;

    /// <summary>What the path is multiplied with then.</summary>
    public double PathScale { get; init; } = 1000;

    /// <summary>How much the way a foot comes down from bends out from the body.</summary>
    public double BendIn { get; init; } = 0.5;

    /// <summary>How much the way it is looked for beyond that bends out from the body.</summary>
    public double BendOut { get; init; } = -0.5;

    /// <summary>How long that way is, as a share of the leg.</summary>
    public double ApproachLength { get; init; } = 1;

    /// <summary>How far out from its hip a foot comes down from at least, as a share of its lower part's length.</summary>
    public double Spread { get; init; } = 1;
}

/// <summary>How the legs of a giant are built and stand.</summary>
/// <param name="PlatformRadius">How far its body reaches out for keeping its balance.</param>
/// <param name="PlatformHeight">How high it stands for that.</param>
/// <param name="Thickness">How thick the upper part of a leg is.</param>
/// <param name="Extension">The share of its length a leg stretches to at most.</param>
/// <param name="Soles">What a leg stands on: the first of them whose parts it has left.</param>
/// <param name="KeepOut">Where no foot comes down, in the body's space.</param>
/// <param name="Limbs">Each leg.</param>
public sealed record ArcGaitLimbs(
    double PlatformRadius,
    double PlatformHeight,
    double Thickness,
    double Extension,
    IReadOnlyList<ArcGaitSole> Soles,
    IReadOnlyList<ArcGaitSphere> KeepOut,
    IReadOnlyList<ArcGaitLimb> Limbs);

/// <summary>What a leg can stand on.</summary>
/// <param name="Radius">How large the foot is.</param>
/// <param name="Capacity">What the leg can do on it.</param>
public sealed record ArcGaitSole(double Radius, ArcGaitCapacity Capacity);

/// <summary>What a standing leg does for the body.</summary>
/// <param name="Strength">The share of the body's weight it carries.</param>
/// <param name="Reach">What <see cref="ArcGaitHeights.Reach"/> is multiplied with.</param>
/// <param name="Most">What <see cref="ArcGaitHeights.Most"/> is multiplied with.</param>
/// <param name="Least">What <see cref="ArcGaitHeights.Least"/> is multiplied with.</param>
/// <param name="Panic">What <see cref="ArcGaitHeights.Panic"/> is multiplied with.</param>
/// <param name="Stickiness">What the distance a foot steps at is multiplied with.</param>
/// <param name="Speed">What its speed is multiplied with.</param>
public sealed record ArcGaitCapacity(double Strength, double Reach, double Most, double Least, double Panic, double Stickiness, double Speed)
{
    /// <summary>What a contact counts for that is no leg.</summary>
    public static ArcGaitCapacity Default { get; } = new(1, 1, 1, 1, 1, 1, 1);
}

/// <summary>A ball in the body's space.</summary>
/// <param name="Middle">Its middle.</param>
/// <param name="Radius">Its radius.</param>
public sealed record ArcGaitSphere(Vector3D Middle, double Radius);

/// <summary>A leg of a giant. Its places are those at rest, in the body's space.</summary>
/// <param name="UpperPartId">Its upper part.</param>
/// <param name="LowerPartId">Its lower part.</param>
/// <param name="Hip">Where the upper part hangs from the body.</param>
/// <param name="Knee">Where the lower part hangs from the upper one.</param>
/// <param name="Footings">Where it ends on each of <see cref="ArcGaitLimbs.Soles"/>.</param>
public sealed record ArcGaitLimb(int UpperPartId, int LowerPartId, Vector3D Hip, Vector3D Knee, IReadOnlyList<ArcGaitFooting> Footings);

/// <summary>Where a leg ends that stands on one of its soles.</summary>
/// <param name="Place">Its end at rest, in the body's space.</param>
/// <param name="Offset">Where its end is seen from the ground under it, along the way out from the body, to the right of that and up.</param>
/// <param name="Needs">The parts it needs for that.</param>
public sealed record ArcGaitFooting(Vector3D Place, Vector3D Offset, IReadOnlyList<int> Needs);

/// <summary>The states of how a giant stands, one of which it is always in.</summary>
/// <param name="First">The state it starts in, by its index.</param>
/// <param name="States">The states.</param>
public sealed record ArcGaitStances(int First, IReadOnlyList<ArcGaitStance> States);

/// <summary>A state of how a giant stands.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Changes">What it changes when it begins. A change stays until another state changes the same.</param>
/// <param name="Next">What ends it, the first that holds.</param>
public sealed record ArcGaitStance(string Name, IReadOnlyList<ArcGaitStanceChange> Changes, IReadOnlyList<ArcGaitStanceEnd> Next)
{
    /// <summary>All its legs step once as it begins, at least this high; null when none has to.</summary>
    public double? StepHeight { get; init; }

    /// <summary>Whether legs in the air step again as well.</summary>
    public bool StepsAgain { get; init; }
}

/// <summary>What a state changes.</summary>
/// <param name="Legs">The legs whose stance it changes.</param>
/// <param name="Width">What the width of the stance is multiplied with.</param>
/// <param name="Care">What the distance a foot steps at is multiplied with.</param>
/// <param name="Heights">What it multiplies the comfortable heights with; null when it leaves them.</param>
public sealed record ArcGaitStanceChange(ArcGaitStanceLegs Legs, double Width, double Care, ArcGaitStanceHeights? Heights);

/// <summary>What a state multiplies the comfortable heights with.</summary>
/// <param name="Least">What the least is multiplied with.</param>
/// <param name="Most">What the most is multiplied with.</param>
/// <param name="LeastNearMost">Whether the least comes right below the most instead.</param>
public sealed record ArcGaitStanceHeights(double Least, double Most, bool LeastNearMost);

/// <summary>Legs whose stance a state changes.</summary>
public enum ArcGaitStanceLegs
{
    /// <summary>All of them.</summary>
    All,

    /// <summary>The front ones.</summary>
    Front,

    /// <summary>All but the front ones.</summary>
    AllButFront,
}

/// <summary>What ends a state.</summary>
/// <param name="To">The state that follows, by its index.</param>
/// <param name="Cause">What ends it.</param>
/// <param name="Value">The speed, or the time since it began.</param>
public sealed record ArcGaitStanceEnd(int To, ArcGaitStanceCause Cause, double Value);

/// <summary>A cause that ends a state.</summary>
public enum ArcGaitStanceCause
{
    /// <summary>It goes slower than a speed.</summary>
    Slower,

    /// <summary>It goes at a speed or faster.</summary>
    Faster,

    /// <summary>Some time passed.</summary>
    Later,

    /// <summary>A leg is told to make a move of its own, such as a stomp.</summary>
    Move,

    /// <summary>No leg is told to any more.</summary>
    NoMove,

    /// <summary>It dies.</summary>
    Death,
}

/// <summary>What a giant feels the ground with: a ball that goes from one place to another.</summary>
/// <param name="From">Where it starts, in the body's space.</param>
/// <param name="To">Where it ends, in the body's space.</param>
/// <param name="Radius">Its radius.</param>
public sealed record ArcGaitFeeler(Vector3D From, Vector3D To, double Radius);

/// <summary>How a giant finds the ground under it.</summary>
public sealed record ArcGaitGround
{
    /// <summary>The share of the way the ground's place follows in a step.</summary>
    public double PlaceShare { get; init; } = 0.2;

    /// <summary>The share of the way the ground's slope follows in a step.</summary>
    public double SlopeShare { get; init; } = 0.05;

    /// <summary>How thick the ball is that looks for the ground below its middle.</summary>
    public double Radius { get; init; } = 345;

    /// <summary>The size of a cell of the ground it walks on.</summary>
    public double CellSize { get; init; } = 100;

    /// <summary>How far ahead it looks for high ground.</summary>
    public double Ahead { get; init; } = 930;

    /// <summary>How far around its middle it looks for that.</summary>
    public double Around { get; init; } = 545;

    /// <summary>How far around the end of that way it looks.</summary>
    public double AroundAhead { get; init; } = 200;

    /// <summary>Ground this far above its middle is none.</summary>
    public double Above { get; init; } = 956;

    /// <summary>The cosine of the slope up to which a foot counts in full.</summary>
    public double SteepCosine { get; init; } = 0.55;

    /// <summary>What a foot on a wall counts.</summary>
    public double WallShare { get; init; } = 0.1;

    /// <summary>What a foot right in front counts.</summary>
    public double FrontShare { get; init; } = 2.55;

    /// <summary>What a foot right behind counts.</summary>
    public double BackShare { get; init; } = 0.33;

    /// <summary>The share of the comfortable heights at their upper end where it gets uncomfortable.</summary>
    public double SoftTop { get; init; } = 0.4;

    /// <summary>The share of the comfortable heights at their lower end where it gets uncomfortable.</summary>
    public double SoftBottom { get; init; } = 0.4;

    /// <summary>How far outside its feet its middle may be for it to keep its balance.</summary>
    public double Margin { get; init; } = 50;
}

/// <summary>The force that holds a giant up. Shares of gravity are multiples of it.</summary>
public sealed record ArcGaitSuspension
{
    /// <summary>The most it pushes up.</summary>
    public double MostUp { get; init; } = 2.35;

    /// <summary>How much it eases off when it would rise past the height it wants.</summary>
    public double Braking { get; init; } = 0.98;

    /// <summary>The most it pulls down.</summary>
    public double MostDown { get; init; } = 1.2;

    /// <summary>The height it wants, as a share of the way from the least to the most comfortable one.</summary>
    public double Favourite { get; init; } = 0.33;

    /// <summary>The time it takes to get there.</summary>
    public double FavouriteSeconds { get; init; } = 3.14;

    /// <summary>How hard it goes there.</summary>
    public double FavouriteStrength { get; init; } = 0.7;

    /// <summary>How hard it slows down moves up and down.</summary>
    public double Stillness { get; init; } = 1.3;

    /// <summary>Rising faster than this it does not push any more.</summary>
    public double RiseSpeed { get; init; } = 432.1;

    /// <summary>What share of its speed over the ground that rises with.</summary>
    public double RiseShare { get; init; } = 0.5;

    /// <summary>What is left of it when all its legs are stunned.</summary>
    public double Stunned { get; init; } = 0.8;
}

/// <summary>The force that gives a giant its speed.</summary>
public sealed record ArcGaitMomentum
{
    /// <summary>The time it takes to reach a speed.</summary>
    public double Seconds { get; init; } = 1;

    /// <summary>How hard it brakes, in units of 1000 centimetres per second squared.</summary>
    public double Braking { get; init; } = 1;

    /// <summary>What is left of its force right above the ground.</summary>
    public double LowShare { get; init; } = 0.7;

    /// <summary>What is left of its speed where it is not comfortable.</summary>
    public double UncomfortableShare { get; init; } = 0.8;

    /// <summary>What is left of its speed in the sharpest turn of its way.</summary>
    public double CurveShare { get; init; } = 0.2;

    /// <summary>What is left of it when all its legs are stunned.</summary>
    public double Stunned { get; init; } = 0.75;
}

/// <summary>How fast a giant forgets how its speed changed.</summary>
/// <param name="Keep">What share it keeps each step.</param>
/// <param name="Take">What share of the new change it takes.</param>
public sealed record ArcGaitFilter(double Keep, double Take);

/// <summary>How a giant turns and keeps itself upright.</summary>
public sealed record ArcGaitOrientation
{
    /// <summary>What share of the angle it was told to face something within it uses.</summary>
    public double FacingShare { get; init; } = 0.8;

    /// <summary>How long it waits before it turns to something new.</summary>
    public double FacingLag { get; init; } = 0.89;

    /// <summary>The most it looks up or down.</summary>
    public double MostPitch { get; init; } = 14;

    /// <summary>The cosine of how far something new has to be off for it to wait.</summary>
    public double LagCosine { get; init; } = 0.9563048;

    /// <summary>The angle, in radians, over which it slows down as it gets to where it turns, for each radian per second.</summary>
    public double Settle { get; init; } = 0.12;

    /// <summary>The most it turns, in radians per second.</summary>
    public double MostSpeed { get; init; } = 1;

    /// <summary>How much of the ground's slope along its way it takes on, by that slope.</summary>
    public IReadOnlyList<FloatCurveKey> Pitch { get; init; } = [];

    /// <summary>How much of the ground's slope across its way it takes on, by that slope.</summary>
    public IReadOnlyList<FloatCurveKey> Roll { get; init; } = [];

    /// <summary>What both are multiplied with.</summary>
    public double SlopeShare { get; init; } = 1;

    /// <summary>What is left of its strength to turn without any leg on the ground.</summary>
    public double LeastStrength { get; init; } = 0.1;

    /// <summary>What is left of it right above the ground.</summary>
    public double LowShare { get; init; } = 0.2;

    /// <summary>How much of the speed it wants, instead of the one it has, it leans by.</summary>
    public double WantedShare { get; init; } = 0.8;

    /// <summary>The change of speed it starts to lean at.</summary>
    public double LeanFrom { get; init; } = 100;

    /// <summary>The change of speed it leans the most at.</summary>
    public double LeanTo { get; init; } = 600;

    /// <summary>The least it leans.</summary>
    public double LeastLean { get; init; } = 4;

    /// <summary>The most it leans.</summary>
    public double MostLean { get; init; } = 35;

    /// <summary>How much a change has to go the same way as the ones before.</summary>
    public double Alignment { get; init; } = 0.4;

    /// <summary>A change below this does not count.</summary>
    public double LeastChange { get; init; } = 2;

    /// <summary>What it keeps while its speed does not change.</summary>
    public ArcGaitFilter Steady { get; init; } = new(0.85, 1);

    /// <summary>What it keeps when it changes another way or more than before.</summary>
    public ArcGaitFilter Fresh { get; init; } = new(0.66, 1.1);

    /// <summary>What it keeps when it goes on changing the same way.</summary>
    public ArcGaitFilter Same { get; init; } = new(0.7, 1);

    /// <summary>What is left of it when all its legs are stunned.</summary>
    public double Stunned { get; init; } = 0.7;
}

/// <summary>The force that moves the body of a giant along with its steps.</summary>
public sealed record ArcGaitAnimation
{
    /// <summary>How much of the speed it wants, instead of the one it has, counts.</summary>
    public double WantedShare { get; init; } = 0.2;

    /// <summary>What share of the last step's force counts as its own move.</summary>
    public double Memory { get; init; } = 0.22;

    /// <summary>How hard it goes to a height it was told to be at.</summary>
    public double HeightStrength { get; init; } = 0.2;

    /// <summary>What is left of it when all its legs are stunned.</summary>
    public double Stunned { get; init; } = 0.5;
}

/// <summary>The force that pushes a giant off what its body touches.</summary>
public sealed record ArcGaitAvoidance
{
    /// <summary>How much stronger it gets each step.</summary>
    public double Growth { get; init; } = 0.05;

    /// <summary>The most it pushes to the side, in centimetres per second squared.</summary>
    public double Aside { get; init; } = 900;

    /// <summary>The most it pushes up, in centimetres per second squared.</summary>
    public double Up { get; init; } = 63;

    /// <summary>At this speed to the side it does not push any more.</summary>
    public double AsideSpeed { get; init; } = 333;

    /// <summary>At this speed up it does not push any more.</summary>
    public double UpSpeed { get; init; } = 222;
}
