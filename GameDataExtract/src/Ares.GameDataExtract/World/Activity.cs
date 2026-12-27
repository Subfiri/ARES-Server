using System.Collections.Immutable;
using Ares.GameDataExtract.Packages;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>An activity container of a map's trees and the node path from the root down to its node.</summary>
/// <param name="Level">The level that holds it.</param>
/// <param name="Container">The container.</param>
/// <param name="Position">Its position among its node's activities.</param>
/// <param name="Path">The nodes, each with its object path below its area: nodes can be the objects of other nodes, whose names repeat.</param>
internal sealed record Activity(CookedPackage Level, ZenExport Container, int Position, ImmutableArray<(string Name, ActivityNode Node)> Path)
{
    /// <summary>Its node and its position within it.</summary>
    public string Id => $"{Path[^1].Name}/{Position}";

    /// <summary>The titles of the nodes from the root down.</summary>
    public IReadOnlyList<string> Titles => [.. Path.Select(entry => entry.Node.Title ?? entry.Node.Name)];

    /// <summary>The rounds every node of the path applies to; a node whose content tags are emptied applies to all of them.</summary>
    /// <exception cref="InvalidDataException">No round applies to all of them, or a tag is no round configuration.</exception>
    public string[] Rounds()
    {
        string[]? rounds = Path.Select(entry => entry.Node.ContentTags).Where(tags => tags.Count > 0)
            .Aggregate((string[]?)null, (common, tags) => [.. common?.Intersect(tags, StringComparer.Ordinal) ?? tags]);
        return rounds is { Length: > 0 }
            ? [.. ActivityTreeReader.RoundNames(rounds).Order(StringComparer.Ordinal)]
            : throw new InvalidDataException($"{Id}: no round configuration applies to every node of its path");
    }

    /// <summary>The nodes above the container's own that choose only some of their subnodes.</summary>
    public DynamicLootSelection[] Selections() =>
    [
        .. Path.SkipLast(1)
            .Where(entry => entry.Node.SubnodesMin != entry.Node.Subnodes.Length || entry.Node.SubnodesMax != entry.Node.Subnodes.Length || entry.Node.Weighted)
            .Select(entry => new DynamicLootSelection(entry.Name, entry.Node.SubnodesMin, entry.Node.SubnodesMax, entry.Node.Subnodes.Length, entry.Node.Weighted)),
    ];
}
