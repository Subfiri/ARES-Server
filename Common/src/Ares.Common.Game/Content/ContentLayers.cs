using System.Text.Json;
using System.Text.Json.Nodes;

namespace Ares.Common.Game.Content;

/// <summary>A folder of changes to the content. Its files have the names and places of content files and hold only what differs.</summary>
/// <param name="Name">What log lines and errors call it.</param>
/// <param name="Directory">The folder; it may be missing.</param>
public sealed record ContentLayer(string Name, string Directory)
{
    /// <summary>A folder in it that holds something else than content files, or null for none.</summary>
    public string? OtherFolder { get; init; }
}

/// <summary>A file of a layer that was merged into the content.</summary>
/// <param name="Layer">The name of the layer.</param>
/// <param name="File">The content file it changes.</param>
/// <param name="Changes">How many values it set to something else, added or took out.</param>
public sealed record ContentLayerFile(string Layer, string File, int Changes);

/// <summary>
/// The content folder with layers of changes on top. A later layer wins. The merged content is written to a folder of its own, which
/// every Raid can read like any content folder; without a change there is none and the content folder itself is used.
/// </summary>
/// <param name="contentDirectory">The content folder (<c>content-dir</c>), or null when none is set.</param>
/// <param name="layers">The layers, the one that wins last.</param>
/// <param name="mergedDirectory">The folder for the merged content. It is deleted and written anew.</param>
public sealed class ContentLayers(string? contentDirectory, IReadOnlyList<ContentLayer> layers, string mergedDirectory)
{
    private static readonly JsonDocumentOptions s_strict = new() { AllowDuplicateProperties = false };

    private readonly string _merged = Path.GetFullPath(mergedDirectory);
    private readonly List<ContentLayerFile> _files = [];
    private readonly HashSet<string> _added = new(StringComparer.Ordinal);
    private List<ChangedLayer> _changed = [];

    // A layer that has files, with their paths in the content folder.
    private sealed record ChangedLayer(ContentLayer Layer, IReadOnlyList<string> Files)
    {
        public string PathOf(string file) => Path.GetFullPath(Path.Combine(Layer.Directory, file));

        public AresContentException Invalid(string file, string problem) => new($"{Layer.Name}: {PathOf(file)}: {problem}");
    }

    /// <summary>What each file of the layers changed, in the order they were merged.</summary>
    public IReadOnlyList<ContentLayerFile> Files => _files;

    /// <summary>Merges the layers and loads the result.</summary>
    /// <exception cref="AresContentException">The content or a layer cannot be used. The message names the layer at fault.</exception>
    public AresContent Load()
    {
        _changed = [.. layers.Select(layer => new ChangedLayer(layer, FilesOf(layer))).Where(layer => layer.Files.Count > 0)];
        DeleteMerged();
        if (_changed.Count == 0 || !Directory.Exists(contentDirectory))
        {
            return AresContent.Load(contentDirectory);
        }

        Write(_changed.Count);
        try
        {
            return AresContent.Load(_merged);
        }
        catch (AresContentException error)
        {
            throw Explain(error, _ => { });
        }
    }

    /// <summary>
    /// Says which layer made the merged content unusable: the first one with which the same check fails. The merged content is deleted, because
    /// nothing may use it.
    /// </summary>
    /// <param name="error">Why the content of <see cref="Load"/> cannot be used.</param>
    /// <param name="check">The check that failed.</param>
    /// <returns>The error to report, or <paramref name="error"/> itself when no layer changes the content.</returns>
    public AresContentException Explain(AresContentException error, Action<AresContent> check)
    {
        ArgumentNullException.ThrowIfNull(error);
        ArgumentNullException.ThrowIfNull(check);
        if (_changed.Count == 0)
        {
            return error;
        }

        string message = error.Message.Replace(_merged + Path.DirectorySeparatorChar, "", StringComparison.Ordinal);
        string? file = _changed.SelectMany(layer => layer.Files).Where(file => message.Contains(file, StringComparison.Ordinal))
            .MinBy(file => message.IndexOf(file, StringComparison.Ordinal));
        string problem = file is null ? message
            : error.InnerException is JsonException json ? Problem(file, json)
            : message.StartsWith($"{file}: ", StringComparison.Ordinal) ? message[(file.Length + 2)..]
            : message;

        int guilty = _changed.Count - 1;
        while (guilty >= 0 && Fails(guilty))
        {
            guilty--;
        }

        DeleteMerged();
        if (guilty < 0)
        {
            return new AresContentException(error.Message.Replace(_merged, Path.GetFullPath(contentDirectory!), StringComparison.Ordinal), error);
        }

        ChangedLayer layer = _changed[guilty];
        return file is not null && layer.Files.Contains(file) ? layer.Invalid(file, problem)
            : new AresContentException($"{layer.Layer.Name}: its changes in {layer.Layer.Directory} ({string.Join(", ", layer.Files)}) do not fit the content below: {message}", error);

        // Whether the content with only the first layers has the same problem.
        bool Fails(int count)
        {
            Write(count);
            try
            {
                check(AresContent.Load(_merged));
                return false;
            }
            catch (AresContentException other)
            {
                return other.Message == error.Message;
            }
        }
    }

