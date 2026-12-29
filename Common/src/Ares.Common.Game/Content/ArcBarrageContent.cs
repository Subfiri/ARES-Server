using System.Text.Json.Serialization;
using Ares.Common.Game.Enemies;
using Ares.Structs.Game.Enemies;

namespace Ares.Common.Game.Content;

/// <summary>The <c>barrage</c> of an ARC's file (see <see cref="ArcBarrageProfile"/>).</summary>
internal sealed record ArcBarrageDocument([property: JsonPropertyName("target")] ArcTargetBodyDocument Target);

/// <summary>Turns the <c>barrage</c> of an ARC's file into its profile.</summary>
internal static class ArcBarrageContent
{
    /// <summary>Checks the barrage of an ARC.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="row">Its barrage block.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The profile.</returns>
    public static ArcBarrageProfile Profile(ArcClass arc, ArcBarrageDocument row, Func<string, AresContentException> invalid)
    {
        if (arc.Barrage is null)
        {
            throw invalid($"{arc.Name} has barrage, but is no ARC with one");
        }

        ArcTargetBodyDocument target = row.Target ?? throw invalid($"{arc.Name} needs barrage.target");
        double[] positive = [target.MiddleHeight, target.Radius, target.HalfHeight];
        return positive.All(value => value > 0 && double.IsFinite(value)) && target.HalfHeight >= target.Radius
            ? new ArcBarrageProfile(new ArcTargetBody(target.MiddleHeight, target.Radius, target.HalfHeight))
            : throw invalid($"{arc.Name} barrage: the target's sizes must be positive, and its halfHeight at least its radius");
    }
}
