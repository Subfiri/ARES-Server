using Ares.Common.GameData;
using Ares.Common.Terminal;
using Ares.Host.Services.Inventory;

namespace Ares.Host;

internal sealed partial class HostCommands
{
    private const string SkinsCommand = "skins";
    private const string StencilsCommand = "stencils";
    private const string EverySkin = "all";

    // The names the skin commands take: every weapon skin a player can learn, or all of them.
    private IReadOnlyList<string> SkinNames => [EverySkin, .. Services?.Players.Catalog.LearnableSkins.Select(skin => skin.Identity) ?? []];

    // Teaches the player the named weapon skin or every one, or puts their stencils in the stash.
    private static void GrantSkins(InventoryStore inventory, string command, string[] parts, bool menuInventorySync, Action<string> reply)
    {
        IReadOnlyList<ItemSkin> learnable = inventory.Catalog.LearnableSkins;
        ItemSkin[] named = parts is not [var name] ? []
            : [.. learnable.Where(skin => name.Equals(EverySkin, StringComparison.OrdinalIgnoreCase) || name.Equals(skin.Identity, StringComparison.OrdinalIgnoreCase))];
        if (named.Length == 0)
        {
            reply(learnable.Count == 0 ? "The game data has no weapon skins. Extract it again with the ARES-GameDataExtract of this ARES version."
                : $"Use inventory <account> {command} <name>|{EverySkin}, with a name of: {string.Join(", ", learnable.Select(skin => skin.Identity))}");
            return;
        }

        try
        {
            string done;
            bool changed = true;
            if (command == StencilsCommand)
            {
                inventory.AddStencils(named, DateTimeOffset.UtcNow);
                done = $"Added {named.Length} stencils to the stash.";
            }
            else
            {
                (int learned, int known) = inventory.LearnSkins(named);
                done = $"Learned {learned} weapon skins ({known} already known).";
                changed = learned > 0;
            }

            string refresh = !changed ? "" : menuInventorySync ? " Clients at the main menu show them within 15 seconds." : " Start a fresh client to refresh inventory.";
            reply(done + refresh);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException)
        {
            reply($"Weapon skins rejected: {OperatorConsole.SafeText(error.Message)}");
        }
    }
}
