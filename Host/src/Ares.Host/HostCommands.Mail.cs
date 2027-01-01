using System.Globalization;
using Ares.Common.Terminal;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Persistence;

namespace Ares.Host;

internal sealed partial class HostCommands
{
    // No account can have this name.
    private const string EveryAccount = "*";

    // The mail command: messages for the inbox of the menu.
    private ConsoleCommand Mail => new("mail",
    [
        $"mail <account>|{EveryAccount} <title> | <text>  Send a message to a player's inbox, or to everybody's ({EveryAccount}). They see it the next time they sign in",
        $"mail <account>|{EveryAccount} <title> | <text> | <item> [quantity], <item> [quantity]  The same with items the player can claim once: items, currencies and cosmetics, by technical or in-game name",
    ], (words, line, reply) => RunGuarded("Mail command", reply, services => MailCommand(services, words, line, reply, DateTimeOffset.UtcNow)), MinimumWords: 3);

    private static void MailCommand(HostServices services, string[] words, string line, Action<string> reply, DateTimeOffset now)
    {
        IReadOnlyList<Account> accounts = words[1] == EveryAccount ? services.Accounts.List() : services.Accounts.Find(words[1]) is { } one ? [one] : [];
        if (accounts.Count == 0)
        {
            reply(words[1] == EveryAccount ? "There are no accounts." : $"No account {words[1]}.");
            return;
        }

        string[] parts = Remainder(line, 2).Split('|', StringSplitOptions.TrimEntries);
        if (parts.Length > 3 || parts[0].Length == 0)
        {
            reply($"Use mail <account>|{EveryAccount} <title> | <text> | <item> [quantity], <item> [quantity]. Type help for details.");
            return;
        }

        (IReadOnlyList<PlayerMessageItem> items, string? refusal) = MessageItems(services.Players.Catalog, parts.Length == 3 ? parts[2] : "");
        if (refusal is not null)
        {
            reply(refusal);
            return;
        }

        int sent = 0;
        foreach (Account account in accounts)
        {
            string? problem;
            try
            {
                problem = services.Players.Find(account.UserId) is { } player ? player.Inventory.SendMessage(parts[0], parts.Length > 1 ? parts[1] : "", items, now) : "the account is gone";
            }
            catch (Exception error) when (error is PersistenceException or PersistenceConflictException or InvalidDataException)
            {
                // The others still get it.
                problem = OperatorConsole.SafeText(error.Message);
            }

            if (problem is null)
            {
                sent++;
            }
            else
            {
                reply($"Nothing sent to {account.Name}: {problem}.");
            }
        }

        if (sent > 0)
        {
            reply($"Sent to {(sent == 1 ? "1 player" : $"{sent} players")}. They see it the next time they sign in.");
        }
    }

    private static (IReadOnlyList<PlayerMessageItem> Items, string? Refusal) MessageItems(InventoryCatalog catalog, string list)
    {
        List<PlayerMessageItem> items = [];
        foreach (string[] words in list.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(item => item.Split(' ', StringSplitOptions.RemoveEmptyEntries)))
        {
            (string? name, string? quantity, string? refusal) = NamedItem(words, text => [.. catalog.ItemNamesFor(text), .. catalog.CosmeticNamesFor(text)]);
            if (name is null)
            {
                return ([], refusal);
            }

            long amount = 1;
            if (quantity is not null && !long.TryParse(quantity, NumberStyles.None, CultureInfo.InvariantCulture, out amount) || InventoryStore.MessageItem(catalog, name, amount) is not { } item)
            {
                return ([], $"No item is named {OperatorConsole.SafeText(string.Join(' ', words))}.");
            }

            items.Add(item);
        }

        return (items, null);
    }
}
