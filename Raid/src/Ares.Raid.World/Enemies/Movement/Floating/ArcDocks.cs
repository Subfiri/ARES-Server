using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Enemies.Movement.Floating;

/// <summary>The places of a ship that ARCs dock at, in the world, and which ARC has which.</summary>
/// <param name="ship">The middle of the ship, in world centimetres.</param>
/// <param name="ahead">Where its bow points, as a unit vector.</param>
/// <param name="entry">Where ARCs fly in, behind it.</param>
/// <param name="points">The places, and how an ARC hangs there.</param>
public sealed class ArcDocks(Vector3D ship, Vector3D ahead, Vector3D entry, IReadOnlyList<(Vector3D Location, Quaternion Rotation)> points)
{
    // The ARC at each place, by its number in the raid; null for a free one.
    private readonly int?[] _taken = new int?[points.Count];

    /// <summary>How many of the places are taken, or are about to be.</summary>
    public int Taken { get; private set; }

    /// <summary>The middle of the ship.</summary>
    internal Double3 Ship { get; } = Double3.From(ship);

    /// <summary>Where the bow of the ship points.</summary>
    internal Double3 Ahead { get; } = Double3.From(ahead);

    /// <summary>Where ARCs fly in.</summary>
    internal Double3 Entry { get; } = Double3.From(entry);

    /// <summary>The place an ARC has, by its number in the raid.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The place's number, or null for an ARC without one.</returns>
    public int? PlaceOf(int arc) => Array.IndexOf(_taken, arc) is >= 0 and var place ? place : null;

    /// <summary>A place, and how an ARC hangs there.</summary>
    /// <param name="place">Its number.</param>
    /// <returns>Where its middle is, and how it is turned.</returns>
    internal (Double3 At, Quaternion Turn) Point(int place) => (Double3.From(points[place].Location), points[place].Rotation);

    /// <summary>Gives an ARC the free place nearest to it.</summary>
    /// <param name="arc">The ARC, by its number in the raid.</param>
    /// <param name="at">Where it is.</param>
    /// <returns>The place's number, or null when all are taken.</returns>
    internal int? Take(int arc, Double3 at)
    {
        int? nearest = null;
        double least = double.PositiveInfinity;
        for (int place = 0; place < _taken.Length; place++)
        {
            double distance = (Point(place).At - at).LengthSquared();
            if (_taken[place] is null && distance < least)
            {
                (nearest, least) = (place, distance);
            }
        }

        if (nearest is not { } free)
        {
            return null;
        }

        _taken[free] = arc;
        Taken++;
        return free;
    }

    /// <summary>Frees a place.</summary>
    /// <param name="place">Its number.</param>
    internal void Free(int place)
    {
        if (_taken[place] is null)
        {
            return;
        }

        _taken[place] = null;
        Taken--;
    }
}
