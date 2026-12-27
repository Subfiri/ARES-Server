using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Replication;

namespace Ares.Raid.World.Loot;

/// <summary>The replicated members by which a client shows a search (<see cref="LootView"/>), of a loot container or of anything else that is searched like one.</summary>
internal static class LootSearchValues
{
    /// <summary>The members of the search interaction: its state and its hold while it is held and, once opened, the search as opened.</summary>
    /// <param name="view">What the player sees.</param>
    /// <param name="shown">What the client shows, or null when it has nothing yet.</param>
    /// <param name="holdsEverySearch">Whether a search after the first one still takes its hold.</param>
    /// <returns>The values by member path.</returns>
    public static Dictionary<string, object?> Interaction(LootView view, LootView? shown, bool holdsEverySearch)
    {
        Dictionary<string, object?> values = new()
        {
            [PropertyNames.CurrentInteractionState] = (ulong)view.State,
            [PropertyNames.InteractionServerHoldStartedTime] = view.HoldStartedAt ?? LootInteractions.NoHoldStartedTime,
        };

        if (view.OpenedAt is { } opened)
        {
            Opened(values, opened, holdsEverySearch);
        }
        else if (Closes(view, shown))
        {
            values[PropertyNames.HasBeenOpened] = false;
            values[PropertyNames.FirstOpenedServerTime] = LootInteractions.NotOpenedTime;
        }

        return values;
    }

    /// <summary>
    /// The members of the item container: its id while this player has it open, and its sound while it makes one or the
    /// client still plays one.
    /// </summary>
    /// <param name="view">What the player sees.</param>
    /// <param name="shown">What the client shows, or null when it has nothing yet.</param>
    /// <returns>The values by member path; none when there is nothing to tell.</returns>
    public static Dictionary<string, object?> ItemContainer(LootView view, LootView? shown)
    {
        Dictionary<string, object?> values = [];
        if (view.ItemContainer is { } id)
        {
            values[$"{PropertyNames.Content}.{PropertyNames.Id}"] = id;
            values[$"{PropertyNames.Content}.{PropertyNames.Revision}"] = (ushort)0;
        }

        if (view.Sound != ItemContainerSoundState.None || shown is { Sound: not ItemContainerSoundState.None })
        {
            values[$"{PropertyNames.SoundData}.{PropertyNames.SoundState}"] = (ulong)view.Sound;
        }

        if (!view.Volume.Equals(shown?.Volume ?? 1))
        {
            values[$"{PropertyNames.SoundData}.{PropertyNames.VolumeMultiplier}"] = view.Volume;
        }

        return values;
    }

    /// <summary>The members of the interaction that digs a buried container up.</summary>
    /// <param name="view">What the player sees.</param>
    /// <param name="shown">What the client shows, or null when it has nothing yet.</param>
    /// <returns>The values by member path; none when there is nothing to tell.</returns>
    public static Dictionary<string, object?> Digging(LootView view, LootView? shown) => view.Dig is not { } dig || dig == (shown?.Dig ?? DigView.Unknown)
        ? []
        : new Dictionary<string, object?>
        {
            [PropertyNames.CurrentInteractionState] = (ulong)dig.State,
            [PropertyNames.InteractionServerHoldStartedTime] = dig.HoldStartsAt ?? LootInteractions.NoHoldStartedTime,
            [PropertyNames.PersistedTime] = dig.KeptSeconds,
        };

    /// <summary>Whether a client that shows a container open has to close it: it was filled again.</summary>
    /// <param name="view">What the player sees.</param>
    /// <param name="shown">What the client shows, or null when it has nothing yet.</param>
    /// <returns>True when it has.</returns>
    public static bool Closes(LootView view, LootView? shown) => view.OpenedAt is null && shown is { OpenedAt: not null };

    // What changes on a search interaction once its container has been opened: the breach is over for the whole
    // raid, so the next search needs no raider tool, no hold and no breach animation (the prompt becomes "Search"). A
    // container that holds every search keeps its hold and animation.
    private static void Opened(Dictionary<string, object?> values, double firstOpenedAt, bool holdsEverySearch)
    {
        values[PropertyNames.HasBeenOpened] = true;
        values[PropertyNames.FirstOpenedServerTime] = firstOpenedAt;
        if (holdsEverySearch)
        {
            return;
        }

        values[PropertyNames.EquipRaiderToolDuringInitialization] = false;
        values[PropertyNames.HoldDuration] = LootInteractions.OpenedHoldSeconds;
        values[PropertyNames.UseAnimationContainer] = false;
        values[PropertyNames.UseWaitDelayForAnimationNonLocal] = false;
    }
}
