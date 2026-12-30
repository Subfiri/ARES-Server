using Ares.Common.GameData;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>An extraction point with its exported ids.</summary>
/// <param name="Index">Index in the map's extraction points (<see cref="MapData.ExtractionPoints"/>).</param>
/// <param name="Guid">The actor.</param>
/// <param name="Buttons">Its button components, in <see cref="ExtractionPointModel.Buttons"/> order.</param>
/// <param name="Animations">The animation set each button's interaction plays, in the same order; 0 for a button without one.</param>
/// <param name="Placement">Where the map places it.</param>
/// <param name="Model">What the extraction points of its kind share.</param>
public sealed record ExtractionPoint(
    int Index,
    ulong Guid,
    IReadOnlyList<ulong> Buttons,
    IReadOnlyList<ulong> Animations,
    ExtractionPointPlacement Placement,
    ExtractionPointModel Model)
{
    /// <summary>Actor name of the extraction point in its level.</summary>
    public string Name => Placement.Actor;

    /// <summary>Class whose replication layout it uses.</summary>
    public string ActorClass { get; } = ExtractionClasses.Of(Model.Kind).ActorClass;

    /// <summary>Index of a button in <see cref="Buttons"/>.</summary>
    /// <param name="button">Button id.</param>
    /// <returns>The index, or -1 when the id is not one of this extraction point's buttons.</returns>
    public int ButtonIndex(ulong button)
    {
        for (int index = 0; index < Buttons.Count; index++)
        {
            if (Buttons[index] == button)
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>
    /// Extra downward tolerance along the extraction zone's local Z axis for downed (DBNO) players so minor
    /// floor drop-through during lift movement does not eject them from extraction bounds.
    /// </summary>
    public const double DownedBottomToleranceCm = 100.0;

    /// <summary>Whether a location is inside the extraction zone (a box placed relative to the extraction point).</summary>
    /// <param name="location">World location, in centimetres.</param>
    /// <returns>Whether it is inside.</returns>
    public bool Contains(Vector3D location) => Contains(location, bottomToleranceCm: 0);

    /// <summary>
    /// Whether a location is inside the extraction zone, optionally extending only the bottom face downward
    /// by <paramref name="bottomToleranceCm"/> centimetres (for downed players riding a moving lift).
    /// </summary>
    /// <param name="location">World location, in centimetres.</param>
    /// <param name="bottomToleranceCm">Non-negative extra tolerance below the bottom face along the zone's local Z axis.</param>
    /// <returns>Whether it is inside.</returns>
    public bool Contains(Vector3D location, double bottomToleranceCm)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bottomToleranceCm);
        ExtractionPointPlacement placement = Placement;
        Vector3D zone = placement.Rotation.Rotate(Model.ZoneLocation);
        Vector3D offset = new(location.X - placement.Location.X - zone.X, location.Y - placement.Location.Y - zone.Y, location.Z - placement.Location.Z - zone.Z);
        Vector3D half = Model.ZoneHalfExtent;
        double localZ = Dot(offset, Axis(new Vector3D(0, 0, 1)));
        return Math.Abs(Dot(offset, Axis(new Vector3D(1, 0, 0)))) <= half.X
            && Math.Abs(Dot(offset, Axis(new Vector3D(0, 1, 0)))) <= half.Y
            && localZ >= -(half.Z + bottomToleranceCm)
            && localZ <= half.Z;

        Vector3D Axis(Vector3D unit) => placement.Rotation.Rotate(Model.ZoneRotation.Rotate(unit));
    }

    private static double Dot(Vector3D a, Vector3D b) => (a.X * b.X) + (a.Y * b.Y) + (a.Z * b.Z);
}
