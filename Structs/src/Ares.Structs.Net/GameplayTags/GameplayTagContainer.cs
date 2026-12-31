namespace Ares.Structs.Net.GameplayTags;

/// <summary>A set of gameplay tags, without the parents of the tags in it.</summary>
/// <param name="Tags">The tags.</param>
public sealed record GameplayTagContainer(IReadOnlyList<GameplayTag> Tags)
{
    /// <summary>Most tags a container replicates.</summary>
    public const int MaxTags = (1 << CountBits) - 1;

    /// <summary>Bits of the number of tags on the wire.</summary>
    internal const int CountBits = 6;
}
