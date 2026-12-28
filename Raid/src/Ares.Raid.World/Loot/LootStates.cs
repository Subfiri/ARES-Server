using System.Globalization;
using Ares.Raid.World.Inventory;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;

namespace Ares.Raid.World.Loot;

/// <summary>
/// What each loot container of a raid holds, shared by its players: a container starts with the contents drawn at its
/// creation and keeps what the players who opened it left inside, and the time it was first opened. One player at a
/// time holds a container, from the press of a search until they close it; its sound is what everyone near it hears.
/// A container whose class says so (<see cref="LootContainerClass.ResetSeconds"/>) gets new contents
/// some time after a player emptied it, and then shows as never opened.
/// </summary>
/// <param name="catalog">The raid's containers.</param>
/// <param name="raidItems">The raid's item rules: the item names and the placeholder rubber duck.</param>
public sealed class LootStates(LootCatalog catalog, RaidItems raidItems)
{
    // Turns the raid's seed into the seed of the reveal rolls, so they draw apart from the spawn and content rolls.
    private const int RevealSeedSalt = 0x53454152;

    private readonly Dictionary<int, IReadOnlyList<ContainerItem?>> _items = [];
    private readonly Dictionary<int, double> _openedAt = [];
    private readonly HashSet<int> _opened = [];
    private readonly List<int> _openings = [];
    private readonly List<string> _events = [];
    private readonly Dictionary<int, LootHold> _holds = [];
    private readonly List<int> _changes = [];

    // Emptied containers that fill again, with the server time they do; unknown until the next advance.
    private readonly Dictionary<int, double?> _refills = [];
    private readonly Random _reveals = new(catalog.Seed ^ RevealSeedSalt);

    /// <summary>The containers in the order they were first opened, one that was filled again once more: every player's view of them changed then.</summary>
    public IReadOnlyList<int> Openings => _openings;

    /// <summary>
    /// Containers in the order their holder, their sound or anything else changed (one entry per change): every player's view of them changed then.
    /// </summary>
    public IReadOnlyList<int> Changes => _changes;

    /// <summary>One line per first opening, oldest first: the container, its tag, pool and what it held.</summary>
    public IReadOnlyList<string> Events => _events;

    /// <summary>
    /// A container's slots, filled from what it drew until players change them (<see cref="LootSlots.Of"/>).
    /// </summary>
    /// <param name="index">Container index.</param>
    /// <returns>Its slots.</returns>
    public IReadOnlyList<ContainerItem?> Items(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, catalog.Containers.Count);
        if (_items.TryGetValue(index, out IReadOnlyList<ContainerItem?>? items))
        {
            return items;
        }

