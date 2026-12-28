using System.Text.Json;
using System.Text.Json.Nodes;

namespace Ares.Common.Game.Content;

/// <summary>
/// Merges one changes file into the content file below it, as JSON. Objects merge member by member and lists with a key
/// (<see cref="ContentLists"/>) entry by entry; every other value replaces the one below it. <c>"$remove": true</c> takes out the entry or the
/// member it stands in. An added entry goes last.
/// </summary>
/// <param name="lists">The lists of the file.</param>
/// <param name="invalid">Makes the error for a problem at a place of the changes file.</param>
internal sealed class ContentMerge(ContentLists lists, Func<string, string, AresContentException> invalid)
{
    private const string Remove = "$remove";

    // Members that say which kind of thing an object is. An object of another kind has other members, so it replaces the one below.
    private static readonly string[] s_kinds = ["discriminant", "discriminator"];

    private readonly List<string> _added = [];

    /// <summary>How many values the changes file set to something else, added or took out.</summary>
    public int Changes { get; private set; }

    /// <summary>The places of the entries and members the file below does not have.</summary>
    public IReadOnlyList<string> Added => _added;

    /// <summary>Merges a changes file.</summary>
    /// <param name="below">The content below it, which the merge may change.</param>
    /// <param name="changes">The changes file.</param>
    /// <returns>The merged content.</returns>
    /// <exception cref="AresContentException">An entry has no key or stands there twice, or <c>$remove</c> has nothing to take out.</exception>
    public JsonNode? Apply(JsonNode? below, JsonNode? changes) => Merge(below, changes, "$", "");

    private JsonNode? Merge(JsonNode? below, JsonNode? change, string path, string place)
    {
        switch (below, change)
        {
            case (JsonObject members, JsonObject changed) when s_kinds.All(kind => !changed.ContainsKey(kind) || JsonNode.DeepEquals(changed[kind], members[kind])):
                MergeMembers(members, changed, path, place);
                return below;
            case (JsonArray entries, JsonArray changed) when lists.Key(path) is { } key:
                MergeEntries(entries, changed, key, path, place);
                return below;
            default:
                if (JsonNode.DeepEquals(below, change))
                {
                    return below;
                }

                Changes++;
                return change?.DeepClone();
        }
    }

    private void MergeMembers(JsonObject members, JsonObject changed, string path, string place)
    {
        foreach ((string name, JsonNode? change) in changed)
        {
            string member = place.Length == 0 ? name : $"{place}.{name}";
            bool there = members.TryGetPropertyValue(name, out JsonNode? below);
            if (Removes(change, member))
            {
                RequireThere(there, member);
                members.Remove(name);
                Changes++;
            }
            else if (!there)
            {
                members[name] = Add(change, member);
            }
            else if (Merge(below, change, lists.Member(path, name), member) is var merged && !ReferenceEquals(merged, below))
            {
                members[name] = merged;
            }
        }

        // costPackage only shows the price Host charges, so it follows a new price unless the file sets both.
        if (changed.ContainsKey("cost") && !changed.ContainsKey("costPackage") && members["cost"] is JsonObject cost && members["costPackage"] is JsonObject shown)
        {
            shown["costItems"] = new JsonArray([.. (cost["itemAmounts"] as JsonArray ?? []).OfType<JsonObject>().Select(Shown)]);
        }
    }

    private void MergeEntries(JsonArray entries, JsonArray changed, string key, string path, string place)
    {
        HashSet<string> seen = new(StringComparer.Ordinal);
        for (int index = 0; index < changed.Count; index++)
        {
            if (changed[index] is not JsonObject change || change[key] is not JsonValue id)
            {
                throw invalid($"{place}[{index}]", $"needs {key}, which says which entry it changes or adds");
            }

            string entry = Entry(place, key, id);
            if (!seen.Add(entry))
            {
                throw invalid(entry, "is there twice");
            }

            JsonNode? below = entries.FirstOrDefault(other => JsonNode.DeepEquals((other as JsonObject)?[key], id));
            if (Removes(change, entry))
            {
                RequireThere(below is not null, entry);
                entries.Remove(below);
                Changes++;
            }
            else if (below is null)
            {
                entries.Add(Add(change, entry));
            }
            else if (Merge(below, change, $"{path}[]", entry) is var merged && !ReferenceEquals(merged, below))
            {
                entries[entries.IndexOf(below)] = merged;
            }
        }
    }

    /// <summary>How messages name the entry of a list with a key.</summary>
    /// <param name="place">The place of the list.</param>
    /// <param name="key">Its key.</param>
    /// <param name="id">The entry's value of the key.</param>
    public static string Entry(string place, string key, JsonNode? id) => $"{place}[{key} {id}]";

    private JsonNode? Add(JsonNode? change, string place)
    {
        Changes++;
        _added.Add(place);
        return change?.DeepClone();
    }

    private bool Removes(JsonNode? change, string place)
    {
        if (change is not JsonObject members || !members.TryGetPropertyValue(Remove, out JsonNode? remove))
        {
            return false;
        }

        return remove?.GetValueKind() == JsonValueKind.True ? true : throw invalid(place, $"{Remove} can only be true");
    }

    private void RequireThere(bool there, string place)
    {
        if (!there)
        {
            throw invalid(place, $"{Remove} has nothing to take out: the content below does not have it (any more)");
        }
    }

    // An item of a price as the game shows it: the price of an undamaged one.
    private static JsonNode Shown(JsonObject price)
    {
        JsonObject shown = price.DeepClone().AsObject();
        shown["durability"] = 1;
        return shown;
    }
}
