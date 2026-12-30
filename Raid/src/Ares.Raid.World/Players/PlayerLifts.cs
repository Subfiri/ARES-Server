using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Players;

/// <summary>
/// The map's lifts as one player sees them while the client has their level, and the player's use of a button. The client
/// moves a lift on its own, and what its player stands on with it.
/// </summary>
internal sealed class PlayerLifts : ITimedFamily, IHeldDevices<LiftButtonId>
{
    private readonly LiftStates? _states;
    private readonly LiftCatalog? _catalog;
    private PlacedDeviceChannels<LiftView> _lifts;
    private DeviceHold<LiftButtonId> _hold = new();

    /// <summary>Creates the lifts of a connection that has none of them yet.</summary>
    /// <param name="lifts">The channels of the lifts; none in a raid without any.</param>
    /// <param name="states">The raid's lifts, or null in a raid without any.</param>
    /// <param name="catalog">How clients get them, or null on a map without any.</param>
    public PlayerLifts(ChannelRange lifts, LiftStates? states, LiftCatalog? catalog)
    {
        _states = states;
        _catalog = catalog;
        _lifts = new PlacedDeviceChannels<LiftView>(lifts);
    }

    /// <summary>Lifts whose state this client has.</summary>
    public int Ready => _lifts.Ready;

    /// <summary>Buttons this player pressed.</summary>
    public int Pressed { get; private set; }

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerLifts copy = (PlayerLifts)MemberwiseClone();
        copy._lifts = _lifts.Copy();
        copy._hold = _hold.Copy();
        return copy;
    }

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel) => _lifts.Failed(channel);

    /// <inheritdoc />
    public bool TryHandle(IPlayerChannelsContext player, InteractionRequest request, bool repeated, double now)
    {
        if (Find(request.Target) is not { } button)
        {
            return false;
        }

        if (!repeated && (request.Request & PendulumInput.PressRequest) != 0 && Usable(player, request.Target))
        {
            _hold.Start(player, this, button, request, now);
        }

        return true;
    }

    /// <inheritdoc />
    public bool Usable(IPlayerChannelsContext player, ulong target) =>
        player.Phase == DeliveryPhase.Possessed && !_hold.Running && Find(target) is { } button && _lifts.Has(button.Lift)
        && _states!.Button(button).Interaction == CurrentInteractionState.Idle;

    /// <inheritdoc />
    public PromptReach? ReachOf(IPlayerChannelsContext player, ulong target) =>
        Find(target) is { } button ? PromptReach.Of(Prompt(button, player.InputPosition), InteractionMovementParameters.StationaryPromptDistance) : null;

    /// <inheritdoc />
    public bool Knows(IPlayerChannelsContext player, ulong target) => Find(target) is not null;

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

    BunkerInteraction IHeldDevices<LiftButtonId>.Interaction(IPlayerChannelsContext player, LiftButtonId device) => _states!.Placed(device).Interaction;

    bool IHeldDevices<LiftButtonId>.TryHold(IPlayerChannelsContext player, LiftButtonId device, double world) => _states!.Hold(device, player.Member.Id, world);

    bool IHeldDevices<LiftButtonId>.Holds(IPlayerChannelsContext player, LiftButtonId device) => _states!.Button(device).Hold?.Player == player.Member.Id;

    void IHeldDevices<LiftButtonId>.LetGo(IPlayerChannelsContext player) => _states!.Release(player.Member.Id);

    bool IHeldDevices<LiftButtonId>.Ended(IPlayerChannelsContext player, LiftButtonId device, uint frame)
    {
        if (!_states!.HasPressed(device, player.Member.Id))
        {
            return false;
        }

        Pressed++;
        return true;
    }

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        if (_states is null || _catalog is null)
        {
            return;
        }

        for (int lift = 0; lift < _states.Lifts.Length; lift++)
        {
            _lifts.Service(sender, _catalog, lift, _states.Get(lift).View, _states.Present(lift) && player.LevelVisible(_catalog.Cell(lift)));
        }
    }

    private LiftButtonId? Find(ulong target) => _states is null ? null : _catalog?.Find(target);

    // Where the prompt of a button is. That of a moving lift is somewhere between its two places, and counts as level with the
    // player as far as it can be: each client has the lift where its own clock says.
    private Vector3D Prompt(LiftButtonId button, Vector3D? feet)
    {
        LiftButton placed = _states!.Placed(button);
        return _states.Get(button.Lift).Platform switch
        {
            { Moves: true } when feet is { } at => placed.Lowered with { Z = Math.Clamp(at.Z, Math.Min(placed.Lowered.Z, placed.Raised.Z), Math.Max(placed.Lowered.Z, placed.Raised.Z)) },
            { State: MovablePlatformState.End } => placed.Raised,
            _ => placed.Lowered,
        };
    }
}
