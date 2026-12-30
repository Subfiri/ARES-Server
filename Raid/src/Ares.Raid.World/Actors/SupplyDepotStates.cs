using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>A supply depot as all clients see it.</summary>
/// <param name="Hatch">What its hatch does.</param>
/// <param name="ChangedAt">Server world time that changed; 0 at the start.</param>
/// <param name="Hold">Who puts a crate in now, or null.</param>
/// <param name="Crate">Whether the crate that was put in still shows.</param>
/// <param name="Stocked">Whether there is something in it that nobody has looked at yet: its lamps are lit.</param>
/// <param name="DoorOpen">Whether somebody has searched it: its door stays open from then on.</param>
/// <param name="Usable">Whether it can be searched: nobody can before the first delivery.</param>
/// <param name="Container">Who searches it.</param>
public readonly record struct SupplyDepotState(
    SupplyHatchState Hatch,
    double ChangedAt,
    LockerHold? Hold,
    bool Crate,
    bool Stocked,
    bool DoorOpen,
    bool Usable,
    SharedContainerState Container)
{
    /// <summary>State of the interaction that puts a crate in: it works while the hatch is open.</summary>
    public CurrentInteractionState Delivery => Hatch != SupplyHatchState.Start || Crate ? CurrentInteractionState.Disabled
        : Hold is null ? CurrentInteractionState.Idle
        : CurrentInteractionState.Ongoing;
}

/// <summary>
/// The supply depots of one raid, shared by its connections. A raider who carries a field crate puts it into the open hatch of
/// one. The hatch shuts, and the crate turns into loot that anyone can take. Then the hatch opens for the next crate.
/// </summary>
public sealed class SupplyDepotStates
{
    // Keeps what is drawn here apart from the raid's other draws.
    private const int Salt = 0x4465706F;

    private readonly bool _refill;
    private readonly bool[] _present;
    private readonly Depot[] _depots;
    private readonly Func<long, int, bool> _take;
    private readonly Func<BeaconContainer, Vector3D, Random, IReadOnlyList<ContainerItem?>> _fill;
    private readonly Random _random;

    private SupplyDepotStates(SupplyDepots design, bool[] present, bool refill, int seed, Func<long, int, bool> take,
        Func<BeaconContainer, Vector3D, Random, IReadOnlyList<ContainerItem?>> fill)
    {
        Design = design;
        _present = present;
        _refill = refill;
        _take = take;
        _fill = fill;
        _random = new Random(seed ^ Salt);
        _depots = [.. design.Placed.Select(_ => new Depot())];
    }

    /// <summary>What the map says about the depots.</summary>
    public SupplyDepots Design { get; }

    /// <summary>Number of depots the map has.</summary>
    public int Count => _depots.Length;

    /// <summary>Crates raiders have brought so far.</summary>
    public int Deliveries { get; private set; }

    /// <summary>The depots of a raid.</summary>
    /// <param name="depots">Those of the map, or null when its data has none.</param>
    /// <param name="activeDataLayers">Names of the raid's active data layers.</param>
    /// <param name="refill">Whether a depot takes another crate after its first.</param>
    /// <param name="seed">The raid's seed.</param>
    /// <param name="take">
    /// Takes the crate for a depot out of a player's hands, by user id and depot index; false when they no longer carry one.
    /// </param>
    /// <param name="fill">Draws what a crate turns into at a place.</param>
    /// <returns>The depots, or null in a raid without any.</returns>
    public static SupplyDepotStates? Of(SupplyDepots? depots, IReadOnlyCollection<string> activeDataLayers, bool refill, int seed, Func<long, int, bool> take,
        Func<BeaconContainer, Vector3D, Random, IReadOnlyList<ContainerItem?>> fill)
    {
        ArgumentNullException.ThrowIfNull(activeDataLayers);
        ArgumentNullException.ThrowIfNull(take);
        ArgumentNullException.ThrowIfNull(fill);
        if (depots is null)
        {
            return null;
        }

        bool[] present = [.. depots.Placed.Select(depot => depot.DataLayer is not { } layer || activeDataLayers.Contains(layer))];
        return present.Contains(true) ? new SupplyDepotStates(depots, present, refill, seed, take, fill) : null;
    }

