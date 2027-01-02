using System.Text.Json.Serialization;
using Ares.Common.Game.Enemies;

namespace Ares.Common.Game.Content;

/// <summary>One of the <c>staggers</c> of an ARC's file (see <see cref="ArcStaggerProfile"/>).</summary>
internal sealed record ArcStaggerDocument(
    [property: JsonPropertyName("partTags")] IReadOnlyList<string> PartTags,
    [property: JsonPropertyName("seconds")] double Seconds,
    [property: JsonPropertyName("again")] bool Again = false,
    [property: JsonPropertyName("combatOnly")] bool CombatOnly = false,
    [property: JsonPropertyName("onHit")] bool OnHit = false,
    [property: JsonPropertyName("openCoreOnly")] bool OpenCoreOnly = false);

/// <summary>Turns the <c>staggers</c> of an ARC's file into its profile.</summary>
internal static class ArcStaggerContent
{
    /// <summary>Checks what makes an ARC stagger.</summary>
    /// <param name="name">The ARC's name.</param>
    /// <param name="rows">Its block.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The profile.</returns>
    public static IReadOnlyList<ArcStaggerProfile> Profile(string name, IReadOnlyList<ArcStaggerDocument> rows, Func<string, AresContentException> invalid) =>
    [
        .. rows.Select(row => row is { PartTags.Count: > 0, Seconds: > 0 and < double.PositiveInfinity } && !row.PartTags.Any(string.IsNullOrWhiteSpace)
            ? new ArcStaggerProfile(row.PartTags, row.Seconds, row.Again, row.CombatOnly, row.OnHit, row.OpenCoreOnly)
            : throw invalid($"{name} staggers: each needs one or more partTags and positive seconds")),
    ];
}
