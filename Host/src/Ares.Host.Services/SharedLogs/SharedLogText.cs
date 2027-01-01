using System.Text;
using System.Text.RegularExpressions;

namespace Ares.Host.Services.SharedLogs;

/// <summary>Rewrites the texts of a log without what is personal in them.</summary>
/// <param name="pseudonyms">The made-up names of this log.</param>
/// <param name="people">Everybody and every host the log names.</param>
internal sealed partial class SharedLogText(SharedLogPseudonyms pseudonyms, SharedLogPeople people)
{
    /// <summary>What stands for a text that is not shown.</summary>
    internal const string Hidden = "[hidden]";

    private const string Folder = "[folder]";

    // What is looked for in a text, besides the names and hosts learned from the log. Where two fit, the first one counts.
    // The version of ARES is shown as it is.
    private const string BeforeNames = """
        (?<shown>(?<!\w)ARES-(?:Host|Raid)\ \d{10}(?!\w))
        |(?<url>(?<![A-Za-z0-9])[A-Za-z][A-Za-z0-9+.-]{1,20}://(?:\[[0-9A-Fa-f:.%]+\])?[^\s"'<>\])},|]+)
        |(?<secret>eyJ[\w-]{5,}(?:\.[\w-]+){0,2}|[\w.+-]{1,64}@[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)*\.[A-Za-z]{2,}(?!\w))
        |(?<path>(?<![A-Za-z0-9])[A-Za-z]:[\\/](?!/)[^\s"'<>|:;,)]*
            |\\\\[^\s"'<>|:;,)]+
            |(?<![\w.~/])(?:~|~?/(?:home|Users|Volumes|private|root|mnt|media|srv|opt|var|tmp|run|etc|usr|data|games|app)(?![\w.-]))/[^\s"'<>|:;,)]*)
        |(?<id>(?<![0-9A-Fa-f])[0-9A-Fa-f]{8}-(?:[0-9A-Fa-f]{4}-){3}[0-9A-Fa-f]{12}(?![0-9A-Fa-f])
            |(?<![A-Za-z0-9_])[0-9A-Fa-f]{32,}(?![A-Za-z0-9_]))
        |(?<account>(?<![A-Za-z0-9_.])\d{15,20}(?![A-Za-z0-9_]|\.\d))
        """;

    private const string AfterNames = """
        |(?<ip>(?<![\w.])\d{1,3}(?:\.\d{1,3}){3}(?!\w|\.\d)(?::\d{1,5}(?!\d))?
            |(?<![\w:.])\[?(?:[0-9A-Fa-f]{0,4}:){2,7}(?:\d{1,3}(?:\.\d{1,3}){3}|[0-9A-Fa-f]{0,4})(?:%\w+)?(?:\](?::\d{1,5})?)?)
        """;

    // A host's name the log does not name elsewhere, with its port. A server text may join a tag and a number like that.
    private const string OnlyInWords = """
        |(?<endpoint>(?<![\w.-])(?:[A-Za-z0-9-]+\.)+[A-Za-z]{2,}:\d{2,5}(?!\d))
        """;

    // A server text may hold a plain word that is also somebody's name: there it is the word.
    private readonly Regex _inText = Pattern(people.Names.Where(name => !SharedLogVocabulary.IsPlain(name)), people.Hosts, AfterNames);
    private readonly Regex _inWords = Pattern(people.Names, people.Hosts, OnlyInWords + AfterNames);

    /// <summary>A text ARES wrote, without the names, ids, addresses and folders in it.</summary>
    internal string Text(string text) => Rewrite(_inText, text, onlyKnownWords: false);

    /// <summary>The same for a text anybody may have written: only the words ARES knows are left.</summary>
    internal string Words(string text) => HiddenRunPattern().Replace(Rewrite(_inWords, text, onlyKnownWords: true), Hidden);

    /// <summary>The reason a raid refused a packet: its words, and the places in ARES's code it ends with.</summary>
    internal string Refusal(string text)
    {
        Match places = PlacesPattern().Match(text);
        return places.Success ? Words(text[..places.Index]) + places.Value : Words(text);
    }

    /// <summary>A version of ARES or of the game's voice client, or the commit ARES was built from; anything else is hidden.</summary>
    internal static string Version(string text) => VersionPattern().IsMatch(text) ? text : Hidden;

    /// <summary>A player: the made-up name for an account's name or id, unless it is the handle or number of one in a raid.</summary>
    internal string Person(string text)
    {
        bool isLongNumber = text.Length > SharedLogPeople.PlayerNumberDigits && text.All(char.IsAsciiDigit);
        return text.Length == 0 || (SharedLogVocabulary.IsPlain(text) && !isLongNumber && !people.Names.Contains(text)) ? text : pseudonyms.Player(text);
    }