    /// <summary>Whether a depot is in this raid: it is always there, or its data layer is active.</summary>
    /// <param name="depot">Depot index.</param>
    /// <returns>True when it is.</returns>
    public bool Present(int depot) => _present[depot];

    /// <summary>A depot as it is now.</summary>
    /// <param name="depot">Depot index.</param>
    /// <returns>The depot.</returns>
    public SupplyDepotState Get(int depot)
    {
        Depot own = _depots[depot];
        return new SupplyDepotState(own.Hatch, own.ChangedAt, own.Hold, own.Crate, own.Stocked, own.DoorOpen, own.Usable, own.Container.State);
    }

    /// <summary>What is in a depot.</summary>
    /// <param name="depot">Depot index.</param>
    /// <returns>Its slots.</returns>
    public IReadOnlyList<ContainerItem?> Items(int depot) => _depots[depot].Container.Items;

    /// <summary>A player starts to put a crate into an open hatch nobody else is at.</summary>
    /// <param name="depot">Depot index.</param>
    /// <param name="player">User id of the player.</param>
    /// <param name="world">Server world time of the press.</param>
    /// <returns>False when they can't.</returns>
    public bool TryDeliver(int depot, long player, double world)
    {
        if (!double.IsFinite(world) || !Present(depot) || Get(depot).Delivery != CurrentInteractionState.Idle)
        {
            return false;
        }

        BunkerInteraction interaction = Design.Placed[depot].Hatch.Interaction;
        _depots[depot].Hold = new LockerHold(player, interaction.HoldStartsAt(world), interaction.EndsAt(world));
        return true;
    }

    /// <summary>Whether a player is putting a crate into a depot.</summary>
    /// <param name="depot">Depot index.</param>
    /// <param name="player">User id of the player.</param>
    /// <returns>True until it is in, or they let go.</returns>
    public bool Delivers(int depot, long player) => _depots[depot].Hold?.Player == player;

    /// <summary>Who brought a depot its newest crate.</summary>
    /// <param name="depot">Depot index.</param>
    /// <returns>User id of the player, or null before the first and once somebody came to the hatch with empty hands.</returns>
    public long? DeliveredBy(int depot) => _depots[depot].DeliveredBy;

    /// <summary>A raider starts to search a depot nobody else is at.</summary>
    /// <param name="depot">Depot index.</param>
    /// <param name="player">User id of the raider.</param>
    /// <param name="holdStartsAt">Server world time their hold starts.</param>
    /// <param name="volume">How loud they search.</param>
    /// <returns>False when they can't.</returns>
    public bool TrySearch(int depot, long player, double holdStartsAt, double volume) =>
        double.IsFinite(holdStartsAt) && double.IsFinite(volume)
        && Present(depot) && _depots[depot].Usable
        && _depots[depot].Container.TrySearch(player, holdStartsAt, volume);

    /// <summary>The raider who is at a depot looks inside. Its door opens and its lamps go out.</summary>
    /// <param name="depot">Depot index.</param>
    /// <param name="world">Server world time.</param>
    public void LookInside(int depot, double world)
    {
        _depots[depot].Container.LookInside(world);
        _depots[depot].DoorOpen = true;
        _depots[depot].Stocked = false;
    }

    /// <summary>Keeps what a raider left in a depot.</summary>
    /// <param name="depot">Depot index.</param>
    /// <param name="items">Its slots.</param>
    public void Store(int depot, IReadOnlyList<ContainerItem?> items) => _depots[depot].Container.Store(items);

    /// <summary>Sets the sound a depot makes while someone is at it.</summary>
    /// <param name="depot">Depot index.</param>
    /// <param name="sound">The sound.</param>
    public void SetSound(int depot, ItemContainerSoundState sound) => _depots[depot].Container.SetSound(sound);

