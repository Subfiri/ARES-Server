using System.Globalization;
using System.Text.RegularExpressions;

namespace Ares.Common.Game.Content;

/// <summary>One step of the path in a <see cref="System.Text.Json.JsonException"/>, such as <c>$.weeks[3]['my.name']</c>.</summary>
/// <param name="Name">The member it goes to; empty for an entry of a list.</param>
/// <param name="Index">The entry it goes to, or null for a member.</param>
internal readonly partial record struct JsonPathPart(string Name, int? Index)
{
    /// <summary>The steps of a path.</summary>
    public static IEnumerable<JsonPathPart> Of(string path) => Parts().Matches(path).Select(match => match.Groups["index"] is { Success: true } index
        ? new JsonPathPart("", int.Parse(index.ValueSpan, CultureInfo.InvariantCulture))
        : new JsonPathPart(match.Groups["name"].Value, null));

    [GeneratedRegex("""\[(?<index>\d+)\]|\['(?<name>.*?)'\]|\.(?<name>[^.\[]+)""")]
    private static partial Regex Parts();
}
