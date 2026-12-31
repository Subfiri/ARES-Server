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
/// The mines that come up with buried loot as one player sees them, each on a channel of its own while it is near, and the
/// player's disarming of one: a hold that ends when they move.
/// </summary>
/// <param name="channels">The channels the mines share.</param>
internal sealed class PlayerBuriedMines(ChannelRange channels) : ITimedFamily, IHeldDevices<int>
{
    private SpawnedActorChannels<BuriedMineView> _mines = new(channels);

    // The player's disarming of a mine: when it is done, and the time of the newest input it was followed to (raid world time).
    private DeviceHold<int> _hold = new();
    private double _done;
    private double _followed;

    /// <summary>Mines this client has.</summary>
    public int Ready => _mines.Ready;

    /// <summary>Mines this player disarmed.</summary>
    public int Disarmed { get; private set; }

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerBuriedMines copy = (PlayerBuriedMines)MemberwiseClone();
        copy._mines = _mines.Copy();
        copy._hold = _hold.Copy();
        return copy;
    }

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel) => _mines.Failed(channel);

    /// <inheritdoc />
    public bool TryHandle(IPlayerChannelsContext player, InteractionRequest request, bool repeated, double now)
    {
        if (Find(player, request.Target) is not { } mine)
        {
            return false;
        }

        if (!repeated && (request.Request & PendulumInput.PressRequest) != 0 && Usable(player, request.Target))
        {
            _hold.Start(player, this, mine.Index, request, now);
        }

        return true;
    }

    /// <inheritdoc />
    public bool Usable(IPlayerChannelsContext player, ulong target) =>
        player.Phase == DeliveryPhase.Possessed && !_hold.Running && Find(player, target) is { Live: true, Hold: null } mine && _mines.Has(mine.Index);

    /// <inheritdoc />
    public PromptReach? ReachOf(IPlayerChannelsContext player, ulong target) => Find(player, target) is { } mine
        ? PromptReach.Of(player.Raid.BuriedMineBunches.Prompt(mine), InteractionMovementParameters.StationaryPromptDistance)
        : null;

    /// <inheritdoc />
    public bool Knows(IPlayerChannelsContext player, ulong target) => Find(player, target) is not null;

    /// <inheritdoc />
    public bool UsableWhileDowned(IPlayerChannelsContext player, ulong target) => false;

    /// <inheritdoc />
    public bool NeedsFreeHands(IPlayerChannelsContext player, ulong target) => Knows(player, target);

    /// <inheritdoc />
    public bool ShowsOthersUsing(IPlayerChannelsContext player, ulong target) => Find(player, target) is { } mine && _mines.Has(mine.Index);

    /// <inheritdoc />
    public bool HoldsFrames(IPlayerChannelsContext player) => _hold.Running;

    /// <inheritdoc />
    public InterruptionOutcome Interrupt(IPlayerChannelsContext player, ReliableSender sender, Interruption cause, double now) => _hold.LetGo(player, this);

    /// <inheritdoc />
    public void Release(IPlayerChannelsContext player) => _hold.LetGo(player, this);

    /// <inheritdoc />
    public void FollowInput(IPlayerChannelsContext player, double now)
    {
        _followed = player.Raid.WorldSeconds(now);
        _hold.Follow(player, this, now);
    }

    BunkerInteraction IHeldDevices<int>.Interaction(IPlayerChannelsContext player, int device) => player.Raid.BuriedMines.Mine!.Disarm;

    bool IHeldDevices<int>.TryHold(IPlayerChannelsContext player, int device, double world)
    {
        (_done, _followed) = (player.Raid.BuriedMines.Mine!.Disarm.EndsAt(world), world);
        return player.Raid.BuriedMines.Hold(device, player.Member.Id, world);
    }

    bool IHeldDevices<int>.Holds(IPlayerChannelsContext player, int device) => player.Raid.BuriedMines.All[device].Hold?.Player == player.Member.Id;

    bool IHeldDevices<int>.Lasted() => _followed >= _done;

    void IHeldDevices<int>.LetGo(IPlayerChannelsContext player) => player.Raid.BuriedMines.Release(player.Member.Id);

    // Fails for a mine that is not live any more.
    bool IHeldDevices<int>.Ended(IPlayerChannelsContext player, int device, uint frame)
    {
        bool disarmed = player.Raid.BuriedMines.Disarm(device, _followed);
        Disarmed += disarmed ? 1 : 0;
        return disarmed;
    }

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        RaidWorld raid = player.Raid;
        double world = raid.WorldSeconds(now);
        foreach (BuriedMine mine in raid.BuriedMines.All)
        {
            // A client keeps one it has.
            bool there = raid.BuriedMines.Present(mine.Index, world)
                && (_mines.HasChannel(mine.Index) || ArcRoutes.Distance(mine.Location, player.RelevancePosition) <= StepOnMineClasses.NetCullDistance);
            _mines.Service(sender, raid.BuriedMineBunches, mine.Index, there ? new BuriedMineView(mine.State, mine.Hold?.PressedAt) : null);
        }
    }

    private static BuriedMine? Find(IPlayerChannelsContext player, ulong target) =>
        player.Raid.BuriedMineBunches.IndexOf(target, interaction: true) is { } index ? player.Raid.BuriedMines.All[index] : null;
}
