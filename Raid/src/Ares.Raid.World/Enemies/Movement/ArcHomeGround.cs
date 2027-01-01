using Ares.Raid.World.Collision;
using Ares.Raid.World.Navigation;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Enemies.Movement;

/// <summary>Finds where a giant belongs, whose spawner has no route: ground it can walk about on.</summary>
internal static class ArcHomeGround
{
    // How far beside a place its ground may be, in centimetres.
    private const double Beside = 2500;

    // The places around where it came to that tell which ground there it can walk about on: so many, this share of how far it goes away.
    private const int Around = 12;
    private const double AroundShare = 0.6;

    /// <summary>The ground where it came to, or ground nearby that most of what is around can be reached from. It starts there too.</summary>
    /// <param name="radius">How far from there it goes, in centimetres.</param>
    /// <param name="paths">Finds ways over the map's ground for its size, or null to go straight.</param>
    /// <param name="ground">The ground where it is to come to, in world centimetres.</param>
    /// <returns>The place on the ground.</returns>
    public static Double3 Near(double radius, IGroundPaths? paths, Double3 ground)
    {
        Vector3D[] around = [.. Enumerable.Range(0, Around).Select(place => Beyond(ground, 2 * Math.PI * place / Around, radius * AroundShare).ToVector3D())];
        return paths?.Start(ground.ToVector3D(), around, Beside) is { } start ? Double3.From(start) : ground;
    }

    private static Double3 Beyond(Double3 place, double angle, double distance) => place + new Double3(Math.Cos(angle) * distance, Math.Sin(angle) * distance, 0);
}
