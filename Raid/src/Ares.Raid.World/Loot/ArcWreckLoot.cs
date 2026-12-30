using Ares.Common.Game.Loot;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Loot;

/// <summary>A part of a wreck that is searched on its own.</summary>
/// <param name="Arc">Index of the ARC.</param>
/// <param name="Index">Which of its searched parts: 0 for the first, the only one most ARCs have.</param>
public readonly record struct WreckPart(int Arc, int Index);

/// <summary>What clients see of the search interaction of a wreck's part.</summary>
/// <param name="State">Its state: usable, in use, or done with.</param>
/// <param name="OpenedAt">Server time the wreck was opened by the player who has it open now, or null.</param>
/// <param name="FirstOpenedAt">Server time anyone first opened it, or null.</param>
/// <param name="Searched">Whether its first search got past its delay, so that the next one has none.</param>
public readonly record struct ArcWreckView(CurrentInteractionState State, double? OpenedAt, double? FirstOpenedAt, bool Searched)
{
    /// <summary>A part nobody searched yet.</summary>
    public static ArcWreckView Untouched { get; } = new(CurrentInteractionState.Idle, null, null, false);
}

/// <summary>
/// The loot of a raid's destroyed ARCs, shared by its players: each searched part of a wreck holds what was drawn for its ARC
/// (<see cref="ArcLootSettings"/>) and keeps what the players who searched it left inside. One player at a time holds a
/// part, from the press until they close it. A part left empty cannot be searched again, and a wreck whose parts all are
/// goes a little later; any other stays for the raid. A part that comes off a large ARC can be searched while that lives on.
/// </summary>
/// <param name="settings">What wrecks hold and how they are searched.</param>
/// <param name="seed">The raid's seed.</param>
public sealed class ArcWreckLoot(ArcLootSettings settings, int seed)
{
    // Ids of the wrecks' containers: above any id a player's own containers get, each wreck with one for every part.
    private const int FirstContainerId = 1000;
    private const int ContainerIdsPerArc = 256;

    // Turns the raid's seed into the seed of the wrecks' contents, so they draw apart from the other loot.
    private const int ContentSeedSalt = 0x57524543;

    private readonly Dictionary<int, Wreck> _wrecks = [];
    private readonly Dictionary<WreckPart, Part> _parts = [];
    private readonly SortedDictionary<int, double> _removals = [];

    /// <summary>What wrecks hold and how they are searched.</summary>
    public ArcLootSettings Settings { get; } = settings ?? throw new ArgumentNullException(nameof(settings));

