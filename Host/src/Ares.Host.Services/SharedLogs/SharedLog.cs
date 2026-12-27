using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Ares.Host.Services.SharedLogs;

/// <summary>What a shared copy of a log holds.</summary>
/// <param name="Path">The copy.</param>
/// <param name="Lines">Its lines, as many as the log had.</param>
/// <param name="HiddenLines">Lines left out because they are not log events.</param>
/// <param name="HiddenFields">Fields left out because ARES does not know them.</param>
/// <param name="Players">Players with a made-up name.</param>
/// <param name="Addresses">Addresses with a made-up name.</param>
public sealed record SharedLogCopy(string Path, int Lines, int HiddenLines, int HiddenFields, int Players, int Addresses);

/// <summary>
/// Copies a log of ARES-Host or ARES-Raid without personal data, for a server owner to post. Names, ids and addresses become
/// made-up ones that stay the same through the copy; what ARES does not know is hidden (see <see cref="SharedLogFields"/>).
/// </summary>
public sealed class SharedLog
{
    private static readonly JsonWriterOptions s_writing = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly SharedLogPseudonyms _pseudonyms = new();
    private readonly SharedLogText _text;
    private int _hiddenFields;

    private SharedLog(IEnumerable<string> lines)
    {
        SharedLogPeople people = new(_pseudonyms);
        foreach (string line in lines)
        {
            EndsWithEvent = Learn(people, line);
            Events += EndsWithEvent ? 1 : 0;
            Lines++;
        }

        _text = new SharedLogText(_pseudonyms, people);
    }

    private int Lines { get; }

    private int Events { get; }

    // Whether the last line was whole. If not, Host may have written the rest of it since, which nothing was learned from.
    private bool EndsWithEvent { get; }

