using Ares.Common.GameData;
using Ares.Common.Terminal;
using Ares.Host.Services.Inventory;

namespace Ares.Host;

internal sealed partial class HostCommands
{
    private const string EmotesCommand = "emotes";
    private const string EveryEmote = "all";

    // The names the emote command takes: every emote a player can own, or all of them.
    private IReadOnlyList<string> EmoteNames => [EveryEmote, .. Services?.Players.Catalog.Emotes.Select(emote => emote.TechnicalName) ?? []];

    // Gives the player the named emote or every one; the player puts it on the wheel in the menu.
    private static void GrantEmotes(InventoryStore inventory, string[] parts, bool menuInventorySync, Action<string> reply)
    {
        IReadOnlyList<EmoteDefinition> emotes = inventory.Catalog.Emotes;
        EmoteDefinition[] named = parts is not [var name] ? []
            : [.. emotes.Where(emote => name.Equals(EveryEmote, StringComparison.OrdinalIgnoreCase) || name.Equals(emote.TechnicalName, StringComparison.OrdinalIgnoreCase))];
        if (named.Length == 0)
        {
            reply($"Use inventory <account> {EmotesCommand} <name>|{EveryEmote}, with a name of: {string.Join(", ", emotes.Select(emote => emote.TechnicalName))}");
            return;
        }

        try
        {
            (int granted, int owned) = inventory.GrantEmotes(named);
            string refresh = granted == 0 ? "" : menuInventorySync ? " Clients at the main menu show them within 15 seconds." : " Start a fresh client to refresh inventory.";
            reply($"Gave {granted} emotes ({owned} already owned).{refresh}");
        }
        catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException)
        {
            reply($"Emotes rejected: {OperatorConsole.SafeText(error.Message)}");
        }
    }
}
