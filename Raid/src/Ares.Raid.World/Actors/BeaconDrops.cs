using System.Diagnostics.CodeAnalysis;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>The drop an Emperor Beacon called, as all clients see it.</summary>
/// <param name="State">What it does.</param>
/// <param name="Usable">Whether raiders can breach or search it: some time after its landing, until it is empty.</param>
/// <param name="KeptSeconds">Seconds of the breach that are done already.</param>
/// <param name="Container">What is inside.</param>
public readonly record struct BeaconDropView(BeaconDropState State, bool Usable, double KeptSeconds, SharedContainerState Container);

/// <summary>
/// The drops the Emperor Beacons of one raid call, shared by its connections; each has the index of its beacon. A drop stays
/// where it lands for the rest of the raid. Once it can be opened, one raider at a time breaches and searches it, and what
/// they leave inside stays for the next one.
/// </summary>
/// <param name="beacons">The raid's beacons.</param>
/// <param name="seed">The raid's seed.</param>
/// <param name="fill">Draws what is in the drop of a beacon.</param>
public sealed class BeaconDrops(WorldBeacons beacons, int seed, Func<RaidBeacon, Random, IReadOnlyList<ContainerItem?>> fill)
{
    // Keeps what is drawn here apart from the raid's other draws.
    private const int Salt = 0x44726F70;

    private readonly Random _random = new(seed ^ Salt);
    private readonly List<Drop> _drops = [];
    private readonly Queue<RaidBeacon> _landings = [];

    /// <summary>Number of drops, also those that are yet to come down.</summary>
    public int Count => _drops.Count;

    /// <summary>A drop as it is now.</summary>
    /// <param name="drop">Drop index.</param>
    /// <param name="world">Server world time.</param>
    /// <returns>The drop, or null before it comes down.</returns>
    public BeaconDropView? Get(int drop, double world)
    {
        if (!double.IsFinite(world))
        {
            return null;
        }

        RaidBeacon beacon = _drops[drop].Beacon;
        SharedContainer container = _drops[drop].Container;
        if (world < beacon.DropsAt)
        {
            return null;
        }

        BeaconDropState state = world < beacon.LandsAt ? BeaconDropState.Falling : container.State.OpenedAt is null ? BeaconDropState.Landed : BeaconDropState.Looted;
        return new BeaconDropView(state, world >= beacon.LandsAt + beacon.Beacon.Drop.LockedSeconds && !container.Empty, _drops[drop].KeptSeconds, container.State);
    }

    /// <summary>What is in a drop.</summary>
    /// <param name="drop">Drop index.</param>
    /// <returns>Its slots.</returns>
    public IReadOnlyList<ContainerItem?> Items(int drop) => _drops[drop].Container.Items;

    /// <summary>Takes in the beacons set down since the last call, and lands the drops that are due. Call it every tick.</summary>
    /// <param name="world">Server world time.</param>
    public void Advance(double world)
    {
        if (!double.IsFinite(world))
        {
            throw new ArgumentOutOfRangeException(nameof(world), world, "Server world time must be finite.");
        }

        while (_drops.Count < beacons.All.Count)
        {
            RaidBeacon beacon = beacons.All[_drops.Count];
            _drops.Add(new Drop(beacon, new SharedContainer(fill(beacon, _random))));
        }

        foreach (Drop drop in _drops.Where(drop => !drop.Landed && world >= drop.Beacon.LandsAt))
        {
            drop.Landed = true;
            _landings.Enqueue(drop.Beacon);
        }
    }

    /// <summary>Takes the oldest beacon whose drop hit the ground and that nobody took yet.</summary>
    /// <param name="beacon">The beacon.</param>
    /// <returns>False when there is none.</returns>
    public bool TryTakeLanding([NotNullWhen(true)] out RaidBeacon? beacon) => _landings.TryDequeue(out beacon);

    /// <summary>A raider starts to breach or search a drop nobody else is at.</summary>
    /// <param name="drop">Drop index.</param>
    /// <param name="player">User id of the raider.</param>
    /// <param name="holdStartsAt">Server world time their hold starts.</param>
    /// <param name="volume">How loud they search.</param>
    /// <param name="world">Server world time.</param>
    /// <returns>False when they can't.</returns>
    public bool TrySearch(int drop, long player, double holdStartsAt, double volume, double world) =>
        double.IsFinite(holdStartsAt)
        && double.IsFinite(volume)
        && double.IsFinite(world)
        && Get(drop, world) is { Usable: true }
        && _drops[drop].Container.TrySearch(player, holdStartsAt, volume);

    /// <summary>Whether a raider is at a drop.</summary>
    /// <param name="drop">Drop index.</param>
    /// <param name="player">User id of the raider.</param>
    /// <returns>True while they are.</returns>
    public bool Searches(int drop, long player) => _drops[drop].Container.State.Player == player;

    /// <summary>The raider who is at a drop looks inside, their breach done.</summary>
    /// <param name="drop">Drop index.</param>
    /// <param name="world">Server world time.</param>
    public void LookInside(int drop, double world)
    {
        if (!double.IsFinite(world))
        {
            return;
        }

        _drops[drop].Container.LookInside(world);
    }

    /// <summary>Keeps what a raider left in the drop they are at.</summary>
    /// <param name="drop">Drop index.</param>
    /// <param name="player">User id of the raider.</param>
    /// <param name="items">Its slots.</param>
    public void Store(int drop, long player, IReadOnlyList<ContainerItem?> items)
    {
        if (Searches(drop, player))
        {
            _drops[drop].Container.Store(items);
        }
    }

    /// <summary>Sets the sound a drop makes while someone is at it.</summary>
    /// <param name="drop">Drop index.</param>
    /// <param name="sound">The sound.</param>
    public void SetSound(int drop, ItemContainerSoundState sound) => _drops[drop].Container.SetSound(sound);

    /// <summary>A raider lets go of a drop. A breach that was not done goes on from there next time.</summary>
    /// <param name="drop">Drop index.</param>
    /// <param name="player">User id of the raider.</param>
    /// <param name="world">Server world time.</param>
    public void Release(int drop, long player, double world)
    {
        if (!double.IsFinite(world))
        {
            throw new ArgumentOutOfRangeException(nameof(world), world, "Server world time must be finite.");
        }

        SharedContainer container = _drops[drop].Container;
        if (container.State is { OpenedAt: null, HoldStartsAt: double start } && container.State.Player == player && _drops[drop].Beacon.Beacon.Drop.Container.KeepsProgress)
        {
            double elapsed = world - start;
            if (double.IsFinite(elapsed) && elapsed > 0)
            {
                _drops[drop].KeptSeconds += elapsed;
            }
        }

        container.Release(player);
    }

    /// <summary>A raider lets go of every drop they are at.</summary>
    /// <param name="player">User id of the raider.</param>
    /// <param name="world">Server world time.</param>
    public void ReleaseAll(long player, double world)
    {
        if (!double.IsFinite(world))
        {
            return;
        }

        for (int drop = 0; drop < _drops.Count; drop++)
        {
            Release(drop, player, world);
        }
    }

    private sealed class Drop(RaidBeacon beacon, SharedContainer container)
    {
        public RaidBeacon Beacon { get; } = beacon;

        public SharedContainer Container { get; } = container;

        public double KeptSeconds { get; set; }

        public bool Landed { get; set; }
    }
}
