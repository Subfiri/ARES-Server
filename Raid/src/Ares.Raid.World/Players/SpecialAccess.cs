using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

/// <summary>
/// The interactions that are special to a character (its interactor's <c>SpecialAccessInteractions</c>): each interaction's own
/// access says whether being listed allows or forbids it.
/// </summary>
/// <param name="Barred">Interactions it may not use although others may.</param>
/// <param name="WayOut">The one that gets it out of where it is, the only one it may focus meanwhile; null for none.</param>
/// <param name="PutDown">The one that puts down what it carries; null for none.</param>
public sealed record SpecialAccess(IReadOnlyList<ulong> Barred, ulong? WayOut, ulong? PutDown)
{
    /// <summary>A character without any.</summary>
    public static SpecialAccess None { get; } = new([], null, null);

    /// <summary>The ones that dig up what the character's metal detector found.</summary>
    public IReadOnlyList<ulong> Found { get; init; } = [];

    /// <summary>The ones of quest objects that count for a goal of the player or a squadmate now.</summary>
    public IReadOnlyList<ulong> ForQuests { get; init; } = [];

    /// <summary>All of them, as many as a client takes: the last of the quest objects go first.</summary>
    public IReadOnlyList<ulong> Interactions =>
    [
        .. ((IReadOnlyList<ulong>)[.. Barred, .. WayOut is { } exit ? (ulong[])[exit] : [], .. PutDown is { } down ? (ulong[])[down] : [], .. Found, .. ForQuests])
            .Take(PropertyCodec.MaxArrayElements),
    ];
}