    /// <summary>The id a player who opens a wreck sees its container under, the same for every player.</summary>
    /// <param name="arc">Index of the ARC.</param>
    /// <param name="partId">The searched part.</param>
    /// <returns>The id.</returns>
    public static int ContainerId(int arc, int partId)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(arc);
        ArgumentOutOfRangeException.ThrowIfNegative(partId);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(partId, ContainerIdsPerArc);
        return FirstContainerId + (arc * ContainerIdsPerArc) + partId;
    }

    /// <summary>A part came off an ARC that lives on: it is there to be searched, and stays the same part once the ARC dies.</summary>
    /// <param name="part">The part.</param>
    /// <param name="enemyType">The ARC's enemy type.</param>
    public void CameOff(WreckPart part, string enemyType)
    {
        if (!_wrecks.TryGetValue(part.Arc, out Wreck? wreck))
        {
            _wrecks.Add(part.Arc, wreck = new Wreck(enemyType));
        }

        wreck.Full += _parts.TryAdd(part, new Part()) ? 1 : 0;
    }

    /// <summary>An ARC died: its wreck is there to be searched, with the parts that came off it before as they are.</summary>
    /// <param name="arc">Index of the ARC.</param>
    /// <param name="enemyType">Its enemy type.</param>
    /// <param name="at">Raid clock.</param>
    /// <param name="parts">How many of its parts are searched.</param>
    public void Died(int arc, string enemyType, double at, int parts = 1)
    {
        for (int index = 0; index < parts; index++)
        {
            CameOff(new WreckPart(arc, index), enemyType);
        }

        Wreck wreck = _wrecks[arc];
        if (wreck.DiedAt is not null)
        {
            return;
        }

        wreck.DiedAt = at;
        if (wreck.Full == 0)
        {
            _removals[arc] = RemovedAt(at, at);
        }
    }

    /// <summary>Whether anything of an ARC is or was there to be searched.</summary>
    /// <param name="arc">Index of the ARC.</param>
    /// <returns>True once it died or a part came off it.</returns>
    public bool Holds(int arc) => _wrecks.ContainsKey(arc);

    /// <summary>Whether a part of an ARC is or was there to be searched.</summary>
    /// <param name="part">The part.</param>
    /// <returns>True once its ARC died or it came off.</returns>
    public bool Holds(WreckPart part) => _parts.ContainsKey(part);

    /// <summary>What a wreck's part holds now; its loot is drawn the first time.</summary>
    /// <param name="part">The part.</param>
    /// <returns>Its slots.</returns>
    public IReadOnlyList<ContainerItem?> Items(WreckPart part)
    {
        Part searched = _parts[part];
        return searched.Items ??= Array.AsReadOnly<ContainerItem?>([.. Settings.Of(_wrecks[part.Arc].EnemyType, part.Index).Roll(new Random(HashCode(part)))
            .Select(stack => new ContainerItem(checked((ushort)stack.Item.UsableIndex), Guid.NewGuid(), stack.Amount, 1) { Source = ItemSource.PickupEnemy })]);
    }

    /// <summary>Whether all of a wreck was left empty.</summary>
    /// <param name="arc">Index of the ARC.</param>
    /// <returns>True once the last item of its last part is gone and that is closed.</returns>
    public bool Emptied(int arc) => _wrecks.TryGetValue(arc, out Wreck? wreck) && wreck is { Full: 0, DiedAt: not null };

    /// <summary>Whether a part was left empty.</summary>
    /// <param name="part">The part.</param>
    /// <returns>True once its last item is gone and it is closed.</returns>
    public bool Emptied(WreckPart part) => _parts.TryGetValue(part, out Part? searched) && searched.Emptied;

    /// <summary>Whether a part that came off an ARC was left empty while that lived.</summary>
    /// <param name="part">The part.</param>
    /// <returns>True when it was gone before the ARC's death, or the ARC still lives.</returns>
    public bool EmptiedBeforeDeath(WreckPart part) => _parts.TryGetValue(part, out Part? searched) && searched.EmptiedBeforeDeath;

    /// <summary>How many of an ARC's parts that can be searched still hold something.</summary>
    /// <param name="arc">Index of the ARC.</param>
    /// <returns>The number; 0 for one that lost nothing.</returns>
    public int Full(int arc) => _wrecks.TryGetValue(arc, out Wreck? wreck) ? wreck.Full : 0;

    /// <summary>How often anything about the searches of a wreck changed: as long as it is the same number, so are they.</summary>
    /// <param name="arc">Index of the ARC.</param>
    /// <returns>The number; 0 for one that is no wreck.</returns>
    public int Changes(int arc) => _wrecks.TryGetValue(arc, out Wreck? wreck) ? wreck.Changes : 0;

    /// <summary>Who holds a wreck's part: searches it or has it open.</summary>
    /// <param name="part">The part.</param>
    /// <returns>The player's user id, or null.</returns>
    public long? HolderOf(WreckPart part) => _parts.TryGetValue(part, out Part? searched) ? searched.Holder : null;

    /// <summary>What clients see of the search interaction of a wreck's part now.</summary>
    /// <param name="part">The part.</param>
    /// <returns>The view.</returns>
    public ArcWreckView ViewOf(WreckPart part) => _parts.TryGetValue(part, out Part? searched)
        ? new ArcWreckView(
            searched.Holder is not null ? CurrentInteractionState.Ongoing
                : searched.Emptied ? CurrentInteractionState.SuccessDisabled
                : searched.FirstOpenedAt is not null ? CurrentInteractionState.SuccessIdle
                : CurrentInteractionState.Idle,
            searched.OpenedAt, searched.FirstOpenedAt, searched.Searched)
        : ArcWreckView.Untouched;

    /// <summary>Every sound the search of a wreck's part made so far, oldest first; the last one plays now.</summary>
    /// <param name="part">The part.</param>
    /// <returns>The sounds, each with its volume.</returns>
    public IReadOnlyList<(ItemContainerSoundState State, double Volume)> Sounds(WreckPart part) => _parts.TryGetValue(part, out Part? searched) ? searched.Sounds : [];

    /// <summary>A player starts to search a wreck's part; nobody else may until they are done.</summary>
    /// <param name="part">The part.</param>
    /// <param name="player">The player's user id.</param>
    /// <param name="volume">How loud the player searches (<see cref="Players.LootRevealModifiers.Volume"/>).</param>
    /// <returns>False when another player holds it or it is empty.</returns>
    public bool TryHold(WreckPart part, long player, double volume = 1)
    {
        if (!Settings.Enabled || !_parts.TryGetValue(part, out Part? searched) || searched.Emptied || (searched.Holder is { } holder && holder != player))
        {
            return false;
        }

        (searched.Holder, searched.Volume) = (player, volume);
        _wrecks[part.Arc].Changes++;
        return true;
    }

    /// <summary>The holder of a wreck's part opens it.</summary>
    /// <param name="part">The part.</param>
    /// <param name="at">Server time.</param>
    public void Open(WreckPart part, double at)
    {
        Part searched = _parts[part];
        searched.OpenedAt = at;
        _wrecks[part.Arc].Changes++;
        searched.FirstOpenedAt ??= at;
        SetSound(part, ItemContainerSoundState.Opening);
        SetSound(part, ItemContainerSoundState.Opened);
    }

    /// <summary>Sets the sound of the search of a wreck's part; items being revealed end the delay of its first search.</summary>
    /// <param name="part">The part.</param>
    /// <param name="sound">The sound.</param>
    public void SetSound(WreckPart part, ItemContainerSoundState sound)
    {
        Part searched = _parts[part];
        searched.Searched |= sound == ItemContainerSoundState.OpenedSearching;
        if ((searched.Sounds.Count == 0 ? ItemContainerSoundState.None : searched.Sounds[^1].State) == sound)
        {
            return;
        }

        searched.Sounds.Add((sound, searched.Volume));
        _wrecks[part.Arc].Changes++;
    }

    /// <summary>The holder is done with a part they did not open, or keeps nothing of it: anyone may search it.</summary>
    /// <param name="part">The part.</param>
    /// <param name="player">The player's user id.</param>
    public void Release(WreckPart part, long player)
    {
        if (!_parts.TryGetValue(part, out Part? searched) || searched.Holder != player)
        {
            return;
        }

        searched.Holder = null;
        searched.OpenedAt = null;
        _wrecks[part.Arc].Changes++;
        SetSound(part, ItemContainerSoundState.None);
    }

    /// <summary>Frees every part a player still holds.</summary>
    /// <param name="player">The player's user id.</param>
    public void ReleaseAll(long player)
    {
        foreach (WreckPart part in _parts.Where(entry => entry.Value.Holder == player).Select(entry => entry.Key).ToArray())
        {
            Release(part, player);
        }
    }

    /// <summary>The holder closes a part, which keeps what they left inside; a wreck whose last part is left empty goes at its next check.</summary>
    /// <param name="part">The part.</param>
    /// <param name="player">The player's user id.</param>
    /// <param name="items">Its slots as they left them.</param>
    /// <param name="now">Raid clock.</param>
    public void Close(WreckPart part, long player, IReadOnlyList<ContainerItem?> items, double now)
    {
        ArgumentNullException.ThrowIfNull(items);
        Part searched = _parts[part];

        // The items had their mod containers in that player's set.
        searched.Items = Array.AsReadOnly([.. items.Select(item => item is null ? null : item with { ModContainerId = null })]);
        searched.Searched = true;
        if (searched.Items.All(item => item is null))
        {
            searched.Emptied = true;
            Wreck wreck = _wrecks[part.Arc];
            wreck.Full--;
            searched.EmptiedBeforeDeath = wreck.DiedAt is null;
            if (wreck is { Full: 0, DiedAt: { } diedAt })
            {
                _removals[part.Arc] = RemovedAt(diedAt, now);
            }
        }

        Release(part, player);
    }

    /// <summary>Takes the emptied wrecks that are due to go.</summary>
    /// <param name="now">Raid clock.</param>
    /// <returns>Indices of their ARCs.</returns>
    public IReadOnlyList<int> TakeRemovals(double now)
    {
        if (_removals.Count == 0)
        {
            return [];
        }

        int[] due = [.. _removals.Where(entry => now >= entry.Value).Select(entry => entry.Key)];
        foreach (int arc in due)
        {
            _removals.Remove(arc);
        }

        return due;
    }

    // When a wreck that is empty now goes.
    private double RemovedAt(double diedAt, double now) => diedAt + (Math.Max(1, Math.Ceiling((now - diedAt) / Settings.RemoveEmptiedSeconds)) * Settings.RemoveEmptiedSeconds);

    // The first part draws as the whole wreck of an ARC with only one.
    private int HashCode(WreckPart part) => unchecked(((seed ^ ContentSeedSalt) * 397) ^ part.Arc ^ (part.Index * 7919));

    // An ARC that died, or lost a part that is searched.
    private sealed class Wreck(string enemyType)
    {
        public string EnemyType { get; } = enemyType;

        // Null while it lives.
        public double? DiedAt { get; set; }

        // How many of its parts that can be searched were not left empty.
        public int Full { get; set; }

        public int Changes { get; set; }
    }

    private sealed class Part
    {
        public IReadOnlyList<ContainerItem?>? Items { get; set; }

        public long? Holder { get; set; }

        public double? OpenedAt { get; set; }

        public double? FirstOpenedAt { get; set; }

        public bool Searched { get; set; }

        public bool Emptied { get; set; }

        public bool EmptiedBeforeDeath { get; set; }

        // How loud its latest holder searches.
        public double Volume { get; set; } = 1;

        public List<(ItemContainerSoundState State, double Volume)> Sounds { get; } = [];
    }
}
