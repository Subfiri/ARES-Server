namespace Ares.Common.Game.Enemies;

/// <summary>
/// How an ARC crawls: over the ground, and up to a perch under a ceiling, where it waits. Idle it goes to its perch, or
/// roams when it has none; alert it goes where it last noticed something, in combat after its target. One that hovers just
/// above the ground (<see cref="Hovers"/>) goes about it the same way.
/// </summary>
/// <param name="BodyRadius">Radius of the sphere that collides with the world, in centimetres.</param>
/// <param name="Mass">Its mass, in kilograms.</param>
/// <param name="Height">How far its middle is from the surface it clings to, in centimetres.</param>
/// <param name="IdleSpeed">Its top speed while it roams, in centimetres per second.</param>
/// <param name="AlertSpeed">Its top speed on the way to its perch or to where it noticed something, in centimetres per second.</param>
/// <param name="ChaseSpeed">Its top speed in combat, in centimetres per second.</param>
/// <param name="Acceleration">How fast it speeds up and slows down, in centimetres per second squared.</param>
/// <param name="TurnRate">Fastest turn, in degrees per second.</param>
/// <param name="MaxSlope">Steepest ground it walks on, in degrees.</param>
/// <param name="StepHeight">Highest step it walks up, in centimetres.</param>
/// <param name="MaxDrop">Deepest step it walks down, in centimetres.</param>
/// <param name="StopDistance">How near to its target it stops, in centimetres.</param>
/// <param name="ReplanSeconds">Seconds between two looks for a way to a target that moves.</param>
/// <param name="Gravity">How fast it falls faster, in centimetres per second squared.</param>
/// <param name="UprightSeconds">How long it takes to turn upright once it is in the air.</param>
/// <param name="Roam">How it roams around its home.</param>
/// <param name="Perch">Where it waits.</param>
public sealed record ArcCrawlingProfile(double BodyRadius, double Mass, double Height, double IdleSpeed, double AlertSpeed, double ChaseSpeed, double Acceleration,
    double TurnRate, double MaxSlope, double StepHeight, double MaxDrop, double StopDistance, double ReplanSeconds, double Gravity, double UprightSeconds,
    ArcRoamProfile Roam, ArcPerchProfile Perch) : IArcMovement
{
    /// <summary>How it meets other ARCs: its sphere pushes them away, and nothing moves it.</summary>
    public ArcContactProfile Contact { get; } = ArcContactProfile.For(BodyRadius);

    /// <summary>
    /// Whether it hovers above the ground on thrusters: it rises and sinks smoothly where the ground does so in steps, and
    /// stays upright whatever the slope unless it tilts (<see cref="Tilt"/>) or leans (<see cref="Lean"/>).
    /// </summary>
    public bool Hovers { get; init; }

    /// <summary>How its body tilts with the ground, or null for one that does not, or that does not hover.</summary>
    public ArcHoverTiltProfile? Tilt { get; init; }

    /// <summary>How it leans ahead as it moves, or null for one that does not, or that does not hover; never along with <see cref="Tilt"/>.</summary>
    public ArcHoverLeanProfile? Lean { get; init; }

    /// <summary>
    /// How it slows down as it loses thrusters: the first entry with one broken, the second with two, and so on; the last
    /// one also with more. Empty for an ARC that does not slow down.
    /// </summary>
    public IReadOnlyList<ArcCrawlingMultipliers> BrokenThrusterMultipliers { get; init; } = [];

    /// <summary>How far above its middle it sees from, in centimetres.</summary>
    public double EyeHeight { get; init; }

    /// <summary>How it fights with its gun, or null for an ARC that goes straight for its target.</summary>
    public ArcSkirmishProfile? Skirmish { get; init; }

    double? IArcMovement.GroundHeight => Height;
}

