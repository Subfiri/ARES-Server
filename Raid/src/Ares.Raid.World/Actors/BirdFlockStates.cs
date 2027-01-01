using System.Collections.Immutable;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>
/// The flocks of birds in one raid. One is scared while a raider is within its radius; ARCs don't scare it. Clients need nothing
/// of a flock until it is scared for the first time.
/// </summary>
public sealed class BirdFlockStates
{
    /// <summary>Seconds between two looks at who is near: our own choice, the game's is not known.</summary>
    public const double CheckSeconds = 0.25;

    private readonly ImmutableArray<BirdFlock> _flocks;
    private readonly bool[] _present;
    private readonly bool[] _scared;
    private readonly bool[] _known;
    private double _nextCheck = double.NegativeInfinity;

    private BirdFlockStates(ImmutableArray<BirdFlock> flocks, IReadOnlyCollection<string> activeDataLayers)
    {
        _flocks = flocks;
        _present = [.. flocks.Select(flock => flock.DataLayer is not { } layer || activeDataLayers.Contains(layer))];
        _scared = new bool[flocks.Length];
        _known = new bool[flocks.Length];
    }

    /// <summary>Flocks the map places, those of data layers the raid does not use among them.</summary>
    public int Count => _flocks.Length;

    /// <summary>Flocks that were scared at least once.</summary>
    public int Disturbed => _known.Count(known => known);

    /// <summary>The flocks of a raid.</summary>
    /// <param name="flocks">The map's flocks.</param>
    /// <param name="activeDataLayers">Names of the raid's active data layers.</param>
    /// <returns>Their state, or null on a map without any.</returns>
    public static BirdFlockStates? Of(ImmutableArray<BirdFlock> flocks, IReadOnlyCollection<string> activeDataLayers)
    {
        ArgumentNullException.ThrowIfNull(activeDataLayers);
        return flocks.IsEmpty ? null : new BirdFlockStates(flocks, activeDataLayers);
    }

    /// <summary>Level that places a flock.</summary>
    /// <param name="flock">Flock index.</param>
    /// <returns>The level.</returns>
    public string Cell(int flock) => _flocks[flock].Cell;

    /// <summary>Whether a raider is near a flock.</summary>
    /// <param name="flock">Flock index.</param>
    /// <returns>True while one is.</returns>
    public bool Scared(int flock) => _scared[flock];

    /// <summary>Whether a flock was scared at least once, from when on clients need its state.</summary>
    /// <param name="flock">Flock index.</param>
    /// <returns>True once it was.</returns>
    public bool Known(int flock) => _known[flock];

    /// <summary>Scares any present flock within <paramref name="radius"/> centimetres of <paramref name="location"/> (for example, a landing probe, extractor, drop, or debris).</summary>
    /// <param name="location">Impact location, in world centimetres.</param>
    /// <param name="radius">Additional disturbance radius beyond each flock's own trigger radius, in centimetres.</param>
    /// <returns>Number of flocks newly or repeatedly scared.</returns>
    public int Disturb(Vector3D location, double radius)
    {
        if (!double.IsFinite(location.X) || !double.IsFinite(location.Y) || !double.IsFinite(location.Z)
            || !double.IsFinite(radius) || radius < 0)
        {
            return 0;
        }

        int scared = 0;
        for (int flock = 0; flock < _flocks.Length; flock++)
        {
            if (!_present[flock])
            {
                continue;
            }

            BirdFlock placed = _flocks[flock];
            if ((Double3.From(location) - Double3.From(placed.Location)).Length() <= placed.TriggerRadius + radius)
            {
                _scared[flock] = true;
                _known[flock] = true;
                scared++;
            }
        }

        return scared;
    }

    /// <summary>Looks which flocks have a raider near, unless it did so just before.</summary>
    /// <param name="now">World time, in seconds.</param>
    /// <param name="raiders">Where the raiders in the raid are, in centimetres.</param>
    public void Advance(double now, IEnumerable<Vector3D> raiders)
    {
        ArgumentNullException.ThrowIfNull(raiders);
        if (!double.IsFinite(now) || now < _nextCheck)
        {
            return;
        }

        _nextCheck = now + CheckSeconds;
        Vector3D[] places = [.. raiders];
        for (int flock = 0; flock < _flocks.Length; flock++)
        {
            if (!_present[flock])
            {
                continue;
            }

            BirdFlock placed = _flocks[flock];
            _scared[flock] = Array.Exists(places, place => (Double3.From(place) - Double3.From(placed.Location)).Length() <= placed.TriggerRadius);
            _known[flock] |= _scared[flock];
        }
    }
}
