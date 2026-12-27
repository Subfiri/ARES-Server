using Ares.Structs.Game.Enemies;

namespace Ares.Common.Game.Enemies;

/// <summary>
/// What makes an ARC stagger: a part of one kind that breaks. It stops what it does and stands where it is until that is over.
/// </summary>
/// <param name="PartTags">The gameplay tags of the part, all of which it has.</param>
/// <param name="Seconds">How long it staggers.</param>
/// <param name="Again">Whether it also does so while it staggers already, from the start; otherwise such a part changes nothing then.</param>
/// <param name="CombatOnly">Whether it does so only while it fights.</param>
public sealed record ArcStaggerProfile(IReadOnlyList<string> PartTags, double Seconds, bool Again, bool CombatOnly)
{
    /// <summary>Whether a part is of the kind.</summary>
    /// <param name="part">The part.</param>
    /// <returns>True for one with every tag.</returns>
    public bool Matches(ArcDamagePart part)
    {
        ArgumentNullException.ThrowIfNull(part);
        return PartTags.All(part.Tags.Contains);
    }
}
