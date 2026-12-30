using System.Collections.Immutable;
using Ares.Raid.World.Loot;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>A raider at a locker.</summary>
/// <param name="Player">User id of the raider.</param>
/// <param name="StartsAt">Server world time their hold starts.</param>
/// <param name="EndsAt">Server world time their breach is through, or null when they search the locker.</param>
/// <param name="Volume">How loud they search.</param>
public readonly record struct LockerHold(long Player, double StartsAt, double? EndsAt, double Volume = 1);

/// <summary>A locker as all clients see it.</summary>
/// <param name="Loot">Whether it is open.</param>
/// <param name="ChangedAt">Server world time that changed.</param>
/// <param name="KeptSeconds">Seconds of the breach done before.</param>
/// <param name="Hold">Who is at it, or null.</param>
/// <param name="OpenedAt">Server world time someone looked inside first, or null before.</param>
/// <param name="Sound">The sound its container makes.</param>
public readonly record struct HarvesterLockerState(
    LootActivityState Loot,
    double ChangedAt = 0,
    double KeptSeconds = 0,
    LockerHold? Hold = null,
    double? OpenedAt = null,
    ItemContainerSoundState Sound = ItemContainerSoundState.None)
{
    /// <summary>Whether its hatch is breached.</summary>
    public bool Breached => Loot >= LootActivityState.Unlocked;

    /// <summary>State of the interaction that breaches it.</summary>
    public CurrentInteractionState Breach => Breached ? CurrentInteractionState.SuccessDisabled
        : Hold is null ? CurrentInteractionState.Idle
        : CurrentInteractionState.Ongoing;

    /// <summary>What a player sees of the search.</summary>
    /// <param name="itemContainer">Id of the locker among their containers while they have it open, else null.</param>
    /// <returns>The view.</returns>
    public LootView Search(int? itemContainer)
    {
        double volume = Hold?.Volume ?? 1;
        return itemContainer is not null ? new LootView(CurrentInteractionState.Ongoing, null, OpenedAt, itemContainer, Sound, volume)
            : !Breached ? new LootView(CurrentInteractionState.Disabled, null, null, null)
            : new LootView(Hold is not null ? CurrentInteractionState.Ongoing : OpenedAt is null ? CurrentInteractionState.Idle : CurrentInteractionState.SuccessIdle,
                Hold?.StartsAt, OpenedAt, null, Sound, volume);
    }
}

/// <summary>
/// The lockers in the Harvester of one raid, shared by its connections. A raider breaches a locker's hatch; a breach that was
/// cut short goes on from there. After that anyone can search it, one at a time, and what they leave inside stays.
/// </summary>
public sealed class HarvesterLockerStates
{
    // Keeps what is drawn here apart from the raid's other draws.
    private const int Salt = 0x4C6F636B;

    private readonly ImmutableArray<HarvesterLocker> _lockers;
    private readonly bool[] _present;
    private readonly HarvesterLockerState[] _states;
    private readonly IReadOnlyList<ContainerItem?>[] _items;

    private HarvesterLockerStates(ImmutableArray<HarvesterLocker> lockers, bool[] present, IReadOnlyList<ContainerItem?>[] items)
    {
        _lockers = lockers;
        _present = present;
        _items = items;
        _states = [.. lockers.Select(_ => new HarvesterLockerState(LootActivityState.Idle))];
    }

    /// <summary>The lockers of a raid.</summary>
    /// <param name="harvesters">The map's Harvesters.</param>
    /// <param name="activeDataLayers">Names of the raid's active data layers.</param>
    /// <param name="seed">The raid's seed.</param>
    /// <param name="fill">Draws what is in a locker at a place.</param>
    /// <returns>The lockers, or null in a raid without a Harvester.</returns>
    public static HarvesterLockerStates? Of(ImmutableArray<Harvester> harvesters, IReadOnlyCollection<string> activeDataLayers, int seed,
        Func<HarvesterLocker, Vector3D, Random, IReadOnlyList<ContainerItem?>> fill)
    {
        ArgumentNullException.ThrowIfNull(activeDataLayers);
        ArgumentNullException.ThrowIfNull(fill);
        bool[] present = [.. harvesters.SelectMany(harvester => harvester.Lockers.Select(_ => harvester.DataLayer is not { } layer || activeDataLayers.Contains(layer)))];
        if (!present.Contains(true))
        {
            return null;
        }

        Random random = new(seed ^ Salt);
        ImmutableArray<HarvesterLocker> lockers = [.. harvesters.SelectMany(harvester => harvester.Lockers)];
        return new HarvesterLockerStates(lockers, present, [.. lockers.Select((locker, index) => present[index] ? fill(locker, locker.SearchLocation, random) : [])]);
    }

    /// <summary>Number of lockers the map has.</summary>
    public int Count => _states.Length;

    /// <summary>A locker's state.</summary>
    /// <param name="locker">Locker index.</param>
    /// <returns>The state.</returns>
    public HarvesterLockerState Get(int locker) => _states[locker];

    /// <summary>What the map says about a locker.</summary>
    /// <param name="locker">Locker index.</param>
    /// <returns>The locker.</returns>
    public HarvesterLocker Design(int locker) => _lockers[locker];

