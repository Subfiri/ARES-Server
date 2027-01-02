namespace Ares.Common.Game.Enemies;

/// <summary>
/// How an ARC moves that floats high above the ground on one thruster and lands on its legs. It drifts from place to place, and
/// its speed follows what it wants slowly, which is what makes it heavy. Now and then it looks for an open, flat place, sinks
/// to it and stands there for a while.
/// </summary>
/// <param name="BodyRadius">Radius of the sphere that collides with the world, in centimetres.</param>
/// <param name="Mass">Its mass, in kilograms.</param>
/// <param name="StandHeight">How high its middle is above the ground it stands on, in centimetres.</param>
/// <param name="StartHeight">How high above the ground it comes into the raid, in centimetres.</param>
/// <param name="Drift">How fast it goes and how fast that changes.</param>
/// <param name="Turn">How fast it turns about its own axis.</param>
/// <param name="Lean">How its body leans and sways.</param>
/// <param name="Roam">Where it goes while it floats.</param>
/// <param name="Landing">When, where and how it lands.</param>
/// <param name="Takeoff">When and how it takes off.</param>
public sealed record ArcFloatingProfile(double BodyRadius, double Mass, double StandHeight, double StartHeight, ArcDrift Drift, ArcSlowTurn Turn, ArcFloatLean Lean,
    ArcFloatRoam Roam, ArcLandingProfile Landing, ArcTakeoffProfile Takeoff) : IArcMovement
{
    /// <summary>How far above its middle the one of the sphere is that collides with the world, in centimetres: a flat ARC would dig its sphere into the ground it rests on.</summary>
    public double MiddleHeight { get; init; }

    /// <summary>What it does at a ship, for one that carries raiders there; null for any other.</summary>
    public ArcFerryProfile? Ferry { get; init; }

    /// <summary>How it meets other ARCs: they keep away from its sphere, and nothing moves it.</summary>
    public ArcContactProfile Contact { get; } = ArcContactProfile.For(BodyRadius);

    double IArcMovement.IdleSpeed => Drift.Speed;

    /// <summary>It is placed high above the ground and comes down by itself.</summary>
    double? IArcMovement.GroundHeight => StartHeight;

    /// <summary>Its legs and its head are much farther from its middle than its sphere.</summary>
    double IArcMovement.CoveringRadius => StandHeight + BodyRadius;
}

/// <summary>How fast an ARC that floats goes.</summary>
/// <param name="Speed">Its speed over the ground, in centimetres per second.</param>
/// <param name="HurtSpeed">That speed while it was hurt lately.</param>
/// <param name="HurtSeconds">How long after a hit it counts as hurt, in seconds.</param>
/// <param name="ClimbSpeed">Its speed up and down, in centimetres per second.</param>
/// <param name="EaseDistance">From how far before its goal it slows down, in centimetres.</param>
/// <param name="Response">How fast its velocity comes to the one it wants, as a share per second.</param>
/// <param name="MaxAcceleration">The fastest its velocity changes, in centimetres per second per second.</param>
public sealed record ArcDrift(double Speed, double HurtSpeed, double HurtSeconds, double ClimbSpeed, double EaseDistance, double Response, double MaxAcceleration);

/// <summary>How fast an ARC that floats turns about its own axis while it is in the air; below zero the other way round.</summary>
/// <param name="Idle">Its turn while idle, in degrees per second.</param>
/// <param name="Alert">Its turn while alert.</param>
/// <param name="Combat">Its turn in combat, and while it was hurt lately.</param>
/// <param name="Response">How fast its turn comes to the one it wants, as a share per second.</param>
public sealed record ArcSlowTurn(double Idle, double Alert, double Combat, double Response);

/// <summary>How the body of an ARC that floats leans: a spring holds it up, and it leans the way it goes.</summary>
/// <param name="UpShare">How much of its up stays up at full speed, from 0 to 1; the rest points where it goes.</param>
/// <param name="Stiffness">How hard the spring turns it, per second per second.</param>
/// <param name="Damping">How fast its swinging dies down, per second.</param>
/// <param name="SwayFrequency">How fast it sways, in radians per second.</param>
/// <param name="RestSway">How hard it is swayed where it hovers in place, in degrees per second per second.</param>
/// <param name="Sway">How hard it is swayed at full speed.</param>
public sealed record ArcFloatLean(double UpShare, double Stiffness, double Damping, double SwayFrequency, double RestSway, double Sway);

