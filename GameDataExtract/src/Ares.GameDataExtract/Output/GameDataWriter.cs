using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Ares.Common.GameData;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.Output;

/// <summary>
/// Writes a game data directory (layout in <see cref="GameDataFiles"/>): the files of one extraction, then
/// <see cref="GameDataFiles.ManifestFileName"/> listing them. The output is deterministic: the same input gives the same
/// bytes.
/// </summary>
/// <remarks>
/// <para>
/// JSON is UTF-8 without a byte order mark, indented by two spaces, with <c>\n</c> newlines and a final newline.
/// <see cref="Utf8JsonWriter"/> formats numbers culture-invariantly, floating-point values in their shortest
/// round-trip form. Rows are written in the order given and members in declaration order, so tables must come in a
/// stable order and row types must not hold unordered collections. Null members are written as <c>null</c>, so a nullable
/// constructor parameter without a default (such as <c>PointOfInterest.Name</c>), which the reader requires, reads back. The
/// loot tables' long rows (<see cref="s_sparseRows"/>) leave out a member whose constructor parameter has a default (such
/// as <c>PointOfInterest.DynamicLootValue</c>) while it has that value, which the reader then fills in: few of their rows
/// use it. The manifest lists the files ordered by name.
/// </para>
/// <para>
/// Each file is written to a temporary file next to its place. <see cref="WriteManifest"/> moves them all into place, so
/// an extraction that fails before leaves an earlier one as it was; <see cref="Dispose"/> then deletes the temporary
/// files. The move starts by removing the earlier manifest: a directory the servers refuse is left when it stops halfway,
/// instead of one that mixes old and new files.
/// </para>
/// </remarks>
internal sealed class GameDataWriter : IDisposable
{
    private const string TemporaryExtension = ".tmp";
    /// <summary>Schema version of the summary manifest emitted at the end of an extract run.</summary>
    public const int SummarySchemaVersion = 1;

    private const int WriteBufferSize = 1 << 20;

    private static readonly JsonWriterOptions s_jsonOptions = new()
    {
        Indented = true,
        IndentSize = 2,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    // The row types of large tables with members that few rows use.
    private static readonly Type[] s_sparseRows = [typeof(DynamicLootSpawner), typeof(PointOfInterest)];

    // Their metadata, with the optional members left out while they have their default.
    private static readonly JsonSerializerOptions s_sparseOptions = new(GameDataJsonContext.Default.Options)
    {
        TypeInfoResolver = GameDataJsonContext.Default.WithAddedModifier(LeaveOutDefaults),
    };

    private readonly SortedDictionary<string, GameDataFileEntry> _files = new(StringComparer.Ordinal);
    private readonly string _fullPath;

    // The files that are not in their place yet.
    private readonly HashSet<string> _waiting = new(StringComparer.Ordinal);

    /// <summary>Creates a writer into <paramref name="directory"/> (created when missing).</summary>
    public GameDataWriter(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        _fullPath = Path.GetFullPath(directory);
    }

    /// <summary>Size of the files written so far, without the manifest.</summary>
    public long TotalBytes { get; private set; }

    /// <summary>Writes a JSON table: an array of rows in the given order.</summary>
    /// <param name="name">The table's file name (see <see cref="GameDataFiles"/>).</param>
    /// <param name="rows">The rows, in a stable order.</param>
    /// <param name="rowType">Source-generated metadata of the row type (from <see cref="GameDataJsonContext"/>).</param>
    public void WriteTable<TRow>(string name, IEnumerable<TRow> rows, JsonTypeInfo<TRow> rowType)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(rowType);
        JsonTypeInfo written = s_sparseRows.Contains(rowType.Type) ? s_sparseOptions.GetTypeInfo(rowType.Type) : rowType;
        int count = 0;
        Write(name, stream =>
        {
            using (Utf8JsonWriter writer = new(stream, s_jsonOptions))
            {
                writer.WriteStartArray();
                foreach (TRow row in rows)
                {
                    JsonSerializer.Serialize(writer, row, written);
                    count++;
                }

                writer.WriteEndArray();
            }

            stream.Write("\n"u8);
        }, () => count);
    }

    /// <summary>Writes a file that is not a JSON table, such as a map's collision.</summary>
    /// <param name="name">The file's name (see <see cref="GameDataFiles"/>).</param>
    /// <param name="write">Writes the content into the given stream.</param>
    public void WriteFile(string name, Action<Stream> write)
    {
        ArgumentNullException.ThrowIfNull(write);
        Write(name, write, static () => null);
    }