    /// <summary>Whether a locker is in this raid: the map always has its Harvester, or that one's data layer is active.</summary>
    /// <param name="locker">Locker index.</param>
    /// <returns>True when it is.</returns>
    public bool Present(int locker) => _present[locker];

    /// <summary>What is in a locker.</summary>
    /// <param name="locker">Locker index.</param>
    /// <returns>Its slots.</returns>
    public IReadOnlyList<ContainerItem?> Items(int locker) => _items[locker];

    /// <summary>A raider starts to breach a closed locker nobody else is at.</summary>
    /// <param name="locker">Locker index.</param>
    /// <param name="player">User id of the raider.</param>
    /// <param name="holdStartsAt">Server world time their hold starts.</param>
    /// <param name="holdSeconds">Seconds the whole breach takes them; what was done before counts.</param>
    /// <returns>False when they can't.</returns>
    public bool TryBreach(int locker, long player, double holdStartsAt, double holdSeconds)
    {
        if (!double.IsFinite(holdStartsAt) || !double.IsFinite(holdSeconds) || holdSeconds < 0)
        {
            return false;
        }

        HarvesterLockerState state = _states[locker];
        if (!Present(locker) || state.Breached || state.Hold is not null)
        {
            return false;
        }

        double left = Math.Max(0, holdSeconds - state.KeptSeconds);
        _states[locker] = state with { Loot = LootActivityState.Unlocking, ChangedAt = holdStartsAt, Hold = new LockerHold(player, holdStartsAt, holdStartsAt + left) };
        return true;
    }

    /// <summary>A raider starts to search a breached locker nobody else is at.</summary>
    /// <param name="locker">Locker index.</param>
    /// <param name="player">User id of the raider.</param>
    /// <param name="holdStartsAt">Server world time their hold starts.</param>
    /// <param name="volume">How loud they search.</param>
    /// <returns>False when they can't.</returns>
    public bool TrySearch(int locker, long player, double holdStartsAt, double volume)
    {
        if (!double.IsFinite(holdStartsAt) || !double.IsFinite(volume))
        {
            return false;
        }

        HarvesterLockerState state = _states[locker];
        if (!Present(locker) || !state.Breached || state.Hold is not null)
        {
            return false;
        }

        _states[locker] = state with { Hold = new LockerHold(player, holdStartsAt, null, volume) };
        return true;
    }

    /// <summary>The raider who searches a locker looks inside.</summary>
    /// <param name="locker">Locker index.</param>
    /// <param name="world">Server world time.</param>
    public void Open(int locker, double world)
    {
        if (!double.IsFinite(world))
        {
            return;
        }

        HarvesterLockerState state = _states[locker];
        if (state is { Breached: true, OpenedAt: null })
        {
            _states[locker] = state with { Loot = LootActivityState.LootOpened, ChangedAt = world, OpenedAt = world };
        }
    }

    /// <summary>Keeps what a raider left in a locker.</summary>
    /// <param name="locker">Locker index.</param>
    /// <param name="items">Its slots.</param>
    public void Store(int locker, IReadOnlyList<ContainerItem?> items) => _items[locker] = items;

    /// <summary>Sets the sound a locker makes while someone is at it.</summary>
    /// <param name="locker">Locker index.</param>
    /// <param name="sound">The sound.</param>
    public void SetSound(int locker, ItemContainerSoundState sound)
    {
        if (_states[locker].Hold is not null)
        {
            _states[locker] = _states[locker] with { Sound = sound };
        }
    }

    /// <summary>A raider lets go of a locker. A breach that was not through can go on from there.</summary>
    /// <param name="locker">Locker index.</param>
    /// <param name="player">User id of the raider.</param>
    /// <param name="world">Server world time.</param>
    public void Release(int locker, long player, double world)
    {
        if (!double.IsFinite(world))
        {
            return;
        }

        HarvesterLockerState state = _states[locker];
        if (state.Hold is not { } hold || hold.Player != player)
        {
            return;
        }

        state = state with { Hold = null, Sound = ItemContainerSoundState.None };
        _states[locker] = hold.EndsAt is null
            ? state
            : state with
            {
                Loot = LootActivityState.Idle,
                ChangedAt = world,
                KeptSeconds = _lockers[locker].KeepsProgress ? state.KeptSeconds + Math.Max(0, world - hold.StartsAt) : 0,
            };
    }

    /// <summary>A raider lets go of every locker they are at.</summary>
    /// <param name="player">User id of the raider.</param>
    /// <param name="world">Server world time.</param>
    public void ReleaseAll(long player, double world)
    {
        for (int locker = 0; locker < _states.Length; locker++)
        {
            Release(locker, player, world);
        }
    }

    /// <summary>Opens the lockers whose breach is through.</summary>
    /// <param name="world">Server world time.</param>
    public void Advance(double world)
    {
        if (!double.IsFinite(world))
        {
            return;
        }

        for (int locker = 0; locker < _states.Length; locker++)
        {
            if (_states[locker] is { Hold.EndsAt: { } end } state && world >= end)
            {
                _states[locker] = state with { Loot = LootActivityState.Unlocked, ChangedAt = world, KeptSeconds = 0, Hold = null };
            }
        }
    }
}
