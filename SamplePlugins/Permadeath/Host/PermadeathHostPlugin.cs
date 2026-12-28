using System.Text.Json;
using System.Text.Json.Nodes;
using Ares.Common.Game.Inventory;
using Ares.Common.Terminal;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Permadeath;

/// <summary>What the plugin keeps for each player in Host's database.</summary>
/// <param name="Raiders">How many raiders the player has lost.</param>
/// <param name="LastCause">What killed the last one.</param>
/// <param name="LastRaid">The ticket of that raid.</param>
public sealed record Losses(int Raiders, string LastCause, string LastRaid);

/// <summary>The half in Host: a player whose raider died starts over.</summary>
public sealed class PermadeathHostPlugin : HostPlugin
{
    private Settings _settings = null!;
    private AccountDirectory _accounts = null!;

    /// <summary>A console command that shows what the plugin keeps.</summary>
    public override IReadOnlyList<ConsoleCommand> Commands =>
    [
        new("deaths", ["deaths <account>  Show how many raiders a player has lost"], (words, _, reply) =>
        {
            if (_accounts.Find(words[1]) is not { } account)
            {
                reply($"There is no account {words[1]}.");
                return;
            }

            reply(Store.ReadPlayer<Losses>(account.UserId) is { } losses
                ? $"{account.Name} has lost {losses.Raiders} raider(s), the last one to: {losses.LastCause}"
                : $"{account.Name} has lost no raider yet.");
        }, MinimumWords: 2, MaximumWords: 2),
    ];

    /// <summary>Reads the settings and gets the accounts, which Host has as a service.</summary>
    public override void OnStarted(IServiceProvider services)
    {
        _settings = Plugin.Settings<Settings>();
        _accounts = services.GetRequiredService<AccountDirectory>();
    }

    /// <summary>
    /// The raid is over for a player, and Host is about to save what they own now. Without a word from the raid the player keeps it all: they
    /// extracted, or the raid crashed.
    /// </summary>
    public override PlayerInventory ChangeSettledInventory(PlayerInventory inventory, RaidResult result, JsonNode? fromRaid)
    {
        if (fromRaid?.Deserialize<Death>() is not { } death)
        {
            return inventory;
        }

        Count(result, death);

        // Host adds what every new account starts with.
        return PlayerInventory.Empty with { Cosmetics = _settings.KeepCosmetics ? inventory.Cosmetics : null };
    }

    private void Count(RaidResult result, Death death)
    {
        Losses losses = Store.ReadPlayer<Losses>(result.UserId) ?? new Losses(0, "", "");

        // Host asks again when it could not save, so the same raid may come twice.
        if (losses.LastRaid == result.TicketId)
        {
            return;
        }

        Store.WritePlayer(result.UserId, new Losses(losses.Raiders + 1, death.Cause, result.TicketId));
        Plugin.Log($"player {result.UserId} lost their raider ({death.Cause}) and starts over");
    }
}
