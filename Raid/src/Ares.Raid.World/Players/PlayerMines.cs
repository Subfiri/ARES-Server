using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Players;

/// <summary>
/// The mines raiders put down as one player sees them, each on a channel of its own while it is near, and the player's
/// disarming of one: a hold that ends when they move. Who put a mine down may always disarm it, their squad never, and
/// others only with the skill for it.
/// </summary>
internal sealed class PlayerMines : ITimedFamily, IHeldDevices<int>
{
    private readonly ChannelRange _channels;
    private ActorChannelPool<MineLink> _links;
    private Dictionary<ulong, ReliableKey> _exports = [];
    private HashSet<int> _failed = [];
    private double _relevantAt;

    // The player's disarming of a mine: when it is done, and the time of the newest input it was followed to (raid world time).
    private DeviceHold<int> _hold = new();
    private double _done;
    private double _followed;

    /// <summary>Creates the mines of a connection that has none yet.</summary>
    /// <param name="channels">The channels the mines share.</param>
    public PlayerMines(ChannelRange channels)
    {
        _channels = channels;
        _links = new ActorChannelPool<MineLink>(channels);
    }

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerMines copy = (PlayerMines)MemberwiseClone();
        copy._links = _links.Copy();
        copy._exports = new Dictionary<ulong, ReliableKey>(_exports);
        copy._failed = [.. _failed];
        copy._hold = _hold.Copy();
        return copy;
    }

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel)
    {
        if (!_channels.Contains(channel))
        {
            return false;
        }

        foreach ((int mine, MineLink link) in _links)
        {
            if (link.Channel == channel)
            {
                _failed.Add(mine);
            }
        }

        return true;
    }

    /// <inheritdoc />
    public bool TryHandle(IPlayerChannelsContext player, InteractionRequest request, bool repeated, double now)
    {
        if (player.Raid.MineOf(request.Target, interaction: true) is not { } mine)
        {
            return false;
        }

        if (repeated || (request.Request & PendulumInput.PressRequest) == 0 || !Usable(player, request.Target))
        {
            return true;
        }

        _hold.Start(player, this, mine.Index, request, now);
        return true;
    }

    /// <inheritdoc />
    public bool Usable(IPlayerChannelsContext player, ulong target) =>
        player.Phase == DeliveryPhase.Possessed && !_hold.Running && player.Raid.MineOf(target, interaction: true) is { Interaction: CurrentInteractionState.Idle } mine
        && (mine.Trap is not { } trap || trap.ServerTriggers.Any(step => string.Equals(step.OptionalName, "OnDisarmed", StringComparison.Ordinal)))
        && _links.TryGet(mine.Index, out MineLink link) && link.Stage == ActorChannelStage.Open && !_failed.Contains(mine.Index)
        && MayDisarm(player, mine);

    /// <inheritdoc />
    public PromptReach? ReachOf(IPlayerChannelsContext player, ulong target) =>
        player.Raid.MineOf(target, interaction: true) is { } mine ? PromptReach.Of(Prompt(mine), InteractionMovementParameters.StationaryPromptDistance) : null;

    /// <inheritdoc />
    public bool Knows(IPlayerChannelsContext player, ulong target) => player.Raid.MineOf(target, interaction: true) is not null;

    /// <inheritdoc />
    public bool UsableWhileDowned(IPlayerChannelsContext player, ulong target) => false;

    /// <inheritdoc />
    public bool NeedsFreeHands(IPlayerChannelsContext player, ulong target) => Knows(player, target);

    /// <inheritdoc />
    public bool ShowsOthersUsing(IPlayerChannelsContext player, ulong target) =>
        player.Raid.MineOf(target, interaction: true) is { } mine && _links.TryGet(mine.Index, out MineLink link) && link.Stage == ActorChannelStage.Open;

    /// <inheritdoc />
    public bool HoldsFrames(IPlayerChannelsContext player) => _hold.Running;

    /// <inheritdoc />
    public InterruptionOutcome Interrupt(IPlayerChannelsContext player, ReliableSender sender, Interruption cause, double now) => _hold.LetGo(player, this);

    /// <inheritdoc />
    public void Release(IPlayerChannelsContext player) => _hold.LetGo(player, this);

    /// <inheritdoc />
    /// <remarks>The player goes on disarming a mine, which is done at the end of the hold. It stops when they move or the mine goes off.</remarks>
    public void FollowInput(IPlayerChannelsContext player, double now)
    {
        _followed = player.Raid.WorldSeconds(now);
        _hold.Follow(player, this, now);
    }

    BunkerInteraction IHeldDevices<int>.Interaction(IPlayerChannelsContext player, int device) => WorldMines.Disarming;

    bool IHeldDevices<int>.TryHold(IPlayerChannelsContext player, int device, double world)
    {
        (_done, _followed) = (WorldMines.Disarming.EndsAt(world), world);
        return player.Raid.Mines.Hold(device, player.Member.Id, world);
    }

    // Until the mine is disarmed or goes off.
    bool IHeldDevices<int>.Holds(IPlayerChannelsContext player, int device) => player.Raid.Mines.All[device].Hold?.Player == player.Member.Id;

    bool IHeldDevices<int>.Lasted() => _followed >= _done;

    void IHeldDevices<int>.LetGo(IPlayerChannelsContext player) => player.Raid.Mines.Release(player.Member.Id);

    // Fails for a mine that is not standing any more.
    bool IHeldDevices<int>.Ended(IPlayerChannelsContext player, int device, uint frame) => player.Raid.Disarm(device, player.Member.Id, _followed);

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        RaidWorld raid = player.Raid;
        if (raid.Mines.All.Count == 0)
        {
            return;
        }

        MineSteps steps = new(this, player, now);
        _links.Advance(sender, steps);
        if (now < _relevantAt)
        {
            return;
        }

        _relevantAt = now + PlayerChannels.LootRelevanceInterval;
        Start(player, sender);
        _links.Advance(sender, steps);
    }

    // Starts to give the client the mines near it that it does not have, the nearest first. When every channel is taken, one
    // that waits gets the channel of the farthest mine beyond it, once that is closed.
    private void Start(IPlayerChannelsContext player, ReliableSender sender)
    {
        RaidWorld raid = player.Raid;
        int closing = _links.Count(entry => entry.Value.Stage == ActorChannelStage.Closing);
        foreach (RaidMine mine in raid.Mines.Live.Select(index => raid.Mines.All[index]).Where(mine => Relevant(player, mine)).OrderBy(mine => Away(player, mine)))
        {
            if (_links.Contains(mine.Index) || _failed.Contains(mine.Index))
            {
                continue;
            }

            if (_links.FreeChannel() is not { } channel)
            {
                // A channel that closes already is for the nearest one that waits.
                if (closing > 0)
                {
                    closing--;
                    continue;
                }

                if (Farthest(player) is not { } farthest || Away(player, raid.Mines.All[farthest.Index]) <= Away(player, mine))
                {
                    return;
                }

                _links.Set(farthest.Index, Close(sender, farthest.Link, Bunches.Relevancy));
                continue;
            }

            // Each class goes once per client.
            ulong archetype = raid.MineBunches.Archetype(mine);
            if (!_exports.ContainsKey(archetype))
            {
                _exports[archetype] = sender.Queue(raid.MineBunches.ExportBunch(archetype));
            }

            _links.Set(mine.Index, new MineLink(ActorChannelStage.Exporting, channel, null));
        }
    }

    // The mine farthest from the player among those with an open channel.
    private (int Index, MineLink Link)? Farthest(IPlayerChannelsContext player)
    {
        KeyValuePair<int, MineLink>[] open = [.. _links.Where(entry => entry.Value.Stage == ActorChannelStage.Open)];
        if (open.Length == 0)
        {
            return null;
        }

        (int index, MineLink link) = open.MaxBy(entry => Away(player, player.Raid.Mines.All[entry.Key]));
        return (index, link);
    }

    private static MineLink Close(ReliableSender sender, MineLink link, int reason) =>
        link with { Stage = ActorChannelStage.Closing, Key = sender.Queue(Bunches.Close(link.Channel, reason)) };

    private static bool MayDisarm(IPlayerChannelsContext player, RaidMine mine) => mine.Owner.Id == player.Member.Id
        || (!player.Raid.AreFriends(mine.Owner.Id, player.Member.Id) && player.Member.Skills.Has(GameNames.SkillTags.MineDisarm));

    // Where the prompt that disarms a mine is.
    private static Vector3D Prompt(RaidMine mine)
    {
        Vector3D up = mine.Rotation.Rotate(new Vector3D(0, 0, JumpMines.InteractionHeight));
        return new Vector3D(mine.Location.X + up.X, mine.Location.Y + up.Y, mine.Location.Z + up.Z);
    }

    private static bool Relevant(IPlayerChannelsContext player, RaidMine mine) => Away(player, mine) <= player.Raid.GameData.Mines.CullDistance;

    private static double Away(IPlayerChannelsContext player, RaidMine mine) => ArcRoutes.Distance(mine.Location, player.RelevancePosition);

    // A mine's channel on this connection: its stage, the bunch it waits for, what the client knows of the mine and when a
    // flying mine's place last went (raid clock).
    private readonly record struct MineLink(ActorChannelStage Stage, int Channel, ReliableKey? Key) : IActorChannelLink
    {
        public bool OwnerNamed { get; init; }

        public MinePhase Shown { get; init; }

        public MineHold? Hold { get; init; }

        public double MovedAt { get; init; }
    }

    // What a mine's channel sends: its class is exported, the mine spawned and its components named; then its interaction and
    // what happens to it, until it is gone or far away.
    private readonly struct MineSteps(PlayerMines mines, IPlayerChannelsContext player, double now) : IActorChannelSteps<MineLink>
    {
        private MineBunches Bunch => player.Raid.MineBunches;

        public bool Waits(ReliableSender sender, int index, MineLink link) => link.Stage == ActorChannelStage.Exporting
            ? sender.Pending(mines._exports[Bunch.Archetype(Mine(index))])
            : link.Key is { } key && sender.Pending(key);

        public bool Abandons(int index, MineLink link) => link.Stage == ActorChannelStage.Exporting && Mine(index).Gone;

        public MineLink Spawn(ReliableSender sender, int index, MineLink link)
        {
            bool named = OwnerMapped(index);
            return link with
            {
                Stage = ActorChannelStage.Spawning,
                Key = sender.Queue(Bunch.OpenBunch(Mine(index), link.Channel, sender.NextSequence(link.Channel), named)),
                OwnerNamed = named,
            };
        }

        public MineLink Name(ReliableSender sender, int index, MineLink link) =>
            link with { Stage = ActorChannelStage.Naming, Key = sender.Queue(MineBunches.ComponentExportBunch(index)) };

        public MineLink Fill(ReliableSender sender, int index, MineLink link)
        {
            RaidMine mine = Mine(index);
            return link with
            {
                Stage = ActorChannelStage.Open,
                Key = sender.Queue(Bunch.InteractionBunch(mine, link.Channel)),
                Shown = MinePhase.Standing,
                Hold = mine.Hold,
            };
        }

        public MineLink Update(ReliableSender sender, int index, MineLink link, bool waiting)
        {
            RaidMine mine = Mine(index);
            if (mine.Gone)
            {
                // The game gives no reason for one that was disarmed: it only makes way for its item.
                if (mine.Phase != MinePhase.Disarmed)
                {
                    sender.Queue(Bunch.EndBunch(mine, link.Channel));
                }

                return Close(sender, link, Bunches.Destroyed);
            }

            if (!Relevant(player, mine))
            {
                return Close(sender, link, Bunches.Relevancy);
            }

            if (!link.OwnerNamed && OwnerMapped(index))
            {
                link = link with { OwnerNamed = true, Key = sender.Queue(Bunch.OwnerBunch(mine, link.Channel)) };
            }

            if (mine.Phase != link.Shown)
            {
                return Show(sender, mine, link) with { Hold = mine.Hold };
            }

            return mine.Hold == link.Hold ? Move(sender, mine, link)
                : link with { Hold = mine.Hold, Key = sender.Queue(Bunch.InteractionBunch(mine, link.Channel)) };
        }

        public void Closed(int index, MineLink link)
        {
            // It opens again once the player is near.
        }

        // Shows what a mine does now. One that flies already was set off before.
        private MineLink Show(ReliableSender sender, RaidMine mine, MineLink link)
        {
            ReliableKey? key = link.Shown == MinePhase.Standing ? ShowSetOff(sender, mine, link.Channel) : link.Key;
            return mine.Phase == MinePhase.Flying
                ? link with { Shown = mine.Phase, Key = sender.Queue(Bunch.JumpBunch(mine, link.Channel)), MovedAt = now }
                : link with { Shown = mine.Phase, Key = key };
        }

        private ReliableKey ShowSetOff(ReliableSender sender, RaidMine mine, int channel)
        {
            sender.Queue(Bunch.InteractionBunch(mine, channel));
            return sender.Queue(Bunch.TargetFoundBunch(channel));
        }

        // A lost movement does not matter: the next one follows.
        private MineLink Move(ReliableSender sender, RaidMine mine, MineLink link)
        {
            if (mine.Phase != MinePhase.Flying || now - link.MovedAt < JumpMines.MovementInterval)
            {
                return link;
            }

            sender.QueueUnreliable(Bunch.MovementBunch(mine, link.Channel), UnreliableContent.MissileFrame);
            return link with { MovedAt = now };
        }

        private RaidMine Mine(int index) => player.Raid.Mines.All[index];

        private bool OwnerMapped(int index) => player.Mapped(Mine(index).Owner.Pawn);
    }
}
