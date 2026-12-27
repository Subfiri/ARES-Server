using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Players;

/// <summary>
/// The map's signal drop zones and relays as one player sees them while the client has their level, and the player's
/// insertion of a carried object into a signal drop zone.
/// </summary>
internal sealed class PlayerSignalCircuits : ITimedFamily, IHeldDevices<int>
{
    private PlacedDeviceChannels<SignalDevice> _devices;
    private DeviceHold<int> _hold = new();
    private int _progressBefore;

    /// <summary>Creates the signal circuits of a connection that has none of them yet.</summary>
    public PlayerSignalCircuits(ChannelRange channels) => _devices = new PlacedDeviceChannels<SignalDevice>(channels);

    /// <summary>Drop zones and relays whose state this client has.</summary>
    public int Ready => _devices.Ready;

    /// <summary>Objects this player inserted.</summary>
    public int Filled { get; private set; }

    /// <summary>Uses refused because the player carried nothing the drop zone takes.</summary>
    public int EmptyHands { get; private set; }

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerSignalCircuits copy = (PlayerSignalCircuits)MemberwiseClone();
        copy._devices = _devices.Copy();
        copy._hold = _hold.Copy();
        return copy;
    }

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel) => _devices.Failed(channel);

    /// <inheritdoc />
    public bool TryHandle(IPlayerChannelsContext player, InteractionRequest request, bool repeated, double now)
    {
        if (player.Raid is not { SignalCircuits: not null, SignalCircuitCatalog: { } catalog } raid || catalog.Find(request.Target) is not { } device)
        {
            return false;
        }

        if (repeated || (request.Request & PendulumInput.PressRequest) == 0 || !Usable(player, request.Target))
        {
            return true;
        }

        if (!raid.CarriesForSignalDropzone(player.Member.Id, device))
        {
            EmptyHands++;
        }
        else
        {
            _progressBefore = raid.SignalCircuits.Get(device).Progress;
            _hold.Start(player, this, device, request, now);
        }

        return true;
    }

    /// <inheritdoc />
    public bool Usable(IPlayerChannelsContext player, ulong target) =>
        player.Phase == DeliveryPhase.Possessed && !_hold.Running && player.Raid is { SignalCircuits: { } circuits, SignalCircuitCatalog: { } catalog }
        && catalog.Find(target) is { } device && _devices.Has(device) && circuits.Get(device).Interaction == CurrentInteractionState.Idle;

    /// <inheritdoc />
    public PromptReach? ReachOf(IPlayerChannelsContext player, ulong target) =>
        player.Raid is { SignalCircuits: { } circuits, SignalCircuitCatalog: { } catalog } && catalog.Find(target) is { } device
            ? PromptReach.Of(circuits.Dropzone(device).Box.Location, InteractionMovementParameters.StationaryPromptDistance)
            : null;

    /// <inheritdoc />
    public bool Knows(IPlayerChannelsContext player, ulong target) =>
        player.Raid is { SignalCircuits: not null, SignalCircuitCatalog: { } catalog } && catalog.Find(target) is not null;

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

    BunkerInteraction IHeldDevices<int>.Interaction(IPlayerChannelsContext player, int device) =>
        player.Raid.SignalCircuits!.Dropzone(device).Box.Interaction;

    bool IHeldDevices<int>.TryHold(IPlayerChannelsContext player, int device, double world) =>
        player.Raid.SignalCircuits!.Hold(device, player.Member.Id, world);

    bool IHeldDevices<int>.Holds(IPlayerChannelsContext player, int device) =>
        player.Raid.SignalCircuits!.Get(device).Hold?.Player == player.Member.Id;

    void IHeldDevices<int>.LetGo(IPlayerChannelsContext player) => player.Raid.SignalCircuits!.Release(player.Member.Id);

    bool IHeldDevices<int>.Ended(IPlayerChannelsContext player, int device, uint frame)
    {
        if (player.Raid.SignalCircuits!.Get(device).Progress <= _progressBefore)
        {
            return false;
        }

        Filled++;
        return true;
    }

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        if (player.Raid is not { SignalCircuits: { } circuits, SignalCircuitCatalog: { } catalog })
        {
            return;
        }

        for (int device = 0; device < circuits.Count; device++)
        {
            _devices.Service(sender, catalog, device, circuits.Get(device), circuits.Present(device) && player.LevelVisible(catalog.Cell(device)));
        }
    }
}