    /// <summary>
    /// Copies the log <paramref name="path"/> to a file beside it, <c>name-shared.log</c>, replacing an earlier copy. The log
    /// may still be written to: the copy ends where the log did at the start.
    /// </summary>
    /// <param name="path">The log.</param>
    /// <returns>What the copy holds.</returns>
    /// <exception cref="InvalidDataException">The file holds no event of an ARES log.</exception>
    /// <exception cref="IOException">The log cannot be read or the copy cannot be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The log or its folder is closed to ARES.</exception>
    public static SharedLogCopy Create(string path)
    {
        string source = Path.GetFullPath(path);
        string copy = Path.Combine(Path.GetDirectoryName(source) ?? "", $"{Path.GetFileNameWithoutExtension(source)}-shared{Path.GetExtension(source)}");

        // Host keeps its log open for writing.
        using FileStream file = new(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        SharedLog log = new(Read(file));
        if (log.Events == 0)
        {
            throw new InvalidDataException("it is not a log of ARES: no line of it is a log event");
        }

        string unfinished = $"{copy}.{Guid.NewGuid():N}.tmp";
        int hiddenLines = 0;
        try
        {
            using (StreamWriter writer = new(unfinished, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
            {
                foreach ((int index, string line) in Read(file).Take(log.Lines).Index())
                {
                    string? shared = index < log.Lines - 1 || log.EndsWithEvent ? log.Rewrite(line) : null;
                    hiddenLines += shared is null ? 1 : 0;
                    writer.WriteLine(shared ?? """{"hidden_line":"not a log event"}""");
                }
            }

            File.Move(unfinished, copy, overwrite: true);
        }
        finally
        {
            File.Delete(unfinished);
        }

        return new SharedLogCopy(copy, log.Lines, hiddenLines, log._hiddenFields, log._pseudonyms.Players, log._pseudonyms.Addresses);
    }

    /// <summary>The lines of a log as they would be in its shared copy; null for one that is no log event.</summary>
    internal static IReadOnlyList<string?> Rewrite(IReadOnlyList<string> lines)
    {
        SharedLog log = new(lines);
        return [.. lines.Select(log.Rewrite)];
    }

    // Every line of the file, from its start.
    private static IEnumerable<string> Read(FileStream file)
    {
        file.Position = 0;
        using StreamReader reader = new(file, leaveOpen: true);
        while (reader.ReadLine() is { } line)
        {
            yield return line;
        }
    }

    // The event of a line, also behind the time and the program's name that a service manager puts before it.
    private static JsonDocument? Parse(string line)
    {
        int start = line.IndexOf('{', StringComparison.Ordinal);
        if (start < 0)
        {
            return null;
        }

        try
        {
            return JsonDocument.Parse(line.AsMemory(start));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Whether the line is an event. A text with half a character in it (\ud800) is only found broken when it is read.
    private static bool Learn(SharedLogPeople people, string line)
    {
        using JsonDocument? entry = Parse(line);
        if (entry is null)
        {
            return false;
        }

        try
        {
            people.Learn(entry.RootElement);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private string? Rewrite(string line)
    {
        using JsonDocument? entry = Parse(line);
        if (entry is null)
        {
            return null;
        }

        try
        {
            return Rewrite(entry.RootElement);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private string Rewrite(JsonElement entry)
    {
        using MemoryStream shared = new();
        using (Utf8JsonWriter writer = new(shared, s_writing))
        {
            int before = _hiddenFields;
            writer.WriteStartObject();
            WriteFields(writer, entry);
            if (_hiddenFields > before)
            {
                writer.WriteNumber("hidden_fields", _hiddenFields - before);
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(shared.GetBuffer(), 0, (int)shared.Length);
    }

    private void WriteFields(Utf8JsonWriter writer, JsonElement fields)
    {
        foreach (JsonProperty field in fields.EnumerateObject())
        {
            if (SharedLogFields.Of(field.Name) is { } kind)
            {
                writer.WritePropertyName(field.Name);
                Write(writer, field.Value, kind);
            }
            else
            {
                _hiddenFields++;
            }
        }
    }

    // An object whose members are not fields. Two names that are hidden alike are the same afterwards: the first one stays.
    private void WriteMembers(Utf8JsonWriter writer, JsonElement members, bool sent)
    {
        HashSet<string> written = new(StringComparer.Ordinal);
        foreach (JsonProperty member in members.EnumerateObject())
        {
            string name = sent ? _text.Words(member.Name) : _text.Text(member.Name);
            if (!written.Add(name))
            {
                continue;
            }

            writer.WritePropertyName(name);
            Write(writer, member.Value, sent ? SharedLogField.Words : SharedLogField.Text);
        }
    }

    private void Write(Utf8JsonWriter writer, JsonElement value, SharedLogField kind)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object or JsonValueKind.Array or JsonValueKind.String or JsonValueKind.Number when kind is SharedLogField.Hidden:
                writer.WriteStringValue(SharedLogText.Hidden);
                break;
            case JsonValueKind.Object:
                writer.WriteStartObject();
                if (kind is SharedLogField.Members or SharedLogField.SentMembers)
                {
                    WriteMembers(writer, value, kind is SharedLogField.SentMembers);
                }
                else
                {
                    WriteFields(writer, value);
                }

                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (JsonElement item in value.EnumerateArray())
                {
                    Write(writer, item, kind);
                }

                writer.WriteEndArray();
                break;
            case JsonValueKind.String:
                writer.WriteStringValue(Shown(value.GetString()!, kind));
                break;
            case JsonValueKind.Number:
                WriteNumber(writer, value, kind);
                break;
            default:
                value.WriteTo(writer);
                break;
        }
    }

    private string Shown(string text, SharedLogField kind) => kind switch
    {
        SharedLogField.Text or SharedLogField.Members => _text.Text(text),
        SharedLogField.Name => text.Length == 0 ? text : _pseudonyms.Player(text),
        SharedLogField.Person => _text.Person(text),
        SharedLogField.Address => _text.Address(text),
        SharedLogField.Folder => SharedLogText.FolderOf(text),
        SharedLogField.Refusal => _text.Refusal(text),
        SharedLogField.Version => SharedLogText.Version(text),
        SharedLogField.Trace => SharedLogText.Trace(text),
        _ => _text.Words(text),
    };

    private void WriteNumber(Utf8JsonWriter writer, JsonElement number, SharedLogField kind)
    {
        string digits = number.GetRawText();
        bool isAccountId = digits.Length >= SharedLogPeople.ShortestAccountId && digits.All(char.IsAsciiDigit);
        switch (kind)
        {
            case SharedLogField.Address when number.TryGetInt32(out int port):
                writer.WriteStringValue(_pseudonyms.Port(port));
                break;
            case SharedLogField.Address or SharedLogField.Folder or SharedLogField.Trace:
                writer.WriteStringValue(SharedLogText.Hidden);
                break;
            case SharedLogField.Name:
            case SharedLogField.Person when digits.Length > SharedLogPeople.PlayerNumberDigits:
            case var _ when isAccountId:
                writer.WriteStringValue(_pseudonyms.Player(digits));
                break;
            default:
                number.WriteTo(writer);
                break;
        }
    }
}
