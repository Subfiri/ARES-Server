using System.Globalization;
using Ares.Common.Terminal;
using Ares.Host.Services.Inventory;

namespace Ares.Host;

internal sealed partial class HostCommands
{
    private const string SetStation = "set";
    private static readonly string[] s_stationCommands = [SetStation];

    // The station command: lists a player's workshop stations and installs or sets a station level.
    private ConsoleCommand Stations => new("station",
    [
        "station <account>  List the player's workshop stations and their levels",
        "station <account> set <technical-name>  Install or set a workshop station to that level (currencies and stash are untouched)",
    ], (words, _, reply) => RunGuarded("Station command", reply, services => StationCommand(services, words, reply)), MinimumWords: 2,
        Complete: preceding => preceding switch
        {
            [_, _] => s_stationCommands,
            [_, _, var subcommand] when subcommand.Equals(SetStation, StringComparison.OrdinalIgnoreCase) => Services?.Players.Catalog.StationNames ?? [],
            _ => [],
        });

    private static void StationCommand(HostServices services, string[] words, Action<string> reply)
    {
        if (services.Accounts.Find(words[1]) is not { } account || services.Players.Find(account.UserId) is not { } player)
        {
            reply($"No account {words[1]}.");
            return;
        }

        StationForPlayer(account.Name, player.Inventory, words[2..], services.MenuInventorySync, reply);
    }

    internal static void StationForPlayer(string accountName, InventoryStore inventory, string[] args, bool menuInventorySync, Action<string> reply)
    {
        InventoryCatalog catalog = inventory.Catalog;
        switch (args)
        {
            case []:
                IReadOnlyList<PlayerStation> stations = inventory.Inventory.Workshop?.Stations ?? [];
                if (stations.Count == 0)
                {
                    reply($"{accountName} has no workshop stations.");
                    return;
                }

                reply($"{accountName} has {stations.Count} workshop station(s):");
                foreach (PlayerStation station in stations.OrderBy(station => station.Slot))
                {
                    string name = catalog.StationName(station.AssetId)
                        ?? station.AssetId.ToString(CultureInfo.InvariantCulture);
                    reply($"  slot {station.Slot}: {name}");
                }

                break;
            case [{ } command, { } technicalName] when command.Equals(SetStation, StringComparison.OrdinalIgnoreCase):
                if (catalog.StationAssetId(technicalName) is null)
                {
                    reply($"Unknown workshop station {OperatorConsole.SafeText(technicalName)}.");
                    return;
                }

                try
                {
                    inventory.AddItem(technicalName, DateTimeOffset.UtcNow);
                    reply(menuInventorySync
                        ? $"Set {accountName} station to {technicalName}. Clients at the main menu show it within 15 seconds."
                        : $"Set {accountName} station to {technicalName}. Start a fresh client to refresh inventory.");
                }
                catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException)
                {
                    reply($"Station set rejected: {OperatorConsole.SafeText(error.Message)}");
                }

                break;
            default:
                reply("Use station <account> [set <technical-name>]. Type help for details.");
                break;
        }
    }
}
