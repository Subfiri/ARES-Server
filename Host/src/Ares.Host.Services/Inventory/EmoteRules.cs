using Ares.Common.GameData;
using Ares.Structs.Game.Characters;

namespace Ares.Host.Services.Inventory;

/// <summary>
/// The emotes a player can own (<see cref="PlayerInventory.Unlocks"/>) and the wheel that holds the ones they take into a
/// raid. Built once at startup.
/// </summary>
internal sealed class EmoteRules
{
    /// <summary>Builds the rules.</summary>
    internal EmoteRules(EmoteCatalog catalog)
    {
        Catalog = catalog;
        Starting = [.. catalog.DefaultWheel.OfType<EmoteDefinition>().Select(emote => emote.AssetId).Distinct()];
        Grantable = [.. catalog.All.Where(emote => emote.EmoteType != EmoteProtocol.SelfieType)];
    }

    /// <summary>The emotes and the expression tree.</summary>
    internal EmoteCatalog Catalog { get; }

    /// <summary>Asset ids of the emotes every account owns: those of the default wheel.</summary>
    internal IReadOnlyList<long> Starting { get; }

    /// <summary>The emotes an operator can give, by technical name: all but those for the camera, which every player has.</summary>
    internal IReadOnlyList<EmoteDefinition> Grantable { get; }

    /// <summary>
    /// The emotes as saved in each slot of the first wheel, in slot order: the chosen ones, else the default wheel; null for an
    /// empty slot.
    /// </summary>
    internal long?[] Saved(PlayerInventory inventory) =>
    [
        .. Catalog.DefaultWheel.Select((emote, slot) => inventory.EmoteWheel is { } chosen ? chosen.ElementAtOrDefault(slot) : emote?.AssetId),
    ];

    /// <summary>
    /// The emotes the slots of the first wheel hold, in slot order: the saved ones a player owns and the slot takes, each in
    /// its first slot; null for any other slot.
    /// </summary>
    internal long?[] Wheel(PlayerInventory inventory)
    {
        HashSet<long> loose = [.. inventory.Unlocks];
        return [.. Saved(inventory).Select((saved, slot) => saved is { } emote && Catalog.Wheel[slot].Children.Contains(emote) && loose.Remove(emote) ? saved : null)];
    }
}
