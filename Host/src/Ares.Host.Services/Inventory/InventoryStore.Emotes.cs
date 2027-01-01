using Ares.Common.GameData;

namespace Ares.Host.Services.Inventory;

public sealed partial class InventoryStore
{
    /// <summary>Makes the player own <paramref name="emotes"/> from the local operator console, also while a raid is reserved; the wheel stays as it is.</summary>
    /// <returns>How many became owned, and how many were owned already.</returns>
    public (int Granted, int AlreadyOwned) GrantEmotes(IReadOnlyCollection<EmoteDefinition> emotes)
    {
        ArgumentNullException.ThrowIfNull(emotes);
        lock (_lock)
        {
            Refresh();
            long[] granted = [.. emotes.Select(emote => emote.AssetId).Except(_state.Unlocks)];
            if (granted.Length > 0)
            {
                Save(_state with { Revision = checked(_state.Revision + 1), Unlocks = [.. _state.Unlocks, .. granted] });
            }

            return (granted.Length, emotes.Count - granted.Length);
        }
    }
}