    /// <summary>A raider stops searching a depot.</summary>
    /// <param name="depot">Depot index.</param>
    /// <param name="player">User id of the raider.</param>
    public void Release(int depot, long player) => _depots[depot].Container.Release(player);

    /// <summary>A player lets go of the hatch they are at. The crate stays in their hands.</summary>
    /// <param name="player">User id of the player.</param>
    public void ReleaseHatch(long player)
    {
        foreach (Depot depot in _depots.Where(depot => depot.Hold?.Player == player))
        {
            depot.Hold = null;
        }
    }

    /// <summary>A player lets go of every depot they are at.</summary>
    /// <param name="player">User id of the player.</param>
    public void ReleaseAll(long player)
    {
        ReleaseHatch(player);
        foreach (Depot depot in _depots)
        {
            depot.Container.Release(player);
        }
    }

    /// <summary>Takes the crates that are in, and moves the hatches on to where the time puts them.</summary>
    /// <param name="world">Server world time.</param>
    public void Advance(double world)
    {
        if (!double.IsFinite(world))
        {
            return;
        }

        for (int depot = 0; depot < _depots.Length; depot++)
        {
            Depot own = _depots[depot];
            if (own.Hold is { } hold && world >= hold.EndsAt)
            {
                own.Hold = null;
                Deliver(depot, hold.Player, world);
            }

            Move(own);
            while (own is { Waiting: > 0, Hatch: not SupplyHatchState.MovingToEnd, Container.State.Player: null })
            {
                own.Waiting--;
                Stock(own, _fill(Design.Container, Design.Placed[depot].SearchLocation, _random));
            }
        }

        return;

        // Each change at its exact time, however late the raid gets to it.
        void Move(Depot own)
        {
            while (Next(own) is { } next && world >= next.At)
            {
                (own.Hatch, own.ChangedAt) = next;
                own.Crate &= own.Hatch == SupplyHatchState.MovingToEnd;
            }
        }
    }

    // What a hatch does next, and when; null for one that stays as it is.
    private (SupplyHatchState Hatch, double At)? Next(Depot depot) => depot.Hatch switch
    {
        SupplyHatchState.MovingToEnd => (SupplyHatchState.End, depot.ChangedAt + Design.HatchSeconds),
        SupplyHatchState.End when _refill => (SupplyHatchState.MovingToStart, depot.ChangedAt + Design.ReopenSeconds),
        SupplyHatchState.MovingToStart => (SupplyHatchState.Start, depot.ChangedAt + Design.HatchSeconds),
        _ => null,
    };

    // The hatch shuts on a crate, unless it left the player's hands meanwhile.
    private void Deliver(int depot, long player, double world)
    {
        Depot own = _depots[depot];
        own.DeliveredBy = _take(player, depot) ? player : null;
        if (own.DeliveredBy is null)
        {
            return;
        }

        (own.Hatch, own.ChangedAt, own.Crate) = (SupplyHatchState.MovingToEnd, world, true);
        own.Waiting++;
        Deliveries++;
    }

    // Puts new loot beside what raiders left in a depot, as far as there is room.
    private static void Stock(Depot depot, IReadOnlyList<ContainerItem?> items)
    {
        ContainerItem?[] left = [.. depot.Container.Items.Where(item => item is not null)];
        depot.Container.Refill([.. left.Concat(items.Where(item => item is not null)).Concat(Enumerable.Repeat<ContainerItem?>(null, items.Count)).Take(items.Count)]);
        depot.Usable = true;
        depot.Stocked = true;
    }

    private sealed class Depot
    {
        public SupplyHatchState Hatch { get; set; } = SupplyHatchState.Start;

        public double ChangedAt { get; set; }

        public LockerHold? Hold { get; set; }

        public bool Crate { get; set; }

        // Crates that are in, whose loot is not there yet.
        public int Waiting { get; set; }

        public bool Stocked { get; set; }

        public bool DoorOpen { get; set; }

        public bool Usable { get; set; }

        public long? DeliveredBy { get; set; }

        public SharedContainer Container { get; } = new([]);
    }
}
