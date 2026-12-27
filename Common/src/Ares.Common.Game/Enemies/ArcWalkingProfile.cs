namespace Ares.Common.Game.Enemies;

/// <summary>
/// How an ARC walks on its legs. Its body follows its way over the ground, and its feet step in turn onto the ground ahead
/// of it. Idle it walks along its spawner's route; alert it turns to what it noticed or goes there, in combat it goes after
/// its target.
/// </summary>
/// <param name="BodyRadius">Radius of the sphere other ARCs meet, in centimetres.</param>
/// <param name="Mass">Its mass, in kilograms.</param>
/// <param name="Height">How far its middle is above the ground its feet stand on, in centimetres.</param>
/// <param name="IdleSpeed">Its top speed on its route, in centimetres per second.</param>
/// <param name="AlertSpeed">Its top speed on the way to where it noticed something, in centimetres per second.</param>
/// <param name="ChaseSpeed">Its top speed in combat, in centimetres per second.</param>
/// <param name="Acceleration">How fast it speeds up and slows down, in centimetres per second squared.</param>
/// <param name="TurnRate">Fastest turn, in degrees per second.</param>
/// <param name="StopDistance">How near to its target it stops, in centimetres.</param>
/// <param name="ReplanSeconds">Seconds between two looks for a way to a target that moves.</param>
/// <param name="Stance">Where its feet stand under it.</param>
/// <param name="Strides">How it steps at some speeds, slowest first; between two of them it steps in between.</param>
/// <param name="Climbs">Its speed on some slopes, from the steepest downhill (negative) to the steepest uphill; between two of them it is in between.</param>
/// <param name="Limps">How it walks once it lost a leg, two legs and so on; with more lost than there are of them, as with the last.</param>
public sealed record ArcWalkingProfile(double BodyRadius, double Mass, double Height, double IdleSpeed, double AlertSpeed, double ChaseSpeed, double Acceleration, double TurnRate,
    double StopDistance, double ReplanSeconds, IReadOnlyList<ArcFootStance> Stance, IReadOnlyList<ArcStrideStep> Strides, IReadOnlyList<ArcClimb> Climbs,
    IReadOnlyList<ArcLimp> Limps) : IArcMovement
{
    /// <summary>How far its body reaches below its middle, in centimetres: it keeps that much room above the ground, and lies that high once it is dead.</summary>
    public double Belly { get; init; } = 60;

    /// <summary>How high its legs end above the ground a foot stands on, in centimetres; 0 where the foot is the end of the leg.</summary>
    public double AnkleHeight { get; init; }

    /// <summary>How much higher than <see cref="Height"/> its middle is while it stands, in centimetres: it lowers itself to walk.</summary>
    public double Rise { get; init; }

    /// <summary>How far it leans to the outside of a turn, in degrees for each degree per second it turns.</summary>
    public double Lean { get; init; }

    /// <summary>How it wanders about when it has no route to walk, or null for an ARC that stands then.</summary>
    public ArcWandering? Wandering { get; init; }

    /// <summary>The head that turns on its body, or null for an ARC that looks where its body faces.</summary>
    public ArcTurningHead? Head { get; init; }

    /// <summary>How it moves about near its target in combat, or null for an ARC that only stops there.</summary>
    public ArcManeuverProfile? Maneuvers { get; init; }

    /// <summary>How far from under its middle its farthest foot stands, in centimetres.</summary>
    public double FeetRadius => Stance.Max(foot => Math.Sqrt((foot.Forward * foot.Forward) + (foot.Right * foot.Right)));

    /// <summary>How it meets other ARCs: its sphere pushes them away, and nothing moves it.</summary>
    public ArcContactProfile Contact { get; } = ArcContactProfile.For(BodyRadius);

    double? IArcMovement.GroundHeight => Height;

    /// <summary>Its body hangs above the ground on its legs, lower than its sphere is wide.</summary>
    double IArcMovement.PassRadius => Height / 2;
}

/// <summary>How a walking ARC wanders about without a route: from one place near where it came to to another, with a rest at each.</summary>
/// <param name="Radius">How far from where it came to those places are at most, in centimetres.</param>
/// <param name="Least">How far from each other they are at least, in centimetres.</param>
/// <param name="RestSeconds">How long it stands at each.</param>
public sealed record ArcWandering(double Radius, double Least, double RestSeconds);

/// <summary>A head that turns to the sides on a walking ARC's body.</summary>
/// <param name="Bone">Its bone.</param>
/// <param name="TurnRate">Fastest turn, in degrees per second.</param>
/// <param name="GunTilt">How far the gun it carries tilts up and down, in degrees.</param>
public sealed record ArcTurningHead(string Bone, double TurnRate, double GunTilt)
{
    /// <summary>How far it hangs to its right while the ARC staggers, in degrees, to its left below zero; zero for one that does not hang.</summary>
    public double SlumpDegrees { get; init; }
}

/// <summary>Where one foot stands, as seen from above, and when it steps.</summary>
/// <param name="Bone">The bone of the leg's lower part.</param>
/// <param name="Forward">How far ahead of the ARC's middle the foot is halfway through standing, in centimetres.</param>
/// <param name="Right">How far to its right, in centimetres.</param>
/// <param name="Phase">When in a stride it steps, as a share of the stride: feet with the same number step together.</param>
public sealed record ArcFootStance(string Bone, double Forward, double Right, double Phase);

/// <summary>How an ARC steps at a speed.</summary>
/// <param name="Speed">The speed, in centimetres per second.</param>
/// <param name="Seconds">How long a stride takes, in which each foot steps once.</param>
/// <param name="Standing">Share of a stride a foot stands.</param>
/// <param name="Lift">How high a foot is lifted, in centimetres.</param>
/// <param name="Bob">How far its body goes up and down, in centimetres to either side.</param>
/// <param name="Sway">How far its body rolls, in degrees to either side: to its right in the first half of a stride, or to its left when negative.</param>
public sealed record ArcStrideStep(double Speed, double Seconds, double Standing, double Lift, double Bob, double Sway);

/// <summary>How fast an ARC walks on a slope.</summary>
/// <param name="Slope">The slope along its way, in degrees; negative downhill.</param>
/// <param name="Share">Share of its speed on level ground.</param>
public sealed record ArcClimb(double Slope, double Share);

/// <summary>How an ARC walks with fewer legs.</summary>
/// <param name="Speed">Share of its speed and of its turn it keeps; 0 when it cannot walk.</param>
/// <param name="Height">Share of its height it keeps.</param>
/// <param name="Sag">How much lower it is where a leg is gone, in centimetres.</param>
public sealed record ArcLimp(double Speed, double Height, double Sag);
