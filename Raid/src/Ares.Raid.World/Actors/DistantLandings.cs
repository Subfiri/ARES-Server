using System.Globalization;
using Ares.Common.Game.Raids;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>A landing with what the raid rolled for it.</summary>
/// <param name="Landing">The landing.</param>
/// <param name="Place">Where it hits; unused by a landing each client shows in front of its own player.</param>
/// <param name="Yaw">The heading its trail comes in with, in degrees; unused the same way.</param>
public sealed record RolledLanding(DistantLanding Landing, Vector3D Place, double Yaw);

/// <summary>The smoke column a raid rolled.</summary>
/// <param name="Location">Where it stands.</param>
/// <param name="Rotation">Its rotation: it shows its side to the map and leans along the horizon.</param>
/// <param name="Scale">Its scale; mirrored in half of the raids.</param>
public sealed record SmokeColumn(Vector3D Location, Quaternion Rotation, Vector3D Scale);

/// <summary>A flight of the lights that a raid rolled.</summary>
/// <param name="After">When it starts, in seconds after the raid's start.</param>
/// <param name="Forward">Whether they turn towards greater angles.</param>
/// <param name="Angle">Where they start on the horizon, as a share of a turn.</param>
/// <param name="Height">Their height above the actor, in centimetres.</param>
public sealed record SkyLights(double After, bool Forward, double Angle, double Height);

/// <summary>Something the raid's distant ARC activity did, for the log.</summary>
/// <param name="Name">The log event's name.</param>
/// <param name="Text">What happened.</param>
public readonly record struct DistantEvent(string Name, string Text);

/// <summary>A player who can see a landing.</summary>
/// <param name="Id">User id.</param>
/// <param name="Position">Where they are.</param>
public readonly record struct LandingWitness(long Id, Vector3D Position);

/// <summary>
/// The distant ARC activity of one raid: the big landings of its last minutes, and the sky lights and smoke column that go
/// with them, all rolled from the raid's seed. A landing starts once, as the time left passes its start; the clients play it
/// and nobody takes damage from it. When the raid's clock is moved, the landings it jumped over do not start, except one
/// whose trail would still be falling; one whose start lies ahead again can start again. The lights fly as the raid starts and
/// once more a few minutes later, whatever the raid's clock shows. Used on the game loop only.
/// </summary>
public sealed class DistantLandings
{
    /// <summary>Name of the log event of each landing that starts.</summary>
    public const string EventName = "raid_landing";

    /// <summary>Name of the log event of each flight of the lights.</summary>
    public const string LightsEventName = "raid_sky_lights";

    // Keeps the places apart from the raid's other draws from its seed.
    private const int RollSalt = 0x1A4D;

    // Most degrees a trail's heading differs from the direction of its place, seen from the actor.
    private const double HeadingSpread = 45;

    private readonly DistantLandingRules _rules;
    private readonly bool[] _ahead;
    private readonly double _elapsed;
    private readonly List<int> _starts = [];
    private readonly List<DistantEvent> _events = [];

    /// <summary>Rolls the raid's landings.</summary>
    /// <param name="placement">The map's actor, or null when the game data has none: the raid then has no landing.</param>
    /// <param name="rules">The operator's choices.</param>
    /// <param name="seed">The raid's seed.</param>
    /// <param name="elapsed">Seconds the raid has already run when it starts.</param>
    public DistantLandings(DistantLandingsPlacement? placement, DistantLandingRules rules, int seed, double elapsed = 0)
    {
        _rules = rules ?? throw new ArgumentNullException(nameof(rules));
        if (!double.IsFinite(elapsed))
        {
            throw new ArgumentOutOfRangeException(nameof(elapsed), elapsed, "Elapsed time must be finite.");
        }

        _elapsed = elapsed;
        Random random = new(seed ^ RollSalt);
        Rolled = placement is null || !rules.Landings ? [] : [.. placement.Landings.Select(landing => Roll(placement, landing, random))];
        _ahead = new bool[Rolled.Count];
        if (placement is null)
        {
            return;
        }

        SkyLights? first = rules.SkyLights ? RollLights(0, random) : null;
        Smoke = rules.SmokeColumn ? RollSmoke(placement, rules.GreatestSmokeTilt, random) : null;
        Flights = first is null ? [] : [first, RollLights(Between(random, rules.SecondFlightEarliest, rules.SecondFlightLatest), random)];
    }

