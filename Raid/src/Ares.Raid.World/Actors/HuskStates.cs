using System.Collections.Immutable;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>A container of a wreck as all clients see it.</summary>
/// <param name="Shared">Who is at it, and whether it is open.</param>
/// <param name="KeptSeconds">Seconds of its hold done before.</param>
public readonly record struct HuskContainerState(SharedContainerState Shared, double KeptSeconds);

/// <summary>A wreck as all clients see it.</summary>
/// <param name="Loot">Whether it is open.</param>
/// <param name="ChangedAt">Server world time that changed.</param>
/// <param name="Breaches">Whether its hatch has to be breached before anyone can search it.</param>
/// <param name="KeptSeconds">Seconds of the breach done before.</param>
/// <param name="Hold">Who breaches it, or null.</param>
/// <param name="Containers">What can be searched on it.</param>
public sealed record HuskState(LootActivityState Loot, double ChangedAt, bool Breaches, double KeptSeconds, LockerHold? Hold, ImmutableArray<HuskContainerState> Containers)
{
    /// <summary>Whether nobody can breach it now, such as an ARC Probe that is still on its way down.</summary>
    public bool Locked { get; init; }

    /// <summary>Whether raiders can search it.</summary>
    public bool Searchable => !Breaches || Loot >= LootActivityState.Unlocked;

    /// <summary>State of the interaction that breaches it. A wreck without a hatch to breach has it too, switched off.</summary>
    public CurrentInteractionState Breach => !Breaches || Locked ? CurrentInteractionState.Disabled
        : Searchable ? CurrentInteractionState.SuccessDisabled
        : Hold is null ? CurrentInteractionState.Idle
        : CurrentInteractionState.Ongoing;

    /// <summary>Whether two states show the same. Containers count by what they are, or a search that came to nothing would look like a change.</summary>
    /// <param name="other">The other state.</param>
    /// <returns>True when a client would see no difference.</returns>
    public bool Equals(HuskState? other) => other is not null
        && (Loot, ChangedAt, Breaches, KeptSeconds, Hold, Locked) == (other.Loot, other.ChangedAt, other.Breaches, other.KeptSeconds, other.Hold, other.Locked)
        && Containers.AsSpan().SequenceEqual(other.Containers.AsSpan());

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Loot, ChangedAt, Breaches, KeptSeconds, Hold, Locked);
}

/// <summary>
/// The wrecks of ARCs one raid has, shared by its connections. Anyone can search a wreck, one raider at a time for each of its
/// containers, and what they leave inside stays; one with a hatch has to be breached first.
/// </summary>
public sealed class HuskStates
{
    // Keeps what is drawn here apart from the raid's other draws.
    private const int Salt = 0x4875736B;

    private readonly Husks _husks;
    private readonly bool[] _present;
    private readonly HuskState[] _states;
    private readonly SharedContainer[][] _containers;

    private HuskStates(Husks husks, bool[] present, SharedContainer[][] containers)
    {
        _husks = husks;
        _present = present;
        _containers = containers;
        _states =
        [
            .. containers.Select((inside, husk) => new HuskState(LootActivityState.Idle, 0, Model(husk).Breach is not null, 0, null, [.. inside.Select(container => new HuskContainerState(container.State, 0))])),
        ];
    }

    /// <summary>The wrecks of a raid.</summary>
    /// <param name="husks">The wrecks the map places, or null for none.</param>
    /// <param name="activeDataLayers">Names of the raid's active data layers.</param>
    /// <param name="seed">The raid's seed.</param>
    /// <param name="fill">Draws what is in a container of a kind of wreck at a place.</param>
    /// <returns>The wrecks, or null in a raid without any.</returns>
    public static HuskStates? Of(Husks? husks, IReadOnlyCollection<string> activeDataLayers, int seed, Func<HuskModel, BeaconContainer, Vector3D, Random, IReadOnlyList<ContainerItem?>> fill)
    {
        ArgumentNullException.ThrowIfNull(activeDataLayers);
        ArgumentNullException.ThrowIfNull(fill);
        if (husks is null)
        {
            return null;
        }

        bool[] present = [.. husks.Placed.Select(husk => husk.DataLayer is not { } layer || activeDataLayers.Contains(layer))];
        if (!present.Contains(true))
        {
            return null;
        }

        Random random = new(seed ^ Salt);
        return new HuskStates(husks, present,
        [
            .. husks.Placed.Select((husk, index) => husks.Models[husk.Model].Containers
                .Select((container, place) => new SharedContainer(present[index] ? fill(husks.Models[husk.Model], container.Container, husk.Searches[place].Location, random) : [])).ToArray()),
        ]);
    }

