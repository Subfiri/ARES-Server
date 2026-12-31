using System.Globalization;
using Ares.Common.Game.Codex;
using Ares.Common.Terminal;
using Ares.Host.Services.Inventory;

namespace Ares.Host;

internal sealed partial class HostCommands
{
    private const string ListCodex = "list";
    private const string UnlockCodex = "unlock";
    private const string ResetCodex = "reset";
    private const string AllCodex = "all";

    // What the names of the entries in the game's data start with.
    private const string EntryStart = "codex_entry_";
    private static readonly string[] s_codexCommands = [ListCodex, UnlockCodex, ResetCodex];

    // The codex command: which texts of the Codex a player has unlocked, and changing that.
    private ConsoleCommand Codex => new("codex",
    [
        $"codex <account> {ListCodex}  Show how much of each entry of the Codex the player has unlocked",
        $"codex <account> {ListCodex} <entry>  Show the texts of an entry and what unlocks them",
        $"codex <account> {UnlockCodex} <entry>|<text id>|{AllCodex}  Unlock an entry, one of its texts or the whole Codex",
        $"codex <account> {ResetCodex} <entry>|<text id>|{AllCodex}  Lock them again; what the player's quests unlock stays, and what their items unlock comes back",
    ], (words, _, reply) => RunGuarded("Codex command", reply, services => CodexCommand(services, words, reply)), MinimumWords: 3,
        Complete: preceding => preceding switch
        {
            [_, _] => s_codexCommands,
            [_, _, _] => Services is { } services ? [AllCodex, .. services.Players.Catalog.Codex.Texts.Select(NameOf).Distinct(StringComparer.Ordinal)] : [],
            _ => [],
        });

    private static void CodexCommand(HostServices services, string[] words, Action<string> reply)
    {
        if (services.Accounts.Find(words[1]) is not { } account || services.Players.Find(account.UserId) is not { } player)
        {
            reply($"No account {words[1]}.");
            return;
        }

        string command = words[2].ToLowerInvariant();
        string? named = words.Length == 4 ? words[3] : null;
        if (words.Length > 4 || !s_codexCommands.Contains(command) || named is null && command != ListCodex)
        {
            reply($"Use codex <account> {ListCodex}, or {UnlockCodex} or {ResetCodex} with an entry, a text id or {AllCodex}. Type help for details.");
            return;
        }

        InventoryStore inventory = player.Inventory;
        bool all = named is null || named.Equals(AllCodex, StringComparison.OrdinalIgnoreCase);
        CodexTextDefinition[] texts = [.. inventory.Catalog.Codex.Texts.Where(text => all || text.Id.ToString(CultureInfo.InvariantCulture) == named
            || NameOf(text).Equals(named, StringComparison.OrdinalIgnoreCase))];
        if (texts.Length == 0)
        {
            reply($"No entry or text {named} in the Codex. codex <account> {ListCodex} shows the entries.");
            return;
        }

        switch (command)
        {
            case ListCodex:
                ListTexts(inventory, account.Name, all, texts, reply);
                return;
            case UnlockCodex:
                inventory.UnlockCodex(texts.Select(text => text.Id));
                break;
            default:
                inventory.LockCodex(texts.Select(text => text.Id).ToHashSet());
                break;
        }

        HashSet<int> meant = [.. texts.Select(text => text.Id)];
        reply($"{account.Name} has {inventory.CodexLines().Count(line => line.Unlocked && meant.Contains(line.Text.Id))} of {meant.Count} texts "
            + $"of {(all ? "the Codex" : named)} now. The client shows it from its next return to the menu.");
    }

    private static void ListTexts(InventoryStore inventory, string account, bool all, IReadOnlyList<CodexTextDefinition> texts, Action<string> reply)
    {
        IReadOnlyList<PlayerCodexLine> lines = inventory.CodexLines();
        if (all)
        {
            reply($"{account} has unlocked {lines.Count(line => line.Unlocked)} of {lines.Count} texts of the Codex.");
            foreach (IGrouping<string, PlayerCodexLine> entry in lines.GroupBy(line => NameOf(line.Text), StringComparer.Ordinal))
            {
                reply($"  {entry.Key}: {entry.Count(line => line.Unlocked)} of {entry.Count()}");
            }

            return;
        }

        HashSet<int> meant = [.. texts.Select(text => text.Id)];
        foreach ((CodexTextDefinition text, bool unlocked) in lines.Where(line => meant.Contains(line.Text.Id)))
        {
            string by = text.Goal is { } goal ? $"{goal.Type} {goal.Target.ToString(CultureInfo.InvariantCulture)} {goal.Item.ToString(CultureInfo.InvariantCulture)}"
                : text.Quest == 0 ? "nothing known"
                : $"{(text.OnAccept ? "accepting" : "completing")} quest {inventory.Catalog.Quests.FirstOrDefault(quest => quest.Id == text.Quest)?.Description.Title ?? "?"}";
            reply($"  {text.Id.ToString(CultureInfo.InvariantCulture)} of {NameOf(text)}: {(unlocked ? "unlocked" : "locked")}, by {by}");
        }
    }

    private static string NameOf(CodexTextDefinition text) => text.Entry.StartsWith(EntryStart, StringComparison.Ordinal) ? text.Entry[EntryStart.Length..] : text.Entry;
}
