using System.Text.Json;
using System.Text.RegularExpressions;
using Ares.Common.Control;
using Ares.Host.Services.Accounts;

namespace Ares.Host.Services.SharedLogs;

/// <summary>
/// Everybody and every host a log names, learned from the whole log before a line of the shared one is written: a name may
/// stand in a text before the event that tells it is one.
/// </summary>
internal sealed partial class SharedLogPeople(SharedLogPseudonyms pseudonyms)
{
    /// <summary>Digits an account id has at least; a shorter number in a text is not taken for one.</summary>
    internal const int ShortestAccountId = 15;

    /// <summary>Digits a count of players, or a player's number in a raid, has at most; a longer number is an id.</summary>
    internal const int PlayerNumberDigits = 3;

    /// <summary>Account names, whoever typed them.</summary>
    internal HashSet<string> Names { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The names of hosts; an IP address is known by its form wherever it stands.</summary>
    internal HashSet<string> Hosts { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Learns from one event, or from the value of its field <paramref name="name"/>.</summary>
    internal void Learn(JsonElement value, string name = "")
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object when SharedLogFields.Of(name) is SharedLogField.Members or SharedLogField.SentMembers or SharedLogField.Hidden:
                break;
            case JsonValueKind.Object:
                foreach (JsonProperty property in value.EnumerateObject())
                {
                    Learn(property.Value, property.Name);
                }

                LearnSignIn(value);
                LearnRaidAdmin(value);
                break;
            case JsonValueKind.Array:
                foreach (JsonElement item in value.EnumerateArray())
                {
                    Learn(item, name);
                }

                break;
            case JsonValueKind.String:
                LearnText(value.GetString()!, name);
                break;
        }
    }

    private void LearnText(string text, string name)
    {
        switch (SharedLogFields.Of(name))
        {
            case SharedLogField.Name:
            case SharedLogField.Person when !SharedLogVocabulary.IsPlain(text):
                AddPlayer(text);
                break;
            case SharedLogField.Address when SharedLogAddress.TryParse(text) is { IsNumeric: false } address && !SharedLogVocabulary.IsPlain(address.Host):
                Hosts.Add(address.Host);
                break;
        }

        switch (name)
        {
            case "admin_command":
                LearnRaidCommand([.. text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1)]);
                break;
            case "host_admin":
                LearnCommand(text.Split(' ', StringSplitOptions.RemoveEmptyEntries));
                break;
            case "result":
                LearnResult(text);
                break;
        }
    }

    // A sign-in tells an account's name and its id.
    private void LearnSignIn(JsonElement value)
    {
        if (value.TryGetProperty("name", out JsonElement name) && name.ValueKind == JsonValueKind.String
            && value.TryGetProperty("user", out JsonElement user) && user.ValueKind == JsonValueKind.Number)
        {
            pseudonyms.SamePlayer(user.GetRawText(), name.GetString()!);
        }
    }

    // A command of Host's console: the accounts it names.
    private void LearnCommand(string[] words)
    {
        switch (words.Length > 1 ? words[0].ToLowerInvariant() : "")
        {
            case "account" or "friend":
                foreach (string account in words[2..])
                {
                    AddTyped(account);
                }

                break;
            case "inventory" or "experience" or "level" or "skills" or "offers" or "quest" or "codex" or "station" or "research":
                AddTyped(words[1]);
                break;
            case "raid":
                LearnRaidCommand(words[2..]);
                break;
        }
    }

    // A raid's own record of a command: its name, and its arguments on their own.
    private void LearnRaidAdmin(JsonElement value)
    {
        if (value.TryGetProperty("raid_admin", out JsonElement command) && command.ValueKind == JsonValueKind.String
            && value.TryGetProperty("arguments", out JsonElement arguments) && arguments.ValueKind == JsonValueKind.Array)
        {
            LearnRaidCommand([command.GetString()!, .. arguments.EnumerateArray().Select(argument => argument.ToString())]);
        }
    }

    // A command to a raid, without the raid: the player it is about.
    private void LearnRaidCommand(string[] words)
    {
        if (words.Length > 0 && AdminApi.PlayerArgument.TryGetValue(words[0].ToLowerInvariant(), out int player) && words.Length > player + 1)
        {
            AddTyped(words[player + 1]);
        }
    }

    // The answers that tell what belongs to the same player: the players of a raid, the list of accounts, a new name.
    private void LearnResult(string text)
    {
        foreach (Match match in IdThenNamePattern().Matches(text).Concat(NameThenIdPattern().Matches(text)).Concat(RenamedPattern().Matches(text)))
        {
            AddPlayer(match.Groups["name"].Value);
            AddPlayer(match.Groups["id"].Value);
            pseudonyms.SamePlayer(match.Groups["id"].Value, match.Groups["name"].Value);
        }

        foreach (string player in PlayersPattern().Matches(text).SelectMany(match => match.Groups["players"].Value.Split(", ")))
        {
            AddPlayer(player.Trim());
        }
    }

    // Where a name belongs in a command, a plain word or a number is more likely a slip than a player.
    private void AddTyped(string name)
    {
        if (!SharedLogVocabulary.IsPlain(name))
        {
            AddPlayer(name);
        }
    }

    // An id is found by its length wherever it stands, so only names are kept.
    private void AddPlayer(string name)
    {
        if (AccountDirectory.IsValidName(name) && !(name.Length >= ShortestAccountId && name.All(char.IsAsciiDigit)))
        {
            Names.Add(name);
        }
    }

    // Written by a raid's players command: 1234567890123456789 Name Possessed at (…).
    [GeneratedRegex(@"(?<!\d)(?<id>\d{15,20}) (?<name>[A-Za-z0-9_.-]{3,32}) \w+ at \(")]
    private static partial Regex IdThenNamePattern();

    // Written by account list: Name  id 1234567890123456789.
    [GeneratedRegex(@"(?<![A-Za-z0-9_.-])(?<name>[A-Za-z0-9_.-]{3,32})  id (?<id>\d{15,20})")]
    private static partial Regex NameThenIdPattern();

    // Written by account rename: Account Name renamed to Other. Players see …
    [GeneratedRegex(@"\bAccount (?<id>[A-Za-z0-9_.-]{3,32}) renamed to (?<name>[A-Za-z0-9_.-]{3,32}?)\.(?=\s|\z)")]
    private static partial Regex RenamedPattern();

    // Written by raid list.
    [GeneratedRegex(@"  players: (?<players>[^|\n]*)")]
    private static partial Regex PlayersPattern();
}