    /// <summary>Puts the files written so far in their place, and writes their manifest.</summary>
    /// <param name="gameBuildId">Steam build id of the game the data was extracted from.</param>
    /// <param name="extractorVersion">ARES version of this extractor.</param>
    /// <returns>The manifest's full path.</returns>
    public string WriteManifest(int gameBuildId, string extractorVersion)
    {
        ArgumentException.ThrowIfNullOrEmpty(extractorVersion);
        GameDataManifest manifest = new(gameBuildId, extractorVersion, [.. _files.Values]);
        Directory.CreateDirectory(_fullPath);
        string path = Path.Combine(_fullPath, GameDataFiles.ManifestFileName);
        WriteTemporary(path, stream =>
        {
            using (Utf8JsonWriter writer = new(stream, s_jsonOptions))
            {
                JsonSerializer.Serialize(writer, manifest, GameDataJsonContext.Default.GameDataManifest);
            }

            stream.Write("\n"u8);
        });

        File.Delete(path);
        foreach (string file in _files.Keys.Select(PathOf).Append(path))
        {
            File.Move(file + TemporaryExtension, file, overwrite: true);
            _waiting.Remove(file);
        }

        return path;
    }

    /// <summary>
    /// Formats a deterministic JSON summary manifest containing the schema version and asset counts for all files written so far.
    /// </summary>
    /// <param name="gameBuildId">Steam build id of the game the data was extracted from.</param>
    /// <param name="extractorVersion">ARES version of this extractor.</param>
    /// <returns>Formatted UTF-8 JSON with Unix newlines.</returns>
    public string FormatSummaryManifest(int gameBuildId, string extractorVersion)
    {
        ArgumentException.ThrowIfNullOrEmpty(extractorVersion);
        int tableCount = 0;
        long totalRows = 0;
        foreach (GameDataFileEntry entry in _files.Values)
        {
            if (entry.RowCount is not { } rows)
            {
                continue;
            }

            tableCount++;
            totalRows += rows;
        }

        using MemoryStream buffer = new();
        using (Utf8JsonWriter writer = new(buffer, s_jsonOptions))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", SummarySchemaVersion);
            writer.WriteNumber("gameBuildId", gameBuildId);
            writer.WriteString("extractorVersion", extractorVersion);
            writer.WriteNumber("fileCount", _files.Count);
            writer.WriteNumber("tableCount", tableCount);
            writer.WriteNumber("binaryFileCount", _files.Count - tableCount);
            writer.WriteNumber("totalRows", totalRows);
            writer.WriteNumber("totalBytes", TotalBytes);
            writer.WriteStartArray("files");
            foreach (GameDataFileEntry entry in _files.Values)
            {
                writer.WriteStartObject();
                writer.WriteString("name", entry.Name);
                writer.WriteString("sha256", entry.Sha256);
                if (entry.RowCount is { } rows)
                {
                    writer.WriteNumber("rowCount", rows);
                }
                else
                {
                    writer.WriteNull("rowCount");
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        buffer.Write("\n"u8);
        return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>Deletes the files that did not get to their place.</summary>
    public void Dispose()
    {
        foreach (string file in _waiting)
        {
            File.Delete(file + TemporaryExtension);
        }

        _waiting.Clear();
    }

    private static void LeaveOutDefaults(JsonTypeInfo type)
    {
        if (!s_sparseRows.Contains(type.Type))
        {
            return;
        }

        foreach (JsonPropertyInfo property in type.Properties)
        {
            if (property.AssociatedParameter is { HasDefaultValue: true, DefaultValue: var fallback })
            {
                property.ShouldSerialize = (_, value) => !Equals(value, fallback);
            }
        }
    }

    private void Write(string name, Action<Stream> write, Func<int?> rowCount)
    {
        if (!GameDataFiles.IsValidName(name))
        {
            throw new ArgumentException($"'{name}' is not a valid game data file name.", nameof(name));
        }

        string path = PathOf(name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        (string hash, long length) = WriteTemporary(path, write);
        _files[name] = new GameDataFileEntry(name, hash, rowCount());
        TotalBytes += length;
    }

    private string PathOf(string name) => Path.Combine(_fullPath, name.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>Writes the temporary file of a file; returns the SHA-256 (lowercase hex) and the length of its content.</summary>
    private (string Hash, long Length) WriteTemporary(string path, Action<Stream> write)
    {
        _waiting.Add(path);
        using FileStream stream = new(path + TemporaryExtension, FileMode.Create, FileAccess.ReadWrite, FileShare.None, WriteBufferSize);
        write(stream);
        stream.Position = 0;
        return (Convert.ToHexStringLower(SHA256.HashData(stream)), stream.Length);
    }
}
