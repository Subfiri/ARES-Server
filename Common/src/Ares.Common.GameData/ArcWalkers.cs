using System.Collections.Immutable;
using Ares.Structs.Game.Enemies;

namespace Ares.Common.GameData;

/// <summary>The bodies of the ARCs that walk on legs, checked against their damage models.</summary>
public sealed class ArcWalkers
{
    /// <summary>Checks and indexes walking ARCs.</summary>
    /// <param name="walkers">The bodies of each ARC class that walks.</param>
    /// <param name="damage">The damage models of the ARC classes, by class path.</param>
    /// <exception cref="GameDataException">A body cannot belong to its ARC, or an ARC has no feet.</exception>
    public ArcWalkers(ImmutableArray<ArcWalker> walkers, IReadOnlyDictionary<string, ArcDamageModel> damage)
    {
        ArgumentNullException.ThrowIfNull(damage);
        All = walkers;
        foreach (ArcWalker walker in All)
        {
            Check(walker, damage);
        }

        ByClass = GameDataIndex.Unique(All.Select(walker => (walker.ArcClass, walker)), "ARC walker of class", StringComparer.Ordinal);
    }

    /// <summary>Every ARC class that walks on legs, ordered by class path.</summary>
    public ImmutableArray<ArcWalker> All { get; }

    /// <summary>The walking ARCs by class path (<see cref="ArcWalker.ArcClass"/>); any other class has none.</summary>
    public IReadOnlyDictionary<string, ArcWalker> ByClass { get; }

    private static void Check(ArcWalker walker, IReadOnlyDictionary<string, ArcDamageModel> damage)
    {
        if (!damage.TryGetValue(walker.ArcClass, out ArcDamageModel? model))
        {
            throw new GameDataException($"The ARC walker {walker.ArcClass} belongs to a class without a damage model");
        }

        if (walker.Bodies.FirstOrDefault(static body => body.BallRadius is <= 0 || body.Joint?.Spring is { Stiffness: < 0 } or { Damping: < 0 } or { MostForce: < 0 }) is { } broken)
        {
            throw new GameDataException($"The body {broken.Bone} of the ARC walker {walker.ArcClass} has no size, or a spring that pushes it away");
        }

        HashSet<int> known = [];
        foreach (ArcWalkerBody body in walker.Bodies)
        {
            bool valid = body.PartId >= 0 && body.PartId < model.Parts.Count && model.Parts[body.PartId].Bone == body.Bone
                && (body.Joint is { } joint ? known.Contains(joint.ParentPartId) : known.Count == 0) && body.Mass is null or > 0 && known.Add(body.PartId);
            if (!valid)
            {
                throw new GameDataException($"The body {body.Bone} of the ARC walker {walker.ArcClass} is not a part of it or comes before its parent");
            }
        }

        if (walker.Carried.FirstOrDefault(part => part.PartId < 0 || part.PartId >= model.Parts.Count || known.Contains(part.PartId) || !known.Contains(part.BodyPartId)) is { } stray)
        {
            throw new GameDataException($"The part {stray.PartId} of the ARC walker {walker.ArcClass} is not a part of it, or sits on no body");
        }

        if (walker.Trample is { } trample && !(trample.Damage.Amount >= 0 && trample.Area.Radius > 0 && trample.Swing is { Radius: > 0, LeastDamage: >= 0 } swing
            && swing.FullSpeed > swing.MinimumSpeed && swing.MostDamage >= swing.LeastDamage && swing.Hardest >= swing.Weakest))
        {
            throw new GameDataException($"The feet of the ARC walker {walker.ArcClass} hurt no one, or less the faster they are");
        }

        if (walker.Shapes.FirstOrDefault(IsStray) is { } loose)
        {
            throw new GameDataException($"A shape of the part {loose.PartId} of the ARC walker {walker.ArcClass} has no corners, or is not a part of it or sits on no body");
        }

        HashSet<int> seen = [];
        if (walker.SurfacePoints.FirstOrDefault(part => part.PartId < 0 || part.PartId >= model.Parts.Count || !known.Contains(part.BodyPartId) || part.Points.Count == 0 || !seen.Add(part.PartId)) is { } bare)
        {
            throw new GameDataException($"The surface of the part {bare.PartId} of the ARC walker {walker.ArcClass} has no points, or comes twice, is not a part of it or sits on no body");
        }

        if (walker.BodyHit is { } hit && (hit.Shares.Count == 0 || hit.Shapes.Count == 0 || !(hit.Damage.Amount >= 0) || !(hit.ImmuneSeconds > 0) || !Enum.IsDefined(hit.Push) || !Enum.IsDefined(hit.HardPush)
            || hit.Shapes.Any(IsStray)))
        {
            throw new GameDataException($"What the ARC walker {walker.ArcClass} does to players it runs into has no time or shapes, damage below zero, or a shape on no body");
        }

        if (walker.Bodies.All(body => body.Foot is null))
        {
            throw new GameDataException($"The ARC walker {walker.ArcClass} has no feet");
        }

        return;

        bool IsStray(ArcBodyShape shape) => shape.PartId < 0 || shape.PartId >= model.Parts.Count || !known.Contains(shape.BodyPartId) || shape.Points.Count == 0;
    }
}
