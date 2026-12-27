using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Players;

/// <summary>
/// The map's power stations as one player sees them while the client has their level, and the player's insertion of a
/// carried object into a station's drop box.
/// </summary>
internal sealed class PlayerPowerStations : ITimedFamily, IHeldDevices<int>
{
    private PlacedDeviceChannels<PowerStationState> _stations;
    private DeviceHold<int> _hold = new();
    private int _dropsBefore;

    /// <summary>Creates the power stations of a connection that has none of them yet.</summary>
    public PlayerPowerStations(ChannelRange channels) => _stations = new PlacedDeviceChannels<PowerStationState>(channels);

    /// <summary>Stations whose state this client has.</summary>
    public int Ready => _stations.Ready;

    /// <summary>Objects this player inserted.</summary>
    public int Filled { get; private set; }

    /// <summary>Uses refused because the player carried nothing the station takes.</summary>
    public int EmptyHands { get; private set; }

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerPowerStations copy = (PlayerPowerStations)MemberwiseClone();
        copy._stations = _stations.Copy();
        copy._hold = _hold.Copy();
        return copy;
    }

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel) => _stations.Failed(channel);

    /// <inheritdoc />
    public bool TryHandle(IPlayerChannelsContext player, InteractionRequest request, bool repeated, double now)
    {
        if (player.Raid is not { PowerStations: not null, PowerStationCatalog: { } catalog } raid || catalog.Find(request.Target) is not { } station)
        {
            return false;
        }

        if (repeated || (request.Request & PendulumInput.PressRequest) == 0 || !Usable(player, request.Target))
        {
            return true;
        }

        if (!raid.CarriesForPowerStation(player.Member.Id, station))
        {
            EmptyHands++;
        }
        else
        {
            _dropsBefore = raid.PowerStations.Get(station).Drops;
            _hold.Start(player, this, station, request, now);
        }

        return true;
    }

    /// <inheritdoc />
    public bool Usable(IPlayerChannelsContext player, ulong target) =>
        player.Phase == DeliveryPhase.Possessed && !_hold.Running && player.Raid is { PowerStations: { } stations, PowerStationCatalog: { } catalog }
        && catalog.Find(target) is { } station && _stations.Has(station) && stations.Get(station) is { Hold: null } state
        && state.Interaction(stations.Design(station).Slots) == CurrentInteractionState.Idle;

    /// <inheritdoc />
    public PromptReach? ReachOf(IPlayerChannelsContext player, ulong target) =>
        player.Raid is { PowerStations: { } stations, PowerStationCatalog: { } catalog } && catalog.Find(target) is { } station
            ? PromptReach.Of(stations.Design(station).Box.Location, InteractionMovementParameters.StationaryPromptDistance)
            : null;

    /// <inheritdoc />
    public bool Knows(IPlayerChannelsContext player, ulong target) =>
        player.Raid is { PowerStations: not null, PowerStationCatalog: { } catalog } && catalog.Find(target) is not null;

    /// <inheritdoc />
    public bool UsableWhileDowned(IPlayerChannelsContext player, ulong target) => false;

    /// <inheritdoc />
    public bool ShowsOthersUsing(IPlayerChannelsContext player, ulong target) => false;

    /// <inheritdoc />
    public bool HoldsFrames(IPlayerChannelsContext player) => _hold.Running;

    /// <inheritdoc />
    public void FollowInput(IPlayerChannelsContext player, double now) => _hold.Follow(player, this, now);

    /// <inheritdoc />
    public InterruptionOutcome Interrupt(IPlayerChannelsContext player, ReliableSender sender, Interruption cause, double now) => _hold.LetGo(player, this);

    BunkerInteraction IHeldDevices<int>.Interaction(IPlayerChannelsContext player, int station) =>
        player.Raid.PowerStations!.Design(station).Box.Interaction;

    bool IHeldDevices<int>.TryHold(IPlayerChannelsContext player, int station, double world) =>
        player.Raid.PowerStations!.Hold(station, player.Member.Id, world);

    bool IHeldDevices<int>.Holds(IPlayerChannelsContext player, int station) =>
        player.Raid.PowerStations!.Get(station).Hold?.Player == player.Member.Id;

    void IHeldDevices<int>.LetGo(IPlayerChannelsContext player) => player.Raid.PowerStations!.Release(player.Member.Id);

    bool IHeldDevices<int>.Ended(IPlayerChannelsContext player, int station, uint frame)
    {
        if (player.Raid.PowerStations!.Get(station).Drops <= _dropsBefore)
        {
            return false;
        }

        Filled++;
        return true;
    }

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        if (player.Raid is not { PowerStations: { } stations, PowerStationCatalog: { } catalog })
        {
            return;
        }

        for (int station = 0; station < stations.Count; station++)
        {
            _stations.Service(sender, catalog, station, stations.Get(station), stations.Present(station) && player.LevelVisible(catalog.Cell(station)));
        }
    }
}
