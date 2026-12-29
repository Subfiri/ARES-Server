using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Loot;

/// <summary>
/// The container sockets of props that stand back to back, such as two drawer cabinets that make one table: both containers
/// would sit inside the other prop, where nobody sees or opens them. The game keeps such sockets out of its loot, so they
/// must not use up the containers of a place either.
/// </summary>
public static class FacingSockets
{
    /// <summary>
    /// How close two sockets that face each other are when their props touch, in centimeters. The sockets of props with any
    /// room between them are further apart, and the game does use those.
    /// </summary>
    private const double Reach = 5;

    // The cosine between the ways the two sockets face: at most about 25 degrees off straight at each other.
    private const double OppositeWays = -0.9;

    /// <summary>Finds the sockets that face right into another prop's socket.</summary>
    /// <param name="sockets">The sockets of a raid's active data layers.</param>
    /// <returns>Both sockets of every such pair.</returns>
    public static IReadOnlySet<LootSocket> Find(IEnumerable<LootSocket> sockets)
    {
        ArgumentNullException.ThrowIfNull(sockets);
        HashSet<LootSocket> facing = new(ReferenceEqualityComparer.Instance);
        Dictionary<(long X, long Y, long Z), List<LootSocket>> cells = [];
        foreach (LootSocket socket in sockets)
        {
            (long x, long y, long z) = Cell(socket.Location);
            for (long cell = 0; cell < 27; cell++)
            {
                if (!cells.TryGetValue((x + (cell % 3) - 1, y + (cell / 3 % 3) - 1, z + (cell / 9) - 1), out List<LootSocket>? near))
                {
                    continue;
                }

                foreach (LootSocket other in near.Where(other => Face(socket, other)))
                {
                    facing.Add(socket);
                    facing.Add(other);
                }
            }

            if (!cells.TryGetValue((x, y, z), out List<LootSocket>? own))
            {
                cells[(x, y, z)] = own = [];
            }

            own.Add(socket);
        }

        return facing;
    }

    private static bool Face(LootSocket socket, LootSocket other)
    {
        Vector3D way = socket.Rotation.Rotate(new Vector3D(1, 0, 0));
        Vector3D otherWay = other.Rotation.Rotate(new Vector3D(1, 0, 0));
        Vector3D apart = new(other.Location.X - socket.Location.X, other.Location.Y - socket.Location.Y, other.Location.Z - socket.Location.Z);
        return (socket.Cell, socket.Actor, socket.Component) != (other.Cell, other.Actor, other.Component)
            && Dot(apart, apart) <= Reach * Reach && Dot(way, otherWay) <= OppositeWays;
    }

    private static (long X, long Y, long Z) Cell(Vector3D location) =>
        ((long)Math.Floor(location.X / Reach), (long)Math.Floor(location.Y / Reach), (long)Math.Floor(location.Z / Reach));

    private static double Dot(Vector3D a, Vector3D b) => (a.X * b.X) + (a.Y * b.Y) + (a.Z * b.Z);
}
