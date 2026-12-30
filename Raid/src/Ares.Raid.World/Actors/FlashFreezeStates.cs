using System.Collections.Immutable;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>The raid's flash freezes as all clients see them.</summary>
/// <param name="Area">Index of the area there is one over, or null between two.</param>
/// <param name="StartedAt">Server world time the last one started; 0 before the first.</param>
/// <param name="EndedAt">Server world time the last one that is over ended; <see cref="FlashFreezeClasses.NotEndedTimestamp"/> before that.</param>
public readonly record struct FlashFreezeView(int? Area, double StartedAt, double EndedAt);

/// <summary>
/// The flash freezes of one raid (<see cref="FlashFreezes"/>), shared by its connections. One comes over an area at a time: a
/// moment before, the doors of the area's shelters get power and open, and soon the lamps on them turn on. The lamps go out
/// when it is over; the doors stay as they are. Then, after a while, another area has its turn, until there were as many as
/// the raid gets.
/// </summary>
public sealed class FlashFreezeStates
{
    // Keeps what is drawn here apart from the raid's other draws.
    private const int Salt = 0x46724672;

    private readonly double _warningSeconds;
    private readonly DoorStates _doors;
    private readonly (int Door, bool Opens)[][] _shelters;
    private readonly int[] _firstLamp;
    private readonly bool[] _lamps;
    private readonly Random _random;
    private readonly int[] _order;
    private readonly int _number;
    private Coming? _coming;
    private int _drawn;
    private bool _warned;

    /// <summary>The flash freezes of a raid, none of them drawn yet.</summary>
    /// <param name="design">Those of the map.</param>
    /// <param name="warningSeconds">Seconds before one comes that the shelters' doors get power.</param>
    /// <param name="placements">The map's doors, by index.</param>
    /// <param name="doors">The raid's doors.</param>
    /// <param name="seed">The raid's seed.</param>
    /// <exception cref="WorldPreparationException">A shelter's door is not a door of the map.</exception>
    public FlashFreezeStates(FlashFreezes design, double warningSeconds, ImmutableArray<DoorPlacement> placements, DoorStates doors, int seed)
    {
        Design = design ?? throw new ArgumentNullException(nameof(design));
        _doors = doors ?? throw new ArgumentNullException(nameof(doors));
        _warningSeconds = warningSeconds;
        _shelters = [.. design.Areas.Select(area => PoweredDoors.Of(area.Actor, area.Shelters, placements))];
        _firstLamp = new int[design.Areas.Length];
        for (int area = 1; area < _firstLamp.Length; area++)
        {
            _firstLamp[area] = _firstLamp[area - 1] + design.Areas[area - 1].Lamps.Length;
        }

        _lamps = new bool[design.Areas.Sum(area => area.Lamps.Length)];
        _random = new Random(seed ^ Salt);
        _order = [.. Enumerable.Range(0, design.Areas.Length)];
        _random.Shuffle(_order);
        _number = _random.Next(design.FewestStorms, design.MostStorms + 1);
        View = new FlashFreezeView(null, 0, FlashFreezeClasses.NotEndedTimestamp);
    }

    /// <summary>What the map says about them.</summary>
    public FlashFreezes Design { get; }

    /// <summary>The one there is now, if any.</summary>
    public FlashFreezeView View { get; private set; }

    /// <summary>Number of lamps on the shelters: those of the first area, then those of the next.</summary>
    public int Lamps => _lamps.Length;

    /// <summary>Whether a lamp is on.</summary>
    /// <param name="lamp">Its index.</param>
    /// <returns>True while it is.</returns>
    public bool Lit(int lamp) => _lamps[lamp];

    /// <summary>Whether a point is in the area there is a flash freeze over, indoors or outdoors.</summary>
    /// <param name="point">World location, in centimetres.</param>
    /// <returns>True there; false everywhere between two of them.</returns>
    public bool Over(Vector3D point) => View.Area is { } area && Design.Areas[area].Contains(point);

    /// <summary>Starts and ends the ones that are due. Call it every tick once the raid has started.</summary>
    /// <param name="world">Server world time.</param>
    /// <param name="elapsed">Seconds the raid has run.</param>
    public void Advance(double world, double elapsed)
    {
        if (!double.IsFinite(world) || !double.IsFinite(elapsed))
        {
            return;
        }

        if (_drawn == 0)
        {
            _coming = Draw(world - elapsed, Design.StartSeconds);
        }

        while (_coming is { } coming && world >= coming.WarnsAt)
        {
            if (!_warned)
            {
                _warned = true;
                Array.ForEach(_shelters[coming.Area], shelter => _doors.PowerFromRelay(shelter.Door, shelter.Opens));
            }

            Light(coming.Area, world >= coming.WarnsAt + FlashFreezeClasses.LampDelaySeconds);
            if (world >= coming.StartsAt)
            {
                View = View with { Area = coming.Area, StartedAt = coming.StartsAt };
            }

            if (world < coming.EndsAt)
            {
                return;
            }

            View = View with { Area = null, EndedAt = coming.EndsAt };
            Light(coming.Area, false);
            _warned = false;
            _coming = Draw(coming.EndsAt, Design.WaitSeconds);
        }
    }

    private void Light(int area, bool on) => Array.Fill(_lamps, on, _firstLamp[area], Design.Areas[area].Lamps.Length);

    // The next one, or null once the raid had all of its own. No area has a second one before each had its first.
    private Coming? Draw(double from, NumberRange wait)
    {
        int drawn = _drawn++;
        if (drawn >= _number)
        {
            return null;
        }

        double start = from + wait.At(_random.NextDouble());
        return new Coming(_order[drawn % _order.Length], Math.Max(from, start - _warningSeconds), start, start + Design.StormSeconds.At(_random.NextDouble()));
    }

    // One that is on its way or there.
    private readonly record struct Coming(int Area, double WarnsAt, double StartsAt, double EndsAt);
}
