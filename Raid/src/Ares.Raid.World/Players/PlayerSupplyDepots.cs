using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Players;

/// <summary>
/// The supply depots as one player sees them while the client has their level, and the player's use of one: they put the field
/// crate they carry into its hatch (<see cref="DeviceHold{TDevice}"/>), and search it once a crate went in
/// (<see cref="ContainerSearch{TTarget}"/>).
/// </summary>
/// <param name="channels">The depots' channels; none in a raid without any.</param>
internal sealed class PlayerSupplyDepots(ChannelRange channels) : ILootingFamily, IHeldDevices<int>, ISearchedContainers<int>
{
    private PlacedDeviceChannels<SupplyDepotView> _depots = new(channels);
    private DeviceHold<int> _hold = new();
    private ContainerSearch<int> _search = new();

    /// <summary>Depots whose state this client has.</summary>
    public int Ready => _depots.Ready;

    /// <summary>Crates this player brought.</summary>
    public int Delivered { get; private set; }

    /// <summary>Times this player looked into a depot.</summary>
    public int Opened { get; private set; }

    /// <summary>Uses of a hatch refused because the player carried no crate.</summary>
    public int EmptyHands { get; private set; }

    /// <summary>Holds and searches this player broke off, or that had no room for what is inside.</summary>
    public int Cancelled => _hold.Cancelled + _search.Cancelled;