/// <summary>Where an ARC goes while it floats.</summary>
/// <param name="MinHeight">The least height above the ground of the places it goes to, in centimetres.</param>
/// <param name="MaxHeight">Their greatest height.</param>
/// <param name="Radius">How far from where it is they are at most, as seen from above, in centimetres.</param>
/// <param name="CombatRadius">The same in combat.</param>
/// <param name="ArriveDistance">It has reached one this near to it, in centimetres.</param>
/// <param name="WaitSeconds">How long it stays at one, in seconds.</param>
/// <param name="KeepAwaySeconds">For how long after it was hurt it keeps away from who it fights, in seconds.</param>
/// <param name="KeepAwayRadius">How far from them it goes then, in centimetres.</param>
/// <param name="KeepAwayHalfAngle">How far to either side of straight away from them, in degrees.</param>
public sealed record ArcFloatRoam(double MinHeight, double MaxHeight, double Radius, double CombatRadius, double ArriveDistance, double WaitSeconds,
    double KeepAwaySeconds, double KeepAwayRadius, double KeepAwayHalfAngle);

/// <summary>One point of a curve that a height follows over time.</summary>
/// <param name="Seconds">The time, in seconds.</param>
/// <param name="Value">The height there, as a share.</param>
/// <param name="Tangent">How steep the curve is there, per second.</param>
public sealed record ArcCurvePoint(double Seconds, double Value, double Tangent);

/// <summary>When, where and how an ARC lands that floats.</summary>
/// <param name="AfterSeconds">How long it stays in the air at least, in seconds.</param>
/// <param name="Radius">How far from where it is it looks for a place, in centimetres.</param>
/// <param name="OpenRadius">How far around the place the ground must be flat and under the open sky, in centimetres.</param>
/// <param name="MaxStep">How much higher or lower than the place that ground may be, in centimetres.</param>
/// <param name="LegParts">How many of the upper and lower parts of its legs it needs.</param>
/// <param name="ArriveDistance">It is over the place this near to it, as seen from above, in centimetres.</param>
/// <param name="Reach">It feels the ground this far below it, in centimetres.</param>
/// <param name="Speed">How fast it sinks at least, in centimetres per second; up to three times that when it falls behind its curve.</param>
/// <param name="SettleSeconds">How long its legs take from where it felt the ground until it stands, in seconds; 0 for an ARC without legs, which comes to rest by itself.</param>
/// <param name="UpShare">How much of its up stays up on a slope, from 0 to 1; the rest follows the ground.</param>
/// <param name="MaxLean">The most it leans on a slope, in degrees.</param>
/// <param name="BrokenLegLean">How far it leans toward a leg that is gone, in degrees.</param>
/// <param name="StuckSeconds">It gives up when it comes no lower for this long, in seconds.</param>
/// <param name="Curve">How it sinks: from 0 to -1, the ground.</param>
public sealed record ArcLandingProfile(double AfterSeconds, double Radius, double OpenRadius, double MaxStep, int LegParts, double ArriveDistance, double Reach, double Speed,
    double SettleSeconds, double UpShare, double MaxLean, double BrokenLegLean, double StuckSeconds, IReadOnlyList<ArcCurvePoint> Curve);

/// <summary>When and how an ARC takes off that stands on its legs.</summary>
/// <param name="AfterSeconds">How long it stands, in seconds.</param>
/// <param name="Damage">It takes off early when it is hurt this much.</param>
/// <param name="DamageSeconds">Within this time, in seconds.</param>
/// <param name="TouchSeconds">It takes off early within this time after a player touched it, in seconds.</param>
/// <param name="Height">It floats again once the ground is this far below it, in centimetres; its curve is a share of it.</param>
/// <param name="Speed">How fast it rises at least, in centimetres per second; up to three times that when it falls behind its curve.</param>
/// <param name="Curve">How it rises, from 0.</param>
public sealed record ArcTakeoffProfile(double AfterSeconds, double Damage, double DamageSeconds, double TouchSeconds, double Height, double Speed, IReadOnlyList<ArcCurvePoint> Curve);