        LootContainer container = catalog.Containers[index];
        return _items[index] = LootSlots.Of(container.Contents.Stacks, container.Class.SlotCount, raidItems);
    }

    /// <summary>Describes a container and what it holds now: class, tag, loot value, pool and items.</summary>
    /// <param name="index">Container index.</param>
    /// <returns>One line.</returns>
    public string Describe(int index)
    {
        LootContainer container = catalog.Containers[index];
        string held = string.Join(", ", Items(index).OfType<ContainerItem>()
            .Select(item => string.Create(CultureInfo.InvariantCulture, $"{item.Amount}x {Name(item.AssetIndex)}")));
        string pool = (container.Contents.Pool ?? "none") + (container.Contents.Stacks.Count == 0 ? " (placeholder duck)" : "");
        return $"#{index} {container.ClassName} id {container.Id ?? "-"} tag {container.Tag ?? "-"} value {container.LootValue} pool {pool}: {(held.Length == 0 ? "empty" : held)}";
    }

    // The technical name of a carried item, or its usable index.
    private string Name(ushort index) => raidItems.Carried.TryGetValue(index, out ItemDefinition? item) ? item.TechnicalName : $"item {index}";

    /// <summary>Keeps what a player left in a container, without the mod containers items had in that player's set.</summary>
    /// <param name="index">Container index.</param>
    /// <param name="items">Its slots.</param>
    public void Store(int index, IReadOnlyList<ContainerItem?> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        _ = Items(index);
        _items[index] = Array.AsReadOnly([.. items.Select(item => item is null ? null : item with { ModContainerId = null })]);
        if (items.Any(item => item is not null))
        {
            _refills.Remove(index);
        }
        else if (catalog.Containers[index].Class.ResetSeconds is not null)
        {
            _refills.TryAdd(index, null);
        }
    }

    /// <summary>Fills the emptied containers whose time has come; one that a player searches waits until they let go of it.</summary>
    /// <param name="world">Server time, in seconds.</param>
    public void Advance(double world)
    {
        if (_refills.Count == 0)
        {
            return;
        }

        foreach ((int index, double? due) in _refills.ToArray())
        {
            LootContainer container = catalog.Containers[index];
            if (due is not { } at)
            {
                _refills[index] = world + container.Class.ResetSeconds;
            }
            else if (world >= at && !_holds.ContainsKey(index))
            {
                _refills.Remove(index);
                _items[index] = LootSlots.Of(catalog.Draw(container).Stacks, container.Class.SlotCount, raidItems);
                _openedAt.Remove(index);
                RecordChange(index);
            }
        }
    }

    /// <summary>When a container was first opened, if it has been.</summary>
    /// <param name="index">Container index.</param>
    /// <returns>Server time, or null.</returns>
    public double? OpenedAt(int index) => _openedAt.TryGetValue(index, out double at) ? at : null;

    /// <summary>
    /// Whether a container without a loot screen (<see cref="LootAcquisitionMethod.AutoFill"/>, <see cref="LootAcquisitionMethod.Dispenser"/>)
    /// has given everything, so that nobody can use it any more.
    /// </summary>
    /// <param name="index">Container index.</param>
    /// <returns>True once it is spent.</returns>
    public bool IsSpent(int index) =>
        _openedAt.ContainsKey(index) && catalog.Containers[index].Class.Acquisition != LootAcquisitionMethod.LootUi && Items(index).All(item => item is null);

    /// <summary>Whether a container is gone: it was collected, and its class disappears then (<see cref="LootContainerClass.HiddenOnceCollected"/>).</summary>
    /// <param name="index">Container index.</param>
    /// <returns>True once nobody sees it any more.</returns>
    public bool IsHidden(int index) => catalog.Containers[index].Class.HiddenOnceCollected && IsSpent(index);

    /// <summary>Whether anyone ever opened a container, also when it was filled again since.</summary>
    /// <param name="index">Container index.</param>
    /// <returns>True from its first opening on.</returns>
    public bool WasOpened(int index) => _opened.Contains(index);

    /// <summary>Marks a container opened; opening it again keeps the first time.</summary>
    /// <param name="index">Container index.</param>
    /// <param name="at">Server time.</param>
    public void Open(int index, double at)
    {
        if (!_openedAt.TryAdd(index, at))
        {
            return;
        }

        _opened.Add(index);
        _openings.Add(index);
        _events.Add($"open {Describe(index)}");
    }

    /// <summary>Who holds a container now, if anyone.</summary>
    /// <param name="index">Container index.</param>
    /// <returns>The hold, or null.</returns>
    public LootHold? HoldOf(int index) => _holds.TryGetValue(index, out LootHold hold) ? hold : null;

    /// <summary>A player starts a search of a container, silent until its hold starts; nobody else may hold it meanwhile.</summary>
    /// <param name="index">Container index.</param>
    /// <param name="player">The player's user id.</param>
    /// <param name="holdStartsAt">Server time the search hold starts.</param>
    /// <param name="volume">How loud the player searches (<see cref="Players.LootRevealModifiers.Volume"/>).</param>
    /// <returns>False when another player holds the container.</returns>
    public bool TryHold(int index, long player, double holdStartsAt, double volume = 1)
    {
        if (_holds.TryGetValue(index, out LootHold hold) && hold.Player != player)
        {
            return false;
        }

        _holds[index] = new LootHold(player, holdStartsAt, ItemContainerSoundState.None, volume);
        RecordChange(index);
        return true;
    }

    /// <summary>Sets the sound of a held container.</summary>
    /// <param name="index">Container index.</param>
    /// <param name="sound">The sound everyone near it hears.</param>
    public void SetSound(int index, ItemContainerSoundState sound)
    {
        if (!_holds.TryGetValue(index, out LootHold hold) || hold.Sound == sound)
        {
            return;
        }

        _holds[index] = hold with { Sound = sound };
        RecordChange(index);
    }

    /// <summary>The player's search or open container ends: the container falls silent and anyone may search it.</summary>
    /// <param name="index">Container index.</param>
    /// <param name="player">The player's user id.</param>
    public void Release(int index, long player)
    {
        if (!_holds.TryGetValue(index, out LootHold hold) || hold.Player != player)
        {
            return;
        }

        _holds.Remove(index);
        RecordChange(index);
    }

    /// <summary>Frees every container a player still holds.</summary>
    /// <param name="player">The player's user id.</param>
    public void ReleaseAll(long player)
    {
        foreach (int index in _holds.Where(entry => entry.Value.Player == player).Select(entry => entry.Key).ToArray())
        {
            Release(index, player);
        }
    }

    /// <summary>Something else about a container changed that every player's view of it shows, such as that it was dug up.</summary>
    /// <param name="index">Container index.</param>
    public void Changed(int index) => RecordChange(index);

    // Records a container change without duplicating consecutive entries for the same container.
    private void RecordChange(int index)
    {
        if (_changes.Count == 0 || _changes[^1] != index)
        {
            _changes.Add(index);
        }
    }

    /// <summary>Whether one reveal of a search shows two items at once.</summary>
    /// <param name="chance">The searching player's chance of a double reveal.</param>
    /// <returns>True when it does.</returns>
    public bool RollsDoubleReveal(double chance) => chance > 0 && _reveals.NextDouble() < chance;
}

/// <summary>The player holding a loot container: searching it, then with it open.</summary>
/// <param name="Player">The player's user id.</param>
/// <param name="HoldStartsAt">Server time the search hold starts.</param>
/// <param name="Sound">The container's sound.</param>
/// <param name="Volume">The volume of its sounds.</param>
public readonly record struct LootHold(long Player, double HoldStartsAt, ItemContainerSoundState Sound, double Volume);