    /// <summary>Number of wrecks the map has.</summary>
    public int Count => _states.Length;

    /// <summary>A wreck's state.</summary>
    /// <param name="husk">Wreck index.</param>
    /// <returns>The state, the same object until something changes.</returns>
    public HuskState Get(int husk) => _states[husk];

    /// <summary>What the map says about a wreck.</summary>
    /// <param name="husk">Wreck index.</param>
    /// <returns>The wreck.</returns>
    public Husk Design(int husk) => _husks.Placed[husk];

    /// <summary>A wreck's kind.</summary>
    /// <param name="husk">Wreck index.</param>
    /// <returns>The kind.</returns>
    public HuskModel Model(int husk) => _husks.Models[_husks.Placed[husk].Model];

    /// <summary>Whether a wreck is in this raid: it is always there, or its data layer is active.</summary>
    /// <param name="husk">Wreck index.</param>
    /// <returns>True when it is.</returns>
    public bool Present(int husk) => _present[husk];

    /// <summary>What is in a container.</summary>
    /// <param name="husk">Wreck index.</param>
    /// <param name="container">The container's index on it.</param>
    /// <returns>Its slots.</returns>
    public IReadOnlyList<ContainerItem?> Items(int husk, int container) => _containers[husk][container].Items;

    /// <summary>Lets raiders breach a wreck, or keeps them from it. Nobody may be at its hatch.</summary>
    /// <param name="husk">Wreck index.</param>
    /// <param name="locked">Whether to keep them from it.</param>
    public void SetLocked(int husk, bool locked)
    {
        if (_states[husk].Locked != locked)
        {
            _states[husk] = _states[husk] with { Locked = locked };
        }
    }

    /// <summary>A raider starts to breach a closed hatch nobody else is at.</summary>
    /// <param name="husk">Wreck index.</param>
    /// <param name="player">User id of the raider.</param>
    /// <param name="holdStartsAt">Server world time their hold starts.</param>
    /// <param name="holdSeconds">Seconds the whole breach takes them; what was done before counts.</param>
    /// <returns>False when they can't.</returns>
    public bool TryBreach(int husk, long player, double holdStartsAt, double holdSeconds)
    {
        if (!double.IsFinite(holdStartsAt) || !double.IsFinite(holdSeconds) || holdSeconds < 0)
        {
            return false;
        }

        HuskState state = _states[husk];
        if (!Present(husk) || state.Locked || state.Searchable || state.Hold is not null)
        {
            return false;
        }

        double left = Math.Max(0, holdSeconds - state.KeptSeconds);
        _states[husk] = state with { Loot = LootActivityState.Unlocking, ChangedAt = holdStartsAt, Hold = new LockerHold(player, holdStartsAt, holdStartsAt + left) };
        return true;
    }

    /// <summary>A raider starts to search a container nobody else is at.</summary>
    /// <param name="husk">Wreck index.</param>
    /// <param name="container">The container's index on it.</param>
    /// <param name="player">User id of the raider.</param>
    /// <param name="holdStartsAt">Server world time their hold starts.</param>
    /// <param name="volume">How loud they search.</param>
    /// <returns>False when they can't.</returns>
    public bool TrySearch(int husk, int container, long player, double holdStartsAt, double volume)
    {
        if (!double.IsFinite(holdStartsAt) || !double.IsFinite(volume) || !Present(husk) || !_states[husk].Searchable || !_containers[husk][container].TrySearch(player, holdStartsAt, volume))
        {
            return false;
        }

        Show(husk, container);
        return true;
    }

