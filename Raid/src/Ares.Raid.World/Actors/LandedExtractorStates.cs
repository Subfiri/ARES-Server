using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>
/// The extractors ARCs bring down in one raid, shared by its connections. They come one after another, each at a place of
/// its own drawn from the map's, until there are no places left. How each works is <see cref="ExtractorOperation"/>.
/// </summary>
public sealed class LandedExtractorStates
{
    // Keeps what is drawn here apart from the raid's other draws.
    private const int Salt = 0x45787472;
    private const double HalfTurn = 180;

    private readonly ExtractorLandings _landings;
    private readonly double _shutdownSeconds;
    private readonly Func<ExtractorHatch, Vector3D, IReadOnlyList<ContainerItem?>> _fill;
    private readonly (Vector3D Location, double Yaw, string[] EnemyTables)[] _arrivals;
    private readonly List<ExtractorOperation> _extractors = [];
    private readonly List<int> _groupsCalled = [];
    private readonly Queue<ExtractorCall> _calls = [];
    private readonly Queue<LandedExtractor> _landed = [];
    private double? _nextAt;

    private LandedExtractorStates(ExtractorLandings landings, double shutdownSeconds, int seed, Func<ExtractorHatch, Vector3D, Random, IReadOnlyList<ContainerItem?>> fill)
    {
        _landings = landings;
        _shutdownSeconds = shutdownSeconds;
        Random random = new(seed ^ Salt);
        ExtractorSpot[] spots = [.. landings.Spots];
        random.Shuffle(spots);
        _arrivals = [.. spots.Select(spot => (spot.Location, (random.NextDouble() * 2 * HalfTurn) - HalfTurn, Shuffled(landings.Extractor.EnemyTables, random)))];
        _fill = (hatch, place) => fill(hatch, place, random);
    }

    /// <summary>How the extractors work.</summary>
    public ExtractorDesign Design => _landings.Extractor;

    /// <summary>Most extractors that can come down in the raid.</summary>
    public int Capacity => _arrivals.Length;

    /// <summary>Extractors that have come down or are on their way.</summary>
    public int Count => _extractors.Count;

    /// <summary>Each extractor that can come down in the raid, in the way from its landing on.</summary>
    public IEnumerable<Arrival> Arrivals => _arrivals.Select((arrival, index) => new Arrival(ExtractorClasses.ExtractorPackage, arrival.Location, new Rotator(0, arrival.Yaw, 0),
        () => index < _extractors.Count && !_extractors[index].Shown.Descending));

    /// <summary>The extractors of a raid.</summary>
    /// <param name="landings">Those of the map, by data layer.</param>
    /// <param name="activeDataLayers">The raid's active data layers.</param>
    /// <param name="shutdownSeconds">Seconds an extractor takes to shut down.</param>
    /// <param name="seed">The raid's seed.</param>
    /// <param name="fill">Draws what is behind a hatch of an extractor at a place.</param>
    /// <returns>The extractors, or null in a raid without any.</returns>
    public static LandedExtractorStates? Of(ImmutableArray<ExtractorLandings> landings, IReadOnlyCollection<string> activeDataLayers, double shutdownSeconds, int seed,
        Func<ExtractorHatch, Vector3D, Random, IReadOnlyList<ContainerItem?>> fill)
    {
        ArgumentNullException.ThrowIfNull(activeDataLayers);
        ArgumentNullException.ThrowIfNull(fill);
        return landings.FirstOrDefault(entry => activeDataLayers.Contains(entry.DataLayer)) is { } active ? new LandedExtractorStates(active, shutdownSeconds, seed, fill) : null;
    }

    /// <summary>An extractor as it is now.</summary>
    /// <param name="index">Its index, below <see cref="Count"/>.</param>
    /// <returns>The extractor.</returns>
    public LandedExtractor Get(int index) => _extractors[index].Shown;

    /// <summary>Whether a place is near an extractor that is down.</summary>
    /// <param name="place">The place.</param>
    /// <param name="reach">Largest distance to where it stands, in centimetres.</param>
    /// <returns>True near one.</returns>
    public bool Near(Vector3D place, double reach) => double.IsFinite(reach) && reach >= 0 && _extractors.Exists(extractor => !extractor.Shown.Descending
        && (Double3.From(extractor.Shown.Location) - Double3.From(place)).Length() <= reach);

    /// <summary>Brings extractors down when they are due and moves those that are there on. Call it every tick once the raid has started.</summary>
    /// <param name="world">Server world time.</param>
    /// <param name="elapsed">Seconds since the raid started.</param>
    public void Advance(double world, double elapsed)
    {
        if (!double.IsFinite(world) || !double.IsFinite(elapsed))
        {
            return;
        }

        _nextAt ??= world - elapsed + _landings.FirstSeconds + _landings.ApproachSeconds;
        while (_extractors.Count < _arrivals.Length && _nextAt is { } at && world >= at)
        {
            (Vector3D location, double yaw, _) = _arrivals[_extractors.Count];
            _extractors.Add(new ExtractorOperation(_extractors.Count, location, yaw, at, Design, _shutdownSeconds, _fill));
            _groupsCalled.Add(0);
            _nextAt = at + _landings.IntervalSeconds + _landings.ApproachSeconds;
        }

        foreach (ExtractorOperation extractor in _extractors)
        {
            bool wasDescending = extractor.Shown.Descending;
            extractor.Advance(world);
            if (wasDescending && !extractor.Shown.Descending)
            {
                _landed.Enqueue(extractor.Shown);
            }
        }
    }