/// <summary>What a hovering ARC's movement is multiplied by while some of its thrusters are broken, each from 0 to 1.</summary>
/// <param name="Speed">Multiplier of its top speeds and of how fast it speeds up; 0: it stays where it is.</param>
/// <param name="TurnRate">Multiplier of its fastest turn.</param>
public sealed record ArcCrawlingMultipliers(double Speed, double TurnRate)
{
    /// <summary>For an ARC with all its thrusters.</summary>
    public static ArcCrawlingMultipliers Unbroken { get; } = new(1, 1);
}

/// <summary>Where a crawling ARC waits: under a ceiling above ground near where it spawned.</summary>
/// <param name="Radius">How far from where it spawned its perch may be, measured level, in centimetres; 0 for an ARC that never climbs.</param>
/// <param name="MinHeight">Lowest ceiling it climbs to, in centimetres above the ground.</param>
/// <param name="MaxHeight">Highest ceiling it climbs to, in centimetres above the ground.</param>
/// <param name="MaxTilt">How far from level the ceiling may be, in degrees.</param>
/// <param name="ClimbSpeed">How fast it climbs, in centimetres per second.</param>
/// <param name="TurnSeconds">How long before the end of its climb it starts to turn upside down.</param>
/// <param name="GiveUpSeconds">It gives up on a perch it does not get below in this many seconds.</param>
public sealed record ArcPerchProfile(double Radius, double MinHeight, double MaxHeight, double MaxTilt, double ClimbSpeed, double TurnSeconds, double GiveUpSeconds)
{
    /// <summary>For an ARC that never climbs.</summary>
    public static ArcPerchProfile None { get; } = new(0, 0, 0, 0, 0, 0, 0);
}

/// <summary>
/// When and how a crawling ARC jumps at its target and holds on to it. The jump is aimed so that it reaches the target in
/// <paramref name="FlightSeconds"/>, as far as its speeds allow, at where the target will be then.
/// </summary>
/// <param name="MinDistance">Nearest target it jumps at, in centimetres.</param>
/// <param name="MaxDistance">Farthest target it jumps at, in centimetres.</param>
/// <param name="SensedSeconds">It jumps only at a target it sensed at most this many seconds ago.</param>
/// <param name="WindUpSeconds">Seconds from its warning to the jump, in which it turns to its target.</param>
/// <param name="WindDownSeconds">Seconds after it landed before it can jump again.</param>
/// <param name="ClimbWindDownSeconds">Seconds after a climb or a drop before the next.</param>
/// <param name="DropSeconds">On its perch, it drops to the ground when it could not jump at its target for this many seconds.</param>
/// <param name="FlightSeconds">How long the jump should take.</param>
/// <param name="MinSpeed">Slowest it takes off, in centimetres per second.</param>
/// <param name="MaxSpeed">Fastest it takes off, in centimetres per second.</param>
/// <param name="MaxAngle">Farthest from its own up it takes off, in degrees.</param>
/// <param name="TargetHeight">How far above its target's feet it aims, in centimetres.</param>
/// <param name="Grab">How it holds on.</param>
public sealed record ArcPounceProfile(double MinDistance, double MaxDistance, double SensedSeconds, double WindUpSeconds, double WindDownSeconds, double ClimbWindDownSeconds,
    double DropSeconds, double FlightSeconds, double MinSpeed, double MaxSpeed, double MaxAngle, double TargetHeight, ArcGrabProfile Grab);

/// <summary>How a crawling ARC holds on to a player it jumped at.</summary>
/// <param name="Reach">How near to a player's body its way must pass, in centimetres.</param>
/// <param name="PlayerRadius">Radius of a player's body, in centimetres.</param>
/// <param name="PlayerHeight">Height of a player's body, in centimetres.</param>
/// <param name="HoldHeight">How far above the player's feet it holds on, in centimetres.</param>
/// <param name="HoldDistance">How far from the middle of the player's body it holds on, in centimetres.</param>
/// <param name="MaxSeconds">It lets go after this many seconds.</param>
/// <param name="LetGoSpeed">How fast it is thrown off as it lets go, in centimetres per second.</param>
public sealed record ArcGrabProfile(double Reach, double PlayerRadius, double PlayerHeight, double HoldHeight, double HoldDistance, double MaxSeconds, double LetGoSpeed);
