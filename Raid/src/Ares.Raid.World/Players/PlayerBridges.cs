using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Players;

/// <summary>
/// The map's bridges that move and their levers as one player sees them while the client has their level, and the player's use
/// of a lever. The client moves a bridge on its own, and what its player stands on with it.
/// </summary>
internal sealed class PlayerBridges : ITimedFamily, IHeldDevices<int>
{
    private PlacedDeviceChannels<PlatformState> _bridges;
    private PlacedDeviceChannels<BridgeLeverState> _levers;
    private DeviceHold<int> _hold = new();

    /// <summary>Creates the bridges of a connection that has none of them yet.</summary>
    /// <param name="bridges">The channels of the bridges; none in a raid without any.</param>
    /// <param name="levers">The channels of their levers.</param>
    public PlayerBridges(ChannelRange bridges, ChannelRange levers)
    {
        _bridges = new PlacedDeviceChannels<PlatformState>(bridges);
        _levers = new PlacedDeviceChannels<BridgeLeverState>(levers);
    }

    /// <summary>Bridges whose state this client has.</summary>
    public int Ready => _bridges.Ready;

    /// <summary>Levers whose state this client has.</summary>
    public int Levers => _levers.Ready;

    /// <summary>Levers this player pulled.</summary>
    public int Pulled { get; private set; }

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerBridges copy = (PlayerBridges)MemberwiseClone();
        copy._bridges = _bridges.Copy();
        copy._levers = _levers.Copy();
        copy._hold = _hold.Copy();
        return copy;
    }

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel) => _bridges.Failed(channel) || _levers.Failed(channel);

    /// <inheritdoc />
    public bool TryHandle(IPlayerChannelsContext player, InteractionRequest request, bool repeated, double now)
    {
        if (player.Raid is not { Bridges: not null, BridgeCatalog.Levers: { } catalog } || catalog.Find(request.Target) is not { } lever)
        {
            return false;
        }

        if (!repeated && (request.Request & PendulumInput.PressRequest) != 0 && Usable(player, request.Target))
        {
            _hold.Start(player, this, lever, request, now);
        }

        return true;
    }

    /// <inheritdoc />
    public bool Usable(IPlayerChannelsContext player, ulong target) =>
        player.Phase == DeliveryPhase.Possessed && !_hold.Running && player.Raid is { Bridges: { } bridges, BridgeCatalog.Levers: { } catalog }
        && catalog.Find(target) is { } lever && _levers.Has(lever) && bridges.Lever(lever).Interaction == CurrentInteractionState.Idle;

    /// <inheritdoc />
    public PromptReach? ReachOf(IPlayerChannelsContext player, ulong target) =>
        player.Raid is { Bridges: { } bridges, BridgeCatalog.Levers: { } catalog } && catalog.Find(target) is { } lever
            ? PromptReach.Of(bridges.Devices.Levers[lever].Lever.InteractionLocation, InteractionMovementParameters.StationaryPromptDistance)
            : null;

    /// <inheritdoc />
    public bool Knows(IPlayerChannelsContext player, ulong target) => player.Raid is { Bridges: not null, BridgeCatalog.Levers: { } catalog } && catalog.Find(target) is not null;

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

    BunkerInteraction IHeldDevices<int>.Interaction(IPlayerChannelsContext player, int device) => player.Raid.Bridges!.Devices.Levers[device].Lever.Interaction;

    bool IHeldDevices<int>.TryHold(IPlayerChannelsContext player, int device, double world) => player.Raid.Bridges!.Hold(device, player.Member.Id, world);

    bool IHeldDevices<int>.Holds(IPlayerChannelsContext player, int device) => player.Raid.Bridges!.Lever(device).Hold?.Player == player.Member.Id;

    void IHeldDevices<int>.LetGo(IPlayerChannelsContext player) => player.Raid.Bridges!.Release(player.Member.Id);

    bool IHeldDevices<int>.Ended(IPlayerChannelsContext player, int device, uint frame)
    {
        if (!player.Raid.Bridges!.Lever(device).Engaged)
        {
            return false;
        }

        Pulled++;
        return true;
    }

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        if (player.Raid is not { Bridges: { } bridges, BridgeCatalog: { } catalog })
        {
            return;
        }

        for (int bridge = 0; bridge < bridges.Devices.Bridges.Length; bridge++)
        {
            int group = bridges.Devices.Bridges[bridge].Group;
            _bridges.Service(sender, catalog, bridge, bridges.Get(group), bridges.Present(group) && player.LevelVisible(catalog.Cell(bridge)));
        }

        for (int lever = 0; lever < bridges.Devices.Levers.Length; lever++)
        {
            _levers.Service(sender, catalog.Levers, lever, bridges.Lever(lever),
                bridges.Present(bridges.Devices.Levers[lever].Group) && player.LevelVisible(catalog.Levers.Cell(lever)));
        }
    }
}
