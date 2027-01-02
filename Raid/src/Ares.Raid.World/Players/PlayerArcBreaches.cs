using Ares.Raid.Transport;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Movement;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Players;

/// <summary>
/// The ARCs one player can breach (<see cref="WorldArcs.BreachOf"/>), and the one they do (<see cref="DeviceHold{TDevice}"/>).
/// What their client sees of it goes over the ARC's own channel (<see cref="PlayerArcs"/>).
/// </summary>
internal sealed class PlayerArcBreaches : ITimedFamily, IHeldDevices<int>
{
    private DeviceHold<int> _hold = new();

    /// <inheritdoc />
    public bool HoldsFrames(IPlayerChannelsContext player) => _hold.Running;

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerArcBreaches copy = (PlayerArcBreaches)MemberwiseClone();
        copy._hold = _hold.Copy();
        return copy;
    }

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel) => false;

    /// <inheritdoc />
    public bool TryHandle(IPlayerChannelsContext player, InteractionRequest request, bool repeated, double now)
    {
        if (player.Raid.Arcs.ByBreach(request.Target) is not { } arc)
        {
            return false;
        }

        if (!repeated && (request.Request & PendulumInput.PressRequest) != 0 && !player.InteractionRunning && Usable(player, request.Target))
        {
            _hold.Start(player, this, arc.Index, request, now);
        }

        return true;
    }

    /// <inheritdoc />
    public bool Usable(IPlayerChannelsContext player, ulong target) =>
        player.Phase == DeliveryPhase.Possessed && player.Raid.Arcs.ByBreach(target) is { } arc && player.HasArc(arc.Index)
        && (player.Raid.Arcs.HoldsBreach(arc, player.Member.Id) || player.Raid.Arcs.Breachable(arc));

    /// <inheritdoc />
    public PromptReach? ReachOf(IPlayerChannelsContext player, ulong target)
    {
        ArgumentNullException.ThrowIfNull(player);
        return player.Raid.Arcs.ByBreach(target) is { } arc ? PromptReach.Of(player.Raid.Arcs.BreachPlace(arc), InteractionMovementParameters.StationaryPromptDistance) : null;
    }

    /// <inheritdoc />
    public bool Knows(IPlayerChannelsContext player, ulong target) => player.Raid.Arcs.ByBreach(target) is not null;

    /// <inheritdoc />
    public bool UsableWhileDowned(IPlayerChannelsContext player, ulong target) => false;

    /// <inheritdoc />
    public bool NeedsFreeHands(IPlayerChannelsContext player, ulong target) => Knows(player, target);

    /// <inheritdoc />
    public bool ShowsOthersUsing(IPlayerChannelsContext player, ulong target) =>
        player.Raid.Arcs.ByBreach(target) is { } arc && player.HasArc(arc.Index);

    /// <inheritdoc />
    public void FollowInput(IPlayerChannelsContext player, double now) => _hold.Follow(player, this, now);

    /// <inheritdoc />
    public void Release(IPlayerChannelsContext player) => _hold.LetGo(player, this);

    /// <inheritdoc />
    public InterruptionOutcome Interrupt(IPlayerChannelsContext player, ReliableSender sender, Interruption cause, double now) => _hold.LetGo(player, this);

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
    }

    /// <inheritdoc />
    BunkerInteraction IHeldDevices<int>.Interaction(IPlayerChannelsContext player, int device)
    {
        WorldArcs arcs = player.Raid.Arcs;
        BunkerInteraction interaction = arcs.BreachOf(arcs.All[device])!.Interaction;
        return interaction with { HoldSeconds = SkilledCharacter.BreachSeconds(player.Member.Skills, interaction.HoldSeconds) };
    }

    /// <inheritdoc />
    bool IHeldDevices<int>.DrawsTool() => true;

    /// <inheritdoc />
    bool IHeldDevices<int>.TryHold(IPlayerChannelsContext player, int device, double world)
    {
        BunkerInteraction interaction = ((IHeldDevices<int>)this).Interaction(player, device);
        return player.Raid.Arcs.TryBreach(player.Raid.Arcs.All[device], player.Member.Id, interaction.HoldStartsAt(world), interaction.EndsAt(world));
    }

    /// <inheritdoc />
    bool IHeldDevices<int>.Holds(IPlayerChannelsContext player, int device) => player.Raid.Arcs.HoldsBreach(player.Raid.Arcs.All[device], player.Member.Id);

    /// <inheritdoc />
    void IHeldDevices<int>.LetGo(IPlayerChannelsContext player) => player.Raid.Arcs.ReleaseBreach(player.Member.Id);

    /// <inheritdoc />
    /// <remarks>An ARC that died or took off before the player was through ends the breach without success.</remarks>
    bool IHeldDevices<int>.Ended(IPlayerChannelsContext player, int device, uint frame) => player.Raid.Arcs.BreachedBy(player.Raid.Arcs.All[device], player.Member.Id);
}