    /// <summary>An address, with or without its port.</summary>
    internal string Address(string text) => SharedLogAddress.TryParse(text) is { } address
        ? address.Scheme + pseudonyms.Address(address.Host, address.Port)
        : text.Length == 0 ? text : Hidden;

    /// <summary>The types and the frames of an exception, without its messages and the folders of its source files.</summary>
    internal static string Trace(string exception) => string.Join('\n', TracePattern().Matches(exception).Select(match => match.Groups["code"].Value));

    /// <summary>A folder or file: its name if ARES knows it, but not where it is.</summary>
    internal static string FolderOf(string path)
    {
        string name = path[(path.LastIndexOfAny(['/', '\\']) + 1)..];
        return name.Contains('.', StringComparison.Ordinal) && SharedLogVocabulary.IsKnown(name) ? $"{Folder}/{name}" : Folder;
    }

    private static Regex Pattern(IEnumerable<string> names, IEnumerable<string> hosts, string afterNames)
    {
        return new Regex($"{BeforeNames}{Any("name", names)}{Any("host", hosts)}{afterNames}",
            RegexOptions.IgnorePatternWhitespace | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

        // The longest first: a name may start with another one.
        static string Any(string group, IEnumerable<string> texts)
        {
            string[] escaped = [.. texts.OrderByDescending(text => text.Length).Select(Regex.Escape)];
            return escaped.Length == 0 ? "" : $"|(?<{group}>(?<![A-Za-z0-9_])(?:{string.Join('|', escaped)})(?![A-Za-z0-9_]))";
        }
    }

    private string Rewrite(Regex pattern, string text, bool onlyKnownWords)
    {
        StringBuilder result = new();
        int written = 0;
        Match match = pattern.Match(text);
        while (match.Success)
        {
            if (Replacement(match) is { } replacement)
            {
                result.Append(Rest(text[written..match.Index])).Append(replacement);
                written = match.Index + match.Length;
                match = match.NextMatch();
            }
            else
            {
                match = pattern.Match(text, match.Index + 1);
            }
        }

        return result.Append(Rest(text[written..])).ToString();

        string Rest(string rest) => onlyKnownWords
            ? WordPattern().Replace(rest, static word => SharedLogVocabulary.IsKnown(word.Value) ? word.Value : Hidden)
            : rest;
    }

    // What stands for a match, or null for one that only looked like an address.
    private string? Replacement(Match match)
    {
        string value = match.Value;
        Group? kind = match.Groups.Values.Skip(1).FirstOrDefault(group => group.Success);
        return kind?.Name switch
        {
            "shown" => value,
            "url" => SharedLogAddress.TryParse(value) is null ? Folder : Address(value),
            "endpoint" => Address(value),
            "path" => FolderOf(value),
            "id" => pseudonyms.Id(value),
            "account" or "name" => pseudonyms.Player(value),
            "host" => pseudonyms.Address(value, null),
            "ip" => SharedLogAddress.TryParse(value) is { IsNumeric: true } address ? pseudonyms.Address(address.Host, address.Port) : null,
            _ => Hidden,
        };
    }

    [GeneratedRegex(@"(?<![A-Za-z0-9_./])(?:/Temp)?/Game/[A-Za-z0-9_/.-]+|[A-Za-z0-9_\u0080-\uFFFF]+(?:[-.'][A-Za-z0-9_\u0080-\uFFFF]+)*")]
    private static partial Regex WordPattern();

    [GeneratedRegex(@"\[hidden\](?:[\s.,'-]*\[hidden\])+")]
    private static partial Regex HiddenRunPattern();

    [GeneratedRegex(@" \(at [A-Za-z_][\w`<>]*\.[\w.`<>]+(?: < [A-Za-z_][\w`<>]*\.[\w.`<>]+)*\)\z")]
    private static partial Regex PlacesPattern();

    // 2026010203 and 1.2.3.4-12345678: four numbers on their own would be an address. And the commit 9e6c9f4f5 of 2026-01-02, or none.
    // A build that is no release has the version dev.
    [GeneratedRegex(@"^(?:dev|\d{10}|\d{1,3}(?:\.\d{1,3}){1,2}|\d{1,3}(?:\.\d{1,3}){3}-\d{6,10}|[0-9a-f]{7,40} of \d{4}-\d{2}-\d{2}|unknown)\z")]
    private static partial Regex VersionPattern();

    // Only code of ARES and of what it is built on: a message may hold anything.
    [GeneratedRegex(@"(?<=^|\n\s*|---> )(?<code>(?:Ares|System|Microsoft|MongoDB)\.[A-Za-z0-9_.+`]+)(?=:|\s|\z)|(?<=\n\s*)(?<code>at (?:Ares|System|Microsoft|MongoDB)\.[^\n]*?\))(?=\s*(?:\n|\z| in ))")]
    private static partial Regex TracePattern();
}