    /// <summary>The raid's landings, in the order they come; none when they are turned off.</summary>
    public IReadOnlyList<RolledLanding> Rolled { get; }

    /// <summary>The flights of the lights, in the order they come; none when they are turned off.</summary>
    public IReadOnlyList<SkyLights> Flights { get; } = [];

    /// <summary>How many of <see cref="Flights"/> started.</summary>
    public int FlightsStarted { get; private set; }

    /// <summary>The latest flight that started; null before the raid, or when the lights are turned off.</summary>
    public SkyLights? Lights => FlightsStarted == 0 ? null : Flights[FlightsStarted - 1];

    /// <summary>The smoke column on the horizon; null when it is turned off.</summary>
    public SmokeColumn? Smoke { get; }

    /// <summary>Server world time the raid started at; null before.</summary>
    public double? BeganAt { get; private set; }

    /// <summary>The landings that started, by their place in <see cref="Rolled"/>, in the order they started.</summary>
    public IReadOnlyList<int> Starts => _starts;

    /// <summary>The landings and the flights that started, for the log.</summary>
    public IReadOnlyList<DistantEvent> Events => _events;

    /// <summary>
    /// Starts the landing and the flight of the lights whose time has come, if any. Call it every tick once the raid has
    /// started, until it is over.
    /// </summary>
    /// <param name="timeLeft">Seconds left in the raid, as players see them.</param>
    /// <param name="world">Server world time, in seconds.</param>
    /// <param name="witnesses">The players who can see it, for the log.</param>
    public void Advance(double timeLeft, double world, IEnumerable<LandingWitness> witnesses)
    {
        ArgumentNullException.ThrowIfNull(witnesses);
        if (!double.IsFinite(timeLeft) || !double.IsFinite(world))
        {
            return;
        }

        BeganAt ??= world - _elapsed;
        if (FlightsStarted < Flights.Count && world - BeganAt >= Flights[FlightsStarted].After)
        {
            FlightsStarted++;
            _events.Add(new DistantEvent(LightsEventName, DescribeFlight()));
        }

        int? due = null;
        for (int index = 0; index < Rolled.Count; index++)
        {
            DistantLanding landing = Rolled[index].Landing;
            double late = landing.SecondsBeforeEnd + _rules.StartEarlySeconds - timeLeft;
            if (late < 0)
            {
                _ahead[index] = true;
            }
            else if (_ahead[index])
            {
                _ahead[index] = false;
                due = late < landing.FallSeconds ? index : due;
            }
        }

        if (due is not { } started)
        {
            return;
        }

        _starts.Add(started);
        _events.Add(new DistantEvent(EventName, Describe(started, timeLeft, witnesses)));
    }

    // Where to look for the latest flight, from the actor: headings in degrees, as the raid's players report theirs.
    private string DescribeFlight()
    {
        (double after, bool forward, double angle, double height) = Flights[FlightsStarted - 1];
        double from = angle * 360;
        double to = from + ((forward ? 1 : -1) * DistantLandingClasses.LightsTravel * 360);
        return string.Create(CultureInfo.InvariantCulture,
            $"{FlightsStarted}/{Flights.Count} starts {after:0} s into the raid, for {DistantLandingClasses.LightsSeconds:0} s, from heading {Heading(from):0} to {Heading(to):0}, {DistantLandingClasses.LightsDistance / 100000:0.0} km away and {height / 100000:0.0} km up");

        static double Heading(double degrees) => degrees - (360 * Math.Floor((degrees + 180) / 360));
    }

