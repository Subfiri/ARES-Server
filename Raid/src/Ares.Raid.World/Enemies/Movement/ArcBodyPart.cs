using Ares.Common.GameData;
using Ares.Raid.World.Collision;

namespace Ares.Raid.World.Enemies.Movement;

/// <summary>One moving body of a walking ARC with the shapes on it, in its own space.</summary>
/// <param name="BodyPartId">The part whose body it is.</param>
/// <param name="Middle">The middle of the shapes.</param>
/// <param name="Reach">How far they reach from it, in centimetres.</param>
/// <param name="Shapes">The shapes, each with the part it belongs to.</param>
internal sealed record ArcBodyPart(int BodyPartId, Double3 Middle, double Reach, IReadOnlyList<(int PartId, CornersShape Shape)> Shapes)
{
    /// <summary>The middle of the shapes of each part, by its id.</summary>
    public IReadOnlyDictionary<int, Double3> PartMiddles { get; } = Shapes.GroupBy(shape => shape.PartId, shape => shape.Shape.Points)
        .ToDictionary(part => part.Key, part => part.SelectMany(points => points).Aggregate((one, other) => one + other) * (1.0 / part.Sum(points => points.Length)));

    /// <summary>Sorts shapes by the body they move with.</summary>
    /// <param name="shapes">The shapes.</param>
    /// <returns>The bodies that have any.</returns>
    public static ArcBodyPart[] Of(IEnumerable<ArcBodyShape> shapes) =>
    [
        .. from shape in shapes
           group shape by shape.BodyPartId into body
           let corners = body.SelectMany(shape => shape.Points).Select(Double3.From).ToArray()
           let middle = corners.Aggregate((one, other) => one + other) * (1.0 / corners.Length)
           select new ArcBodyPart(body.Key, middle, corners.Max(corner => (corner - middle).Length()),
               [.. body.Select(shape => (shape.PartId, new CornersShape([.. shape.Points.Select(Double3.From)])))]),
    ];
}