    // The content files a layer changes.
    private static List<string> FilesOf(ContentLayer layer)
    {
        if (!Directory.Exists(layer.Directory))
        {
            return [];
        }

        List<string> files = JsonFiles(layer.Directory);
        if (layer.OtherFolder is { } other)
        {
            files.RemoveAll(file => file.StartsWith($"{other}/", StringComparison.Ordinal));
        }

        return files.Find(file => !AresContent.FileNames.Contains(file, StringComparer.Ordinal)) is { } unknown
            ? throw new AresContentException($"{layer.Name}: {Path.Combine(layer.Directory, unknown)}: this ARES has no content file {unknown}. "
                + "A file of changes has the name and the folder of the content file it changes.")
            : files;
    }

    private static List<string> JsonFiles(string directory) =>
        [.. Directory.EnumerateFiles(directory, "*.json", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(directory, path).Replace(Path.DirectorySeparatorChar, '/')).Order(StringComparer.Ordinal)];

    // Writes the content with the first layers on top.
    private void Write(int count)
    {
        _files.Clear();
        _added.Clear();
        try
        {
            DeleteMerged();
            foreach (string file in JsonFiles(contentDirectory!))
            {
                string source = Path.Combine(contentDirectory!, file);
                string target = Path.Combine(_merged, file);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                ChangedLayer[] changing = [.. _changed.Take(count).Where(layer => layer.Files.Contains(file))];
                if (changing.Length == 0)
                {
                    File.Copy(source, target);
                }
                else
                {
                    File.WriteAllText(target, Merged(file, source, changing)?.ToJsonString() ?? "null");
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new AresContentException($"Cannot merge the content into {_merged}: {error.Message}", error);
        }
    }

    private JsonNode? Merged(string file, string source, IEnumerable<ChangedLayer> changing)
    {
        JsonNode? content = Read(source, problem => new AresContentException($"{source}: {problem}"));
        Dictionary<string, JsonNode> slots = file is AresContent.StashFile or AresContent.LoadoutFile ? ContainerSlots(content) : [];
        foreach (ChangedLayer layer in changing)
        {
            ContentMerge merge = new(ContentLists.Of(file), (place, problem) => layer.Invalid(file, $"{place}: {problem}"));
            content = merge.Apply(content, Read(layer.PathOf(file), problem => layer.Invalid(file, problem)));
            if (file is AresContent.StashFile or AresContent.LoadoutFile)
            {
                KeepContainerSlots(slots, ContainerSlots(content), problem => layer.Invalid(file, problem));
            }

            _files.Add(new ContentLayerFile(layer.Layer.Name, file, merge.Changes));
            _added.UnionWith(merge.Added.Select(place => $"{file}: {place}"));
        }

        return content;
    }

    // The game has the number of slots of every container itself, and shows one that arrives with another number empty. A player may own each
    // container, so none can go. Names everything that is wrong at once.
    private static void KeepContainerSlots(Dictionary<string, JsonNode> shipped, Dictionary<string, JsonNode> merged, Func<string, AresContentException> invalid)
    {
        string[] problems =
        [
            .. shipped.Where(own => merged.TryGetValue(own.Key, out JsonNode? slots) && !JsonNode.DeepEquals(own.Value, slots))
                .Select(own => $"{own.Key}.slotConfig.numberOfSlots: must stay {own.Value.ToJsonString()}, because the game shows the container empty with any other number"),
            .. merged.Keys.Except(shipped.Keys)
                .Select(place => $"{place}: remove this container and the upgrade that leads to it, because the game does not say how many slots it has"),
            .. shipped.Keys.Except(merged.Keys)
                .Select(place => $"{place}: must stay, because players may own this container. To make it unavailable, change the upgrade that leads to it"),
        ];
        if (problems.Length > 0)
        {
            throw invalid(string.Join("; ", problems));
        }
    }

    // The number of slots of each container a file defines, by the place of its definition.
    private static Dictionary<string, JsonNode> ContainerSlots(JsonNode? content)
    {
        Dictionary<string, JsonNode> slots = new(StringComparer.Ordinal);
        foreach (JsonObject definition in ((content as JsonObject)?["definitions"] as JsonArray ?? []).OfType<JsonObject>())
        {
            if ((definition["slotConfig"] as JsonObject)?["numberOfSlots"] is { } count)
            {
                slots[ContentMerge.Entry("definitions", "gameAssetId", definition["gameAssetId"])] = count.DeepClone();
            }
        }

        return slots;
    }

    /// <summary>Reads a JSON file, as strictly as the content files.</summary>
    /// <param name="path">The file.</param>
    /// <param name="invalid">Makes the error for a file that is not valid JSON.</param>
    internal static JsonNode? Read(string path, Func<string, AresContentException> invalid)
    {
        try
        {
            using Stream stream = File.OpenRead(path);
            return JsonNode.Parse(stream, documentOptions: s_strict);
        }
        catch (JsonException error)
        {
            string line = error.LineNumber is { } number ? $" in line {number + 1}" : "";
            throw invalid($"is not valid JSON{line}: {Before(error.Message, " LineNumber:")}");
        }
    }

    // What is wrong with a merged file that has not the shape of its content file, in the words of the file that changed it.
    private string Problem(string file, JsonException error)
    {
        string place = Place(JsonNode.Parse(File.ReadAllText(Path.Combine(_merged, file))), error.Path ?? "$", ContentLists.Of(file));
        string at = place.Length == 0 ? "" : $"{place}: ";
        const string Missing = "missing required properties including: ";
        int missing = error.Message.IndexOf(Missing, StringComparison.Ordinal);
        if (missing < 0)
        {
            return at + (error.Message.Contains("could not be mapped to any .NET member", StringComparison.Ordinal) ? "ARES knows no such field"
                : error.Message.Contains("could not be converted", StringComparison.Ordinal) ? "is not the kind of value ARES expects here"
                : Before(error.Message, " Path:"));
        }

        bool added = _added.Contains($"{file}: {place}");
        return $"{at}lacks {Before(error.Message[(missing + Missing.Length)..], " Path:").TrimEnd('.')}"
            + (added ? ". The content below does not have it (any more), so this adds a new one, which needs every field" : "");
    }

    // The place a JSON path names, with the entries of lists by their key: the merged file counts them differently.
    private static string Place(JsonNode? node, string jsonPath, ContentLists lists)
    {
        string path = "$";
        string place = "";
        foreach (JsonPathPart part in JsonPathPart.Of(jsonPath))
        {
            if (part.Index is { } index)
            {
                node = (node as JsonArray)?.ElementAtOrDefault(index);
                place = lists.Key(path) is { } key && (node as JsonObject)?[key] is { } id ? ContentMerge.Entry(place, key, id) : $"{place}[{index}]";
                path += "[]";
            }
            else
            {
                node = (node as JsonObject)?[part.Name];
                place = place.Length == 0 ? part.Name : $"{place}.{part.Name}";
                path = lists.Member(path, part.Name);
            }
        }

        return place;
    }

    private static string Before(string text, string end) => text.IndexOf(end, StringComparison.Ordinal) is >= 0 and var at ? text[..at] : text;

    private void DeleteMerged()
    {
        try
        {
            if (Directory.Exists(_merged))
            {
                Directory.Delete(_merged, recursive: true);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new AresContentException($"Cannot delete the content merged at the last start, {_merged}: {error.Message}", error);
        }
    }
}