    /// <inheritdoc />
    public bool HoldsFrames(IPlayerChannelsContext player) => _hold.Running || _search.Searching;

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerSupplyDepots copy = (PlayerSupplyDepots)MemberwiseClone();
        copy._depots = _depots.Copy();
        copy._hold = _hold.Copy();
        copy._search = _search.Copy();
        return copy;
    }

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel) => _depots.Failed(channel);

    /// <inheritdoc />
    public bool ClosesMenu(IPlayerChannelsContext player, InteractionRequest request) => _search.ClosesMenu(request);

    /// <inheritdoc />
    public bool TryHandle(IPlayerChannelsContext player, InteractionRequest request, bool repeated, double now)
    {
        if (Find(player, request.Target) is not { } found)
        {
            return false;
        }

        if (repeated || (request.Request & PendulumInput.PressRequest) == 0 || _hold.Running || _search.Busy || !Usable(player, request.Target))
        {
            return true;
        }

        if (found.Use == SupplyDepotUse.Search)
        {
            _search.Press(player, found.Depot, request);
        }
        else if (player.Raid.CarriesSupplies(player.Member.Id, found.Depot))
        {
            _hold.Start(player, this, found.Depot, request, now);
        }
        else
        {
            EmptyHands++;
        }

        return true;
    }

    /// <inheritdoc />
    public bool Usable(IPlayerChannelsContext player, ulong target)
    {
        if (player.Phase != DeliveryPhase.Possessed || Find(player, target) is not { } found || !_depots.Has(found.Depot))
        {
            return false;
        }

        SupplyDepotState depot = player.Raid.SupplyDepots!.Get(found.Depot);
        return found.Use == SupplyDepotUse.Deliver
            ? depot.Delivery == CurrentInteractionState.Idle
            : _search.Has(found.Depot) || depot is { Usable: true, Container.Player: null };
    }

    /// <inheritdoc />
    public PromptReach? ReachOf(IPlayerChannelsContext player, ulong target)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (Find(player, target) is not { } found)
        {
            return null;
        }

        SupplyDepot design = player.Raid.SupplyDepots!.Design.Placed[found.Depot];
        return PromptReach.Of(found.Use == SupplyDepotUse.Deliver ? design.Hatch.Location : design.SearchLocation, InteractionMovementParameters.StationaryPromptDistance);
    }

    /// <inheritdoc />
    public bool Knows(IPlayerChannelsContext player, ulong target) => Find(player, target) is not null;

    /// <inheritdoc />
    public bool UsableWhileDowned(IPlayerChannelsContext player, ulong target) => false;

    /// <inheritdoc />
    /// <remarks>Only for a search: a crate is delivered from the hands.</remarks>
    public bool NeedsFreeHands(IPlayerChannelsContext player, ulong target) => Find(player, target) is { Use: SupplyDepotUse.Search };

    /// <inheritdoc />
    public bool ShowsOthersUsing(IPlayerChannelsContext player, ulong target) => Find(player, target) is { Use: SupplyDepotUse.Search } found && _depots.Has(found.Depot);

    /// <inheritdoc />
    public void FollowInput(IPlayerChannelsContext player, double now) => _hold.Follow(player, this, now);

    /// <inheritdoc />
    public void Release(IPlayerChannelsContext player)
    {
        _hold.LetGo(player, this);
        _search.LetGo(player, this);
    }

    /// <inheritdoc />
    /// <remarks>A player who is stopped at the hatch keeps the crate, as far as what stopped them lets them.</remarks>
    public InterruptionOutcome Interrupt(IPlayerChannelsContext player, ReliableSender sender, Interruption cause, double now)
    {
        if (_hold.Running)
        {
            return _hold.LetGo(player, this);
        }

        if (!_search.LetGo(player, this))
        {
            return InterruptionOutcome.Nothing;
        }

        player.ShownInteractionEvent(LastInteractionEvent.Failed);
        return InterruptionOutcome.Failed;
    }

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        if (player.Raid.SupplyDepots is not { } depots)
        {
            return;
        }

        _search.Service(player, sender, this, now);
        for (int depot = 0; depot < depots.Count; depot++)
        {
            Show(player, sender, depot);
        }
    }

    /// <inheritdoc />
    BunkerInteraction IHeldDevices<int>.Interaction(IPlayerChannelsContext player, int device) => player.Raid.SupplyDepots!.Design.Placed[device].Hatch.Interaction;

    /// <inheritdoc />
    bool IHeldDevices<int>.TryHold(IPlayerChannelsContext player, int device, double world) => player.Raid.SupplyDepots!.TryDeliver(device, player.Member.Id, world);

    /// <inheritdoc />
    bool IHeldDevices<int>.Holds(IPlayerChannelsContext player, int device) => player.Raid.SupplyDepots!.Delivers(device, player.Member.Id);

    /// <inheritdoc />
    void IHeldDevices<int>.LetGo(IPlayerChannelsContext player) => player.Raid.SupplyDepots!.ReleaseHatch(player.Member.Id);

    /// <inheritdoc />
    /// <remarks>The hatch stays open when the player held no crate any more.</remarks>
    bool IHeldDevices<int>.Ended(IPlayerChannelsContext player, int device, uint frame)
    {
        RaidWorld raid = player.Raid;
        if (raid.SupplyDepots!.DeliveredBy(device) != player.Member.Id)
        {
            return false;
        }

        Delivered++;
        raid.Interacted(player.Member, raid.SupplyDepotCatalog!.Interaction(device, SupplyDepotUse.Deliver), raid.SupplyDepots.Design.Deliveries, first: true);
        return true;
    }

    /// <inheritdoc />
    SearchedContainer ISearchedContainers<int>.Describe(IPlayerChannelsContext player, int target)
    {
        SupplyDepotStates depots = player.Raid.SupplyDepots!;
        SupplyDepotCatalog catalog = player.Raid.SupplyDepotCatalog!;
        SupplyDepot design = depots.Design.Placed[target];
        BeaconContainer container = depots.Design.Container;
        bool opened = depots.Get(target).Container.OpenedAt is not null;
        return new SearchedContainer(target, catalog.Interaction(target, SupplyDepotUse.Search), design.SearchLocation, container.Location, design.SearchYaw, container.AlignmentSeconds,
            container.HoldSeconds > 0 && !opened ? SkilledCharacter.BreachSeconds(player.Member.Skills, container.HoldSeconds) : null, container.EquipsRaiderTool,
            container.AnimationContainer, catalog.Animation, opened, container.LootType, container.Interactions);
    }

    /// <inheritdoc />
    IReadOnlyList<ContainerItem?> ISearchedContainers<int>.Items(IPlayerChannelsContext player, int target) => player.Raid.SupplyDepots!.Items(target);

    /// <inheritdoc />
    bool ISearchedContainers<int>.TryHold(IPlayerChannelsContext player, int target, double holdStartsAt, double world) =>
        player.Raid.SupplyDepots!.TrySearch(target, player.Member.Id, holdStartsAt, player.Member.LootReveal.Volume);

    /// <inheritdoc />
    void ISearchedContainers<int>.Open(IPlayerChannelsContext player, int target, double world)
    {
        Opened++;
        player.Raid.SupplyDepots!.LookInside(target, world);
    }

    /// <inheritdoc />
    void ISearchedContainers<int>.Store(IPlayerChannelsContext player, int target, IReadOnlyList<ContainerItem?> items) => player.Raid.SupplyDepots!.Store(target, items);

    /// <inheritdoc />
    void ISearchedContainers<int>.SetSound(IPlayerChannelsContext player, int target, ItemContainerSoundState sound) => player.Raid.SupplyDepots!.SetSound(target, sound);

    /// <inheritdoc />
    void ISearchedContainers<int>.Release(IPlayerChannelsContext player, int target, double world) => player.Raid.SupplyDepots!.Release(target, player.Member.Id);

    /// <inheritdoc />
    void ISearchedContainers<int>.Show(IPlayerChannelsContext player, ReliableSender sender, int target) => Show(player, sender, target);

    private static (int Depot, SupplyDepotUse Use)? Find(IPlayerChannelsContext player, ulong interaction) =>
        player.Raid is { SupplyDepots: not null, SupplyDepotCatalog: { } catalog } ? catalog.Find(interaction) : null;

    private void Show(IPlayerChannelsContext player, ReliableSender sender, int depot)
    {
        SupplyDepotStates depots = player.Raid.SupplyDepots!;
        SupplyDepotCatalog catalog = player.Raid.SupplyDepotCatalog!;
        _depots.Service(sender, catalog, depot, new SupplyDepotView(depots.Get(depot), _search.Opened is { } open && open.Target == depot ? open.ItemContainer : null),
            depots.Present(depot) && player.LevelVisible(catalog.Cell(depot)));
    }
}