    /// <summary>The raider who searches a container looks inside. The first one to do so on a wreck opens it for all.</summary>
    /// <param name="husk">Wreck index.</param>
    /// <param name="container">The container's index on it.</param>
    /// <param name="world">Server world time.</param>
    public void Open(int husk, int container, double world)
    {
        if (!double.IsFinite(world) || _containers[husk][container].State.Player is null)
        {
            return;
        }

        _containers[husk][container].LookInside(world);
        Show(husk, container, keptSeconds: 0);
        if (_states[husk].Loot != LootActivityState.LootOpened)
        {
            _states[husk] = _states[husk] with { Loot = LootActivityState.LootOpened, ChangedAt = world };
        }
    }

    /// <summary>Keeps what a raider left in a container.</summary>
    /// <param name="husk">Wreck index.</param>
    /// <param name="container">The container's index on it.</param>
    /// <param name="items">Its slots.</param>
    public void Store(int husk, int container, IReadOnlyList<ContainerItem?> items) => _containers[husk][container].Store(items);

    /// <summary>Sets the sound a container makes while someone is at it.</summary>
    /// <param name="husk">Wreck index.</param>
    /// <param name="container">The container's index on it.</param>
    /// <param name="sound">The sound.</param>
    public void SetSound(int husk, int container, ItemContainerSoundState sound)
    {
        _containers[husk][container].SetSound(sound);
        Show(husk, container);
    }

    /// <summary>A raider lets go of a hatch. A breach that was not through can go on from there when its kind of wreck keeps it.</summary>
    /// <param name="husk">Wreck index.</param>
    /// <param name="player">User id of the raider.</param>
    /// <param name="world">Server world time.</param>
    public void ReleaseBreach(int husk, long player, double world)
    {
        if (!double.IsFinite(world))
        {
            return;
        }

        HuskState state = _states[husk];
        if (state.Hold is { } hold && hold.Player == player)
        {
            _states[husk] = state with
            {
                Loot = LootActivityState.Idle,
                ChangedAt = world,
                Hold = null,
                KeptSeconds = Model(husk).Breach!.KeepsProgress ? state.KeptSeconds + Math.Max(0, world - hold.StartsAt) : 0,
            };
        }
    }

    /// <summary>A raider lets go of a container. A hold that was not through can go on from there when the container keeps it.</summary>
    /// <param name="husk">Wreck index.</param>
    /// <param name="container">The container's index on it.</param>
    /// <param name="player">User id of the raider.</param>
    /// <param name="world">Server world time.</param>
    public void Release(int husk, int container, long player, double world)
    {
        if (!double.IsFinite(world))
        {
            return;
        }

        HuskContainerState state = _states[husk].Containers[container];
        if (state.Shared.Player != player)
        {
            return;
        }

        bool keeps = state.Shared.OpenedAt is null && Model(husk).Containers[container].Container.KeepsProgress;
        _containers[husk][container].Release(player);
        Show(husk, container, keeps ? state.KeptSeconds + Math.Max(0, world - state.Shared.HoldStartsAt) : 0);
    }

    /// <summary>A raider lets go of every wreck they are at.</summary>
    /// <param name="player">User id of the raider.</param>
    /// <param name="world">Server world time.</param>
    public void ReleaseAll(long player, double world)
    {
        if (!double.IsFinite(world))
        {
            return;
        }

        for (int husk = 0; husk < _states.Length; husk++)
        {
            ReleaseBreach(husk, player, world);
            for (int container = 0; container < _containers[husk].Length; container++)
            {
                Release(husk, container, player, world);
            }
        }
    }

    /// <summary>Opens the hatches whose breach is through.</summary>
    /// <param name="world">Server world time.</param>
    public void Advance(double world)
    {
        if (!double.IsFinite(world))
        {
            return;
        }

        for (int husk = 0; husk < _states.Length; husk++)
        {
            if (_states[husk] is { Hold.EndsAt: { } end } state && world >= end)
            {
                _states[husk] = state with { Loot = LootActivityState.Unlocked, ChangedAt = world, KeptSeconds = 0, Hold = null };
            }
        }
    }

    // Puts a container as it is now into its wreck's state, which stays the same object when nothing changed.
    private void Show(int husk, int container, double? keptSeconds = null)
    {
        HuskState state = _states[husk];
        HuskContainerState now = new(_containers[husk][container].State, keptSeconds ?? state.Containers[container].KeptSeconds);
        if (now != state.Containers[container])
        {
            _states[husk] = state with { Containers = state.Containers.SetItem(container, now) };
        }
    }
}