    /// <summary>What is behind a hatch.</summary>
    /// <param name="target">The hatch.</param>
    /// <returns>Its slots.</returns>
    public IReadOnlyList<ContainerItem?> Items(ExtractorTarget target) => _extractors[target.Extractor].Items(target.Hatch);

    /// <summary>Whether a raider can breach or search a hatch now.</summary>
    /// <param name="target">The hatch.</param>
    /// <returns>False while it is closed, its rocket is gone or someone else is at it.</returns>
    public bool Free(ExtractorTarget target) => _extractors[target.Extractor].Free(target.Hatch);

    /// <summary>
    /// A raider starts to breach a hatch, which stops the extractor's work and makes it call ARCs, or to search a breached one.
    /// Nobody else can use the hatch until they let go of it.
    /// </summary>
    /// <param name="target">The hatch.</param>
    /// <param name="player">User id of the raider.</param>
    /// <param name="holdStartsAt">Server world time their hold starts.</param>
    /// <param name="volume">How loud they search.</param>
    /// <param name="world">Server world time.</param>
    /// <returns>False when they can do neither.</returns>
    public bool TryHold(ExtractorTarget target, long player, double holdStartsAt, double volume, double world)
    {
        if (!double.IsFinite(holdStartsAt) || !double.IsFinite(volume) || !double.IsFinite(world)
            || _extractors[target.Extractor].TryHold(target.Hatch, player, holdStartsAt, volume, world) is not { } breaches)
        {
            return false;
        }

        if (!breaches)
        {
            return true;
        }

        string[] tables = _arrivals[target.Extractor].EnemyTables;
        int called = _groupsCalled[target.Extractor];
        _groupsCalled[target.Extractor] = Math.Min(called + 1, tables.Length);
        _calls.Enqueue(new ExtractorCall(target.Extractor, player, called, called < tables.Length ? tables[called] : null));
        return true;
    }

    /// <summary>A raider's breach is done: the hatch is open and its rocket disabled. They still hold it, to search it.</summary>
    /// <param name="target">The hatch.</param>
    /// <param name="world">Server world time.</param>
    public void Open(ExtractorTarget target, double world)
    {
        if (!double.IsFinite(world))
        {
            return;
        }

        _extractors[target.Extractor].Open(target.Hatch, world);
    }

    /// <summary>Keeps what a raider left behind a hatch.</summary>
    /// <param name="target">The hatch.</param>
    /// <param name="items">Its slots.</param>
    public void Store(ExtractorTarget target, IReadOnlyList<ContainerItem?> items) => _extractors[target.Extractor].Store(target.Hatch, items);

    /// <summary>Sets the sound the container behind a hatch makes while someone holds it.</summary>
    /// <param name="target">The hatch.</param>
    /// <param name="sound">The sound.</param>
    public void SetSound(ExtractorTarget target, ItemContainerSoundState sound) => _extractors[target.Extractor].SetSound(target.Hatch, sound);

    /// <summary>A raider lets go of a hatch. A breach that was not done goes on from there next time.</summary>
    /// <param name="target">The hatch.</param>
    /// <param name="player">User id of the raider.</param>
    /// <param name="world">Server world time.</param>
    public void Release(ExtractorTarget target, long player, double world)
    {
        if (!double.IsFinite(world))
        {
            return;
        }

        _extractors[target.Extractor].Release(target.Hatch, player, world);
    }

    /// <summary>A raider lets go of every hatch they hold.</summary>
    /// <param name="player">User id of the raider.</param>
    /// <param name="world">Server world time.</param>
    public void ReleaseAll(long player, double world)
    {
        if (!double.IsFinite(world))
        {
            return;
        }

        _extractors.ForEach(extractor => extractor.ReleaseAll(player, world));
    }

    /// <summary>Takes the oldest call for ARCs nobody took yet.</summary>
    /// <param name="call">The call.</param>
    /// <returns>False when there is none.</returns>
    public bool TryTakeCall(out ExtractorCall call) => _calls.TryDequeue(out call);

    /// <summary>Takes the oldest extractor that just finished landing.</summary>
    /// <param name="extractor">The landed extractor.</param>
    /// <returns>False when none just landed.</returns>
    public bool TryTakeLanding([NotNullWhen(true)] out LandedExtractor? extractor) => _landed.TryDequeue(out extractor);

    private static string[] Shuffled(ImmutableArray<string> names, Random random)
    {
        string[] order = [.. names];
        random.Shuffle(order);
        return order;
    }
}
