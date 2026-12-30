using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Players;

/// <summary>
/// A dead raider's body: the character stays where it died and holds the items its owner dropped
/// (<see cref="Inventory.RaidInventory.DeathDrops"/>). Other players loot it one at a time, from the opening of its loot
/// until they close it; what they leave inside stays. A looter without room for all of it sees the first items, and the
/// others once they open it again. It lasts its lifetime, or until the raid ends.
/// <para>Not thread-safe: the raid's game loop owns it.</para>
/// </summary>
public sealed class PlayerBody
{
    /// <summary>Creates the body of a raider who just died.</summary>
    /// <param name="diedAt">The raid's world time of the death, in seconds.</param>
    /// <param name="items">The items the raider dropped.</param>
    /// <param name="lifetimeSeconds">Seconds the body stays in the raid; 0 keeps it until the raid ends.</param>
    public PlayerBody(double diedAt, IReadOnlyList<ContainerItem> items, double lifetimeSeconds)
    {
        ArgumentNullException.ThrowIfNull(items);
        _diedAt = diedAt;
        _lifetimeSeconds = lifetimeSeconds;
        // An empty body still has one empty slot to open.
        Items = items.Count == 0 ? Array.AsReadOnly(new ContainerItem?[1]) : Array.AsReadOnly<ContainerItem?>([.. items]);
    }

    // The raid's world time of the death, in seconds.
    private readonly double _diedAt;

    // Seconds the body stays in the raid; 0 keeps it until the raid ends.
    private readonly double _lifetimeSeconds;

    // How many of the slots, from the first, the looting player has open.
    private int _opened;

    /// <summary>The body's slots: the dropped items first, then whatever the looters left.</summary>
    public IReadOnlyList<ContainerItem?> Items { get; private set; }

    /// <summary>The looting player's user id, while someone has the body open.</summary>
    public long? Looter { get; private set; }

    /// <summary>The sound of a body nobody has open.</summary>
    public static (ItemContainerSoundState State, double Volume) Silent { get; } = (ItemContainerSoundState.None, 1);

    /// <summary>The sound the body's search plays and how loud the looting player searches; <see cref="Silent"/> while nobody has it open.</summary>
    public (ItemContainerSoundState State, double Volume) Sound { get; private set; } = Silent;

    /// <summary>The raid's world time the body was first opened, once it has been.</summary>
    public double? OpenedAt { get; private set; }

    /// <summary>Whether the body is still in the raid at a time.</summary>
    /// <param name="worldSeconds">The raid's world time, in seconds.</param>
    /// <returns>False once its lifetime is over.</returns>
    public bool Present(double worldSeconds) => _lifetimeSeconds <= 0 || worldSeconds < _diedAt + _lifetimeSeconds;

    /// <summary>A player opens the body's loot; nobody else may open it until they close it.</summary>
    /// <param name="looter">The player's user id.</param>
    /// <param name="worldSeconds">The raid's world time, in seconds.</param>
    /// <param name="slots">How many of the slots the player opens, from the first; the others stay as they are.</param>
    /// <returns>False when the body is gone or another player has it open.</returns>
    public bool TryOpen(long looter, double worldSeconds, int slots)
    {
        if (!Present(worldSeconds) || (Looter is { } other && other != looter))
        {
            return false;
        }

        Looter = looter;
        _opened = slots;
        OpenedAt ??= worldSeconds;
        return true;
    }

    /// <summary>The looting player's search sounds different from now on.</summary>
    /// <param name="looter">The player's user id; nothing happens for one who does not have the body open.</param>
    /// <param name="sound">The sound.</param>
    /// <param name="volume">How loud the player searches.</param>
    public void PlaySearch(long looter, ItemContainerSoundState sound, double volume)
    {
        if (Looter == looter)
        {
            Sound = (sound, volume);
        }
    }

    /// <summary>The looting player closes the body: it keeps what they left inside, without the mod containers items had in their set.</summary>
    /// <param name="looter">The player's user id.</param>
    /// <param name="items">The slots the player had open, as they left them.</param>
    public void Close(long looter, IReadOnlyList<ContainerItem?> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (Looter != looter)
        {
            return;
        }

        IEnumerable<ContainerItem?> left = items.Select(item => item is null ? null : item with { ModContainerId = null });
        // Items there was no room for move up into the slots the player emptied.
        Items = _opened < Items.Count ? Array.AsReadOnly([.. left.Where(item => item is not null), .. Items.Skip(_opened)]) : Array.AsReadOnly([.. left]);
        Looter = null;
        Sound = Silent;
    }

    /// <summary>Frees the body when this player still has it open; it keeps what it held when they opened it.</summary>
    /// <param name="looter">The player's user id.</param>
    public void Release(long looter)
    {
        if (Looter != looter)
        {
            return;
        }

        Looter = null;
        Sound = Silent;
    }
}