    private string Describe(int index, double timeLeft, IEnumerable<LandingWitness> witnesses)
    {
        (DistantLanding landing, Vector3D place, _) = Rolled[index];
        string where = landing.InFrontOfPlayer
            ? string.Create(CultureInfo.InvariantCulture, $"{landing.Radius / 100:0} m in front of each player")
            : string.Create(CultureInfo.InvariantCulture, $"({place.X:0},{place.Y:0},{place.Z:0})");
        string distances = string.Join(", ", witnesses.Select(witness => string.Create(CultureInfo.InvariantCulture,
            $"{witness.Id} at {(landing.InFrontOfPlayer ? landing.Radius : Distance(place, witness.Position)) / 100:0} m")));
        return string.Create(CultureInfo.InvariantCulture,
            $"{index + 1}/{Rolled.Count} starts with {timeLeft:0.0} s left, hits in {landing.FallSeconds:0.0} s, {where}; players: {(distances.Length == 0 ? "none" : distances)}");
    }

    // A landing hits on the circle around its centre, not inside it.
    private static RolledLanding Roll(DistantLandingsPlacement placement, DistantLanding landing, Random random)
    {
        Vector3D centre = Offset(placement.Location, landing.Offset);
        Vector3D place = OnCircle(centre, landing.Radius, random.NextDouble());
        double direction = Math.Atan2(place.Y - placement.Location.Y, place.X - placement.Location.X) * 180 / Math.PI;
        return new RolledLanding(landing, place, direction + Between(random, -HeadingSpread, HeadingSpread));
    }

    private static SkyLights RollLights(double after, Random random) => new(after, random.Next(2) == 1, random.NextDouble(),
        Between(random, DistantLandingClasses.LightsLowest, DistantLandingClasses.LightsHighest));

    private static SmokeColumn RollSmoke(DistantLandingsPlacement placement, double greatestTilt, Random random)
    {
        HorizonRange[] excluded = [.. placement.SmokeExclusions.OrderBy(range => range.From)];
        double angle = random.NextDouble() * Math.Max(0, 1 - excluded.Sum(range => range.To - range.From));
        foreach (HorizonRange range in excluded.Where(range => angle >= range.From))
        {
            angle += range.To - range.From;
        }

        // A quarter turn from its direction, it stands along the horizon.
        double yaw = (angle + 0.25) * Math.Tau;
        double tilt = Between(random, -greatestTilt, greatestTilt) * Math.PI / 180;
        double side = random.Next(2) == 1 ? -DistantLandingClasses.SmokeScale : DistantLandingClasses.SmokeScale;
        return new SmokeColumn(OnCircle(placement.Location, DistantLandingClasses.SmokeDistance, angle), Turn(tilt, yaw),
            new Vector3D(side, DistantLandingClasses.SmokeScale, DistantLandingClasses.SmokeScale));
    }

    // The quaternion of a rotation without roll, from its pitch and yaw in radians.
    private static Quaternion Turn(double pitch, double yaw)
    {
        (double sp, double cp) = Math.SinCos(pitch / 2);
        (double sy, double cy) = Math.SinCos(yaw / 2);
        return new Quaternion(sp * sy, -sp * cy, cp * sy, cp * cy);
    }

    private static Vector3D OnCircle(Vector3D centre, double radius, double share)
    {
        (double sin, double cos) = Math.SinCos(share * Math.Tau);
        return centre with { X = centre.X + (radius * cos), Y = centre.Y + (radius * sin) };
    }

    private static Vector3D Offset(Vector3D from, Vector3D by) => new(from.X + by.X, from.Y + by.Y, from.Z + by.Z);

    private static double Between(Random random, double least, double most) => least + (random.NextDouble() * (most - least));

    private static double Distance(Vector3D a, Vector3D b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2) + Math.Pow(a.Z - b.Z, 2));
}
