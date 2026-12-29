using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Players;

/// <summary>
/// The map's signal drop zones and relays as one player sees them while the client has their level, the raid's signal buttons
/// once the player came near, and the player's use of them: they insert a carried object into a drop zone or press a button.
/// </summary>
internal sealed class PlayerSignalCircuits : ITimedFamily, IHeldDevices<int>
{
    private readonly ChannelRange _channels;
    private PlacedDeviceChannels<SignalDevice> _devices;

    // The buttons by device index. Each keeps its channel once it has one: a map has only a few.
    private ActorChannelPool<ButtonLink> _buttons;
    private HashSet<int> _failedButtons = [];
    private DeviceHold<int> _hold = new();
    private int _progressBefore;

    /// <summary>Creates the signal circuits of a connection that has none of them yet.</summary>
    /// <param name="channels">The channels, one for each device.</param>
    /// <param name="placed">Number of devices the map places itself, whose channels come first.</param>
    public PlayerSignalCircuits(ChannelRange channels, int placed)
    {
        _channels = new ChannelRange(channels.Channel(placed), channels.Count - placed);
        _devices = new PlacedDeviceChannels<SignalDevice>(channels with { Count = placed });
        _buttons = new ActorChannelPool<ButtonLink>(_channels);
    }

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerSignalCircuits copy = (PlayerSignalCircuits)MemberwiseClone();
        copy._devices = _devices.Copy();
        copy._buttons = _buttons.Copy();
        copy._failedButtons = [.. _failedButtons];
        copy._hold = _hold.Copy();
        return copy;
    }

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel)
    {
        if (!_channels.Contains(channel))
        {
            return _devices.Failed(channel);
        }

        _failedButtons.UnionWith(_buttons.Where(button => button.Value.Channel == channel).Select(button => button.Key));
        return true;
    }

    /// <inheritdoc />
    public bool TryHandle(IPlayerChannelsContext player, InteractionRequest request, bool repeated, double now)
    {
        if (player.Raid is not { SignalCircuits: not null, SignalCircuitCatalog: { } catalog } raid || catalog.Find(request.Target) is not { } device)
        {
            return false;
        }

        if (repeated || (request.Request & PendulumInput.PressRequest) == 0 || !Usable(player, request.Target)
            || !(raid.SignalCircuits.IsButton(device) || raid.CarriesForSignalDropzone(player.Member.Id, device)))
        {
            return true;
        }

        _progressBefore = raid.SignalCircuits.Get(device).Progress;
        _hold.Start(player, this, device, request, now);
        return true;
    }

    /// <inheritdoc />
    public bool Usable(IPlayerChannelsContext player, ulong target) =>
        player.Phase == DeliveryPhase.Possessed && !_hold.Running && player.Raid is { SignalCircuits: { } circuits, SignalCircuitCatalog: { } catalog }
        && catalog.Find(target) is { } device && Has(device) && circuits.Get(device).Interaction == CurrentInteractionState.Idle;

    /// <inheritdoc />
    public PromptReach? ReachOf(IPlayerChannelsContext player, ulong target) =>
        player.Raid is { SignalCircuits: { } circuits, SignalCircuitCatalog: { } catalog } && catalog.Find(target) is { } device
            ? PromptReach.Of(circuits.Prompt(device), InteractionMovementParameters.StationaryPromptDistance)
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
        player.Raid.SignalCircuits!.Interaction(device);

    bool IHeldDevices<int>.TryHold(IPlayerChannelsContext player, int device, double world) =>
        player.Raid.SignalCircuits!.Hold(device, player.Member.Id, world);

    bool IHeldDevices<int>.Holds(IPlayerChannelsContext player, int device) =>
        player.Raid.SignalCircuits!.Get(device).Hold?.Player == player.Member.Id;

    void IHeldDevices<int>.LetGo(IPlayerChannelsContext player) => player.Raid.SignalCircuits!.Release(player.Member.Id);

    bool IHeldDevices<int>.Ended(IPlayerChannelsContext player, int device, uint frame) =>
        player.Raid.SignalCircuits!.Get(device).Progress > _progressBefore;

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        if (player.Raid is not { SignalCircuits: { } circuits, SignalCircuitCatalog: { } catalog })
        {
            return;
        }

        for (int device = 0; device < circuits.PlacedCount; device++)
        {
            _devices.Service(sender, catalog, device, circuits.Get(device), circuits.Present(device) && player.LevelVisible(catalog.Cell(device)));
        }

        for (int device = circuits.PlacedCount; device < circuits.Count; device++)
        {
            if (!_buttons.Contains(device) && circuits.Present(device)
                && ArcRoutes.Distance(circuits.ButtonPlace(device).Location, player.RelevancePosition) <= SignalCircuitClasses.ButtonCullDistance
                && _buttons.FreeChannel() is { } channel)
            {
                _buttons.Set(device, new ButtonLink(ActorChannelStage.Exporting, channel, sender.Queue(catalog.ButtonExportBunch(device)), default));
            }
        }

        _buttons.Advance(sender, new ButtonSteps(this, circuits, catalog));
    }

    private bool Has(int device) => _devices.Has(device)
        || (!_failedButtons.Contains(device) && _buttons.TryGet(device, out ButtonLink link) && link.Stage == ActorChannelStage.Open);

    // A button's channel on this connection: its stage, the bunch it waits for and the state the client got.
    private readonly record struct ButtonLink(ActorChannelStage Stage, int Channel, ReliableKey? Key, SignalDevice Shown) : IActorChannelLink;

    // What a button's channel sends: the actor, the names of its components, their state and every later change of it.
    private readonly struct ButtonSteps(PlayerSignalCircuits owner, SignalCircuitStates circuits, SignalCircuitCatalog catalog) : IActorChannelSteps<ButtonLink>
    {
        public bool Waits(ReliableSender sender, int index, ButtonLink link) => owner._failedButtons.Contains(index) || (link.Key is { } key && sender.Pending(key));

        public bool Abandons(int index, ButtonLink link) => false;

        public ButtonLink Spawn(ReliableSender sender, int index, ButtonLink link) => link with
        {
            Stage = ActorChannelStage.Spawning,
            Key = sender.Queue(catalog.ButtonOpenBunch(index, circuits.ButtonPlace(index), link.Channel, sender.NextSequence(link.Channel))),
        };

        public ButtonLink Name(ReliableSender sender, int index, ButtonLink link) =>
            link with { Stage = ActorChannelStage.Naming, Key = sender.Queue(SignalCircuitCatalog.ButtonComponentExportBunch(index)) };

        public ButtonLink Fill(ReliableSender sender, int index, ButtonLink link) => Send(sender, index, link);

        public ButtonLink Update(ReliableSender sender, int index, ButtonLink link, bool waiting) =>
            owner._failedButtons.Contains(index) || link.Shown == circuits.Get(index) ? link : Send(sender, index, link);

        public void Closed(int index, ButtonLink link)
        {
        }

        private ButtonLink Send(ReliableSender sender, int index, ButtonLink link)
        {
            SignalDevice state = circuits.Get(index);
            return link with { Stage = ActorChannelStage.Open, Key = sender.Queue(catalog.ButtonStateBunch(index, link.Channel, state)), Shown = state };
        }
    }
}
