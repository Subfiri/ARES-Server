using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;

namespace Ares.WalkTraining.Recording;

/// <summary>A leg at a moment.</summary>
/// <param name="Pose">Where its parts are.</param>
/// <param name="Sole">How far the lowest corner of its foot is over the ground, in centimetres; below 0 when it is in the ground.</param>
internal readonly record struct WalkLeg(ArcLegPose Pose, double Sole);

/// <summary>An ARC at a moment of its walk.</summary>
/// <param name="Place">Where its body is, in centimetres.</param>
/// <param name="Turn">How its body is turned.</param>
/// <param name="Velocity">How fast its body moves, in centimetres per second.</param>
/// <param name="Spin">How fast its body turns, in radians per second about the world's axes.</param>
/// <param name="Off">How far it is off its way, in centimetres.</param>
/// <param name="Legs">Its legs, in the order of its body's.</param>
internal sealed record WalkMoment(Double3 Place, Quaternion Turn, Double3 Velocity, Double3 Spin, double Off, WalkLeg[] Legs)
{
    /// <summary>How high its body is over its lowest foot, in centimetres.</summary>
    public double Height => Place.Z - Legs.Min(static leg => leg.Pose.Foot.Z);
}

/// <summary>A walk, moment after moment from its first step on.</summary>
/// <param name="StepSeconds">The time between two moments.</param>
/// <param name="Moments">The moments.</param>
internal sealed record WalkRecording(double StepSeconds, IReadOnlyList<WalkMoment> Moments)
{
    /// <summary>When it fell over, in seconds; null when it never did.</summary>
    public double? Fell { get; init; }

    /// <summary>Whether it got to the end of its way; null where the way has none.</summary>
    public bool? Arrived { get; init; }

    /// <summary>The pushes it got.</summary>
    public IReadOnlyList<Places.WalkPush> Pushes { get; init; } = [];
}
