using Ares.GameDataExtract.Packages;
using Ares.Structs.Game.Enemies;

namespace Ares.GameDataExtract.Enemies;

/// <summary>A capability an ARC's capability service makes (see <see cref="ArcCapabilityReader"/>), whatever its ability does.</summary>
/// <param name="ArcClass">The ARC's Blueprint class path.</param>
/// <param name="Id">The capability id.</param>
/// <param name="Name">The capability's name (<c>OptionalName</c>).</param>
/// <param name="PartIds">
/// The parts of the damage model the capability belongs to, by part id. For one of static mesh parts alone these are the
/// parts that carry them (<see cref="Mounts"/>); none when it is not known what carries one.
/// </param>
/// <param name="MatchingParts">
/// How many parts match its definition's required tags: those of <paramref name="PartIds"/>, matching static mesh parts,
/// and for a capability made per matching part every other matching part.
/// </param>
/// <param name="RequiredIntactness">Share of <paramref name="MatchingParts"/> it needs to work (<c>RequiredIntactnessUNorm</c>).</param>
/// <param name="RequireTargetToStart">Whether it starts only with a target (<c>bRequireTargetToStart</c>).</param>
/// <param name="StateMachine">Its Blueprint state machine class, or <see langword="null"/> when it names none.</param>
/// <param name="Ability">Its Blueprint ability class, or <see langword="null"/> when it grants none.</param>
/// <param name="AbilityScript">The script class <paramref name="Ability"/> derives from, or <see langword="null"/> when it is no known script type.</param>
internal sealed record ArcCapability(
    string ArcClass,
    int Id,
    string Name,
    IReadOnlyList<int> PartIds,
    int MatchingParts,
    double RequiredIntactness,
    bool RequireTargetToStart,
    ExportRef? StateMachine,
    ExportRef? Ability,
    string? AbilityScript)
{
    /// <summary>The groups it is used by (<c>Groups</c>), such as <c>Part.Capability.Weapon.Primary</c>.</summary>
    public IReadOnlyList<string> Groups { get; init; } = [];

    /// <summary>
    /// The static mesh parts it belongs to when it belongs to no part of the damage model. Nothing can hit such a part, so it
    /// works for as long as the part that carries it.
    /// </summary>
    public IReadOnlyList<ArcMount> Mounts { get; init; } = [];

    /// <summary>The tags of each part it belongs to: those of its static mesh parts, else those of its parts of <paramref name="model"/>.</summary>
    public IReadOnlyList<IReadOnlyList<string>> Tags(ArcDamageModel model) =>
        Mounts.Count > 0 ? [.. Mounts.Select(mount => mount.Tags)] : [.. PartIds.Select(part => model.Parts[part].Tags)];

    /// <summary>
    /// Whether the capability withstands the loss of as many of <see cref="PartIds"/> as if they were all its matching
    /// parts. It needs <c>max(floor(matching parts × share), 1)</c> working parts and counts every matching part, but only
    /// the loss of its own, so a capability made per matching part can outlive its part.
    /// </summary>
    public bool CountsOnlyItsParts => Spare(MatchingParts) == Spare(PartIds.Count);

    /// <summary>How many of <paramref name="parts"/> can break before too few work.</summary>
    private int Spare(int parts) => parts - Math.Max((int)Math.Floor(parts * RequiredIntactness), 1);
}

/// <summary>A static mesh part a capability belongs to.</summary>
/// <param name="PartId">The part of the damage model that carries it.</param>
/// <param name="Socket">The socket or bone of that part it is attached to; null for one that hangs on the ARC itself.</param>
/// <param name="Tags">Its tags.</param>
internal sealed record ArcMount(int PartId, string? Socket, IReadOnlyList<string> Tags);

/// <summary>A capability left out of the extracted weapons.</summary>
/// <param name="ArcClass">The ARC's Blueprint class path.</param>
/// <param name="Id">The capability id.</param>
/// <param name="Name">The capability's name.</param>
/// <param name="Reason">Why it is left out.</param>
internal sealed record SkippedArcCapability(string ArcClass, int Id, string Name, string Reason);
