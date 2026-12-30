using Ares.Raid.World.Loot;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>A container all players share, as every client sees it.</summary>
/// <param name="Player">User id of the raider who is at it, or null.</param>
/// <param name="HoldStartsAt">Server world time their hold starts.</param>
/// <param name="Volume">How loud they search.</param>
/// <param name="OpenedAt">Server world time someone looked inside first, or null before.</param>
/// <param name="Sound">The sound it makes.</param>
public readonly record struct SharedContainerState(
    long? Player = null,
    double HoldStartsAt = 0,
    double Volume = 1,
    double? OpenedAt = null,
    ItemContainerSoundState Sound = ItemContainerSoundState.None)
{
    /// <summary>What a player sees of the search.</summary>
    /// <param name="usable">Whether it can be searched now.</param>
    /// <param name="itemContainer">Id of the container among their containers while they have it open, else null.</param>
    /// <returns>The view.</returns>
    public LootView Search(bool usable, int? itemContainer) =>
        itemContainer is not null ? new LootView(CurrentInteractionState.Ongoing, null, OpenedAt, itemContainer, Sound, Volume)
        : !usable ? new LootView(CurrentInteractionState.Disabled, null, null, null)
        : new LootView(Player is not null ? CurrentInteractionState.Ongoing : OpenedAt is null ? CurrentInteractionState.Idle : CurrentInteractionState.SuccessIdle,
            Player is null ? null : HoldStartsAt, OpenedAt, null, Sound, Volume);
}

/// <summary>A container one raider at a time can search. What they leave inside stays for the next one.</summary>
/// <param name="items">What is inside, slot by slot.</param>
internal sealed class SharedContainer(IReadOnlyList<ContainerItem?> items)
{
    // Named, since a struct made without any value has no volume.

    /// <summary>Its state.</summary>
    public SharedContainerState State { get; private set; } = new(Player: null);

    /// <summary>What is inside, slot by slot.</summary>
    public IReadOnlyList<ContainerItem?> Items { get; private set; } = items;

    /// <summary>Whether nothing is inside.</summary>
    public bool Empty { get; private set; } = Nothing(items);

    /// <summary>A raider starts to search it.</summary>
    /// <param name="player">User id of the raider.</param>
    /// <param name="holdStartsAt">Server world time their hold starts.</param>
    /// <param name="volume">How loud they search.</param>
    /// <returns>False when someone is at it already.</returns>
    public bool TrySearch(long player, double holdStartsAt, double volume)
    {
        if (!double.IsFinite(holdStartsAt) || !double.IsFinite(volume) || State.Player is not null)
        {
            return false;
        }

        State = State with { Player = player, HoldStartsAt = holdStartsAt, Volume = volume };
        return true;
    }

    /// <summary>The raider who is at it looks inside.</summary>
    /// <param name="world">Server world time.</param>
    public void LookInside(double world)
    {
        if (!double.IsFinite(world))
        {
            return;
        }

        State = State with { OpenedAt = State.OpenedAt ?? world };
    }

    /// <summary>Keeps what a raider left inside.</summary>
    /// <param name="items">Its slots.</param>
    public void Store(IReadOnlyList<ContainerItem?> items) => (Items, Empty) = (items, Nothing(items));

    /// <summary>Sets the sound it makes while someone is at it.</summary>
    /// <param name="sound">The sound.</param>
    public void SetSound(ItemContainerSoundState sound)
    {
        if (State.Player is not null)
        {
            State = State with { Sound = sound };
        }
    }

    /// <summary>A raider lets go of it. Nothing happens when they are not at it.</summary>
    /// <param name="player">User id of the raider.</param>
    public void Release(long player)
    {
        if (State.Player == player)
        {
            State = new SharedContainerState(OpenedAt: State.OpenedAt);
        }
    }

    /// <summary>Fills it again, as if nobody had ever been at it.</summary>
    /// <param name="items">Its slots.</param>
    public void Refill(IReadOnlyList<ContainerItem?> items)
    {
        State = new SharedContainerState(Player: null);
        Store(items);
    }

    private static bool Nothing(IReadOnlyList<ContainerItem?> items) => items.All(item => item is null);
}
