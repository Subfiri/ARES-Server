using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Players;

/// <summary>
/// The things of one kind that raiders put down, such as mines, as one player sees them: each on a channel of its own while it is
/// near, the nearest first. The player takes one back by a hold that ends when they move. One raider at a time can be at it.
/// </summary>
/// <typeparam name="TThing">The kind.</typeparam>
/// <typeparam name="TShown">What a client knows of one besides its place, its owner and its interaction.</typeparam>
/// <param name="channels">The channels they share.</param>
internal abstract class PlayerPutDown<TThing, TShown>(ChannelRange channels) : ITimedFamily, IHeldDevices<int>
    where TThing : class, IPutDown
    where TShown : struct
{
    private ActorChannelPool<Link> _links = new(channels);
    private Dictionary<ulong, ReliableKey> _exports = [];
    private HashSet<int> _failed = [];
    private DeviceHold<int> _hold = new();
    private double _relevantAt;

    // When the player's hold is done, and the time of the newest input it was followed to (raid world time).
    private double _done;
    private double _followed;

    /// <summary>Whether the raid ends a hold itself, not the player's input.</summary>
    protected virtual bool RaidEndsHold => false;

    /// <summary>Every one in the raid by index, also those that are gone.</summary>
    protected abstract IReadOnlyList<TThing> All(RaidWorld raid);

    /// <summary>Those that are not gone.</summary>
    protected abstract IEnumerable<TThing> Live(RaidWorld raid);

    /// <summary>What clients are sent about them.</summary>
    protected abstract IPutDownBunches<TThing> BunchesOf(RaidWorld raid);

    /// <summary>The one whose interaction a client names, if it can be taken back; null for another object.</summary>
    protected abstract TThing? Named(RaidWorld raid, ulong interaction);

    /// <summary>What a client knows of one that it was just sent.</summary>
    protected abstract TShown Shown(TThing thing);

    /// <summary>Sends what a client does not know yet of one that is not gone.</summary>
    /// <param name="raid">The raid.</param>
    /// <param name="sender">The connection's sender.</param>
    /// <param name="thing">The one.</param>
    /// <param name="link">Its channel.</param>
    /// <param name="waiting">Whether the client still has to confirm something on the channel.</param>
    /// <param name="now">Raid clock.</param>
    /// <returns>The channel, with what the client knows then.</returns>
    protected abstract Link Show(RaidWorld raid, ReliableSender sender, TThing thing, Link link, bool waiting, double now);

    /// <summary>Sends how one went, before its channel closes.</summary>
    /// <param name="raid">The raid.</param>
    /// <param name="sender">The connection's sender.</param>
    /// <param name="thing">The one.</param>
    /// <param name="link">Its channel.</param>
    protected abstract void ShowEnd(RaidWorld raid, ReliableSender sender, TThing thing, Link link);

    /// <summary>Whether the player may take one back.</summary>
    protected virtual bool MayTakeBack(IPlayerChannelsContext player, TThing thing) => true;

    /// <summary>The player starts to take one back. False when they can't.</summary>
    protected abstract bool TryHold(RaidWorld raid, int index, long player, double world);

    /// <summary>The player lets go of the one they were taking back.</summary>
    protected abstract void LetGo(RaidWorld raid, long player);

    /// <summary>The player's hold is over at a raid world time. Whether they took it back.</summary>
    protected abstract bool TakenBack(RaidWorld raid, int index, long player, double world);

    /// <summary>Another client shows the player's character at the interaction.</summary>
    public virtual bool ShowsOthersUsing(IPlayerChannelsContext player, ulong target) =>
        Named(player.Raid, target) is { } thing && _links.TryGet(thing.Index, out Link link) && link.Stage == ActorChannelStage.Open;

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerPutDown<TThing, TShown> copy = (PlayerPutDown<TThing, TShown>)MemberwiseClone();
        copy._links = _links.Copy();
        copy._exports = new Dictionary<ulong, ReliableKey>(_exports);
        copy._failed = [.. _failed];
        copy._hold = _hold.Copy();
        return copy;
    }

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel)
    {
        if (!channels.Contains(channel))
        {
            return false;
        }

        foreach ((int index, Link link) in _links)
        {
            if (link.Channel == channel)
            {
                _failed.Add(index);
            }
        }

        return true;
    }

    /// <inheritdoc />
    public bool TryHandle(IPlayerChannelsContext player, InteractionRequest request, bool repeated, double now)
    {
        if (Named(player.Raid, request.Target) is not { } thing)
        {
            return false;
        }

        if (!repeated && (request.Request & PendulumInput.PressRequest) != 0 && Usable(player, request.Target))
        {
            _hold.Start(player, this, thing.Index, request, now);
        }

        return true;
    }

    /// <inheritdoc />
    public bool Usable(IPlayerChannelsContext player, ulong target) =>
        player.Phase == DeliveryPhase.Possessed && !_hold.Running && Named(player.Raid, target) is { Interaction: CurrentInteractionState.Idle } thing
        && _links.TryGet(thing.Index, out Link link) && link.Stage == ActorChannelStage.Open && !_failed.Contains(thing.Index)
        && MayTakeBack(player, thing);

    /// <inheritdoc />
    public PromptReach? ReachOf(IPlayerChannelsContext player, ulong target) => Named(player.Raid, target) is { } thing
        ? PromptReach.Of((Double3.From(thing.Location) + Double3.From(thing.Rotation.Rotate(thing.Prompt))).ToVector3D(), InteractionMovementParameters.StationaryPromptDistance)
        : null;

    /// <inheritdoc />
    public bool Knows(IPlayerChannelsContext player, ulong target) => Named(player.Raid, target) is not null;

    /// <inheritdoc />
    public bool UsableWhileDowned(IPlayerChannelsContext player, ulong target) => false;

    /// <inheritdoc />
    public bool NeedsFreeHands(IPlayerChannelsContext player, ulong target) => Knows(player, target);

    /// <inheritdoc />
    public bool HoldsFrames(IPlayerChannelsContext player) => _hold.Running;

    /// <inheritdoc />
    public InterruptionOutcome Interrupt(IPlayerChannelsContext player, ReliableSender sender, Interruption cause, double now) => _hold.LetGo(player, this);

    /// <inheritdoc />
    public void Release(IPlayerChannelsContext player) => _hold.LetGo(player, this);

    /// <inheritdoc />
    /// <remarks>The player goes on taking it back, which is done at the end of the hold. It stops when they move or when it goes.</remarks>
    public void FollowInput(IPlayerChannelsContext player, double now)
    {
        _followed = player.Raid.WorldSeconds(now);
        _hold.Follow(player, this, now);
    }

    BunkerInteraction IHeldDevices<int>.Interaction(IPlayerChannelsContext player, int device) => All(player.Raid)[device].TakingBack!.Value;

    bool IHeldDevices<int>.TryHold(IPlayerChannelsContext player, int device, double world)
    {
        (_done, _followed) = (All(player.Raid)[device].TakingBack!.Value.EndsAt(world), world);
        return TryHold(player.Raid, device, player.Member.Id, world);
    }

    bool IHeldDevices<int>.Holds(IPlayerChannelsContext player, int device) => All(player.Raid)[device].Hold?.Player == player.Member.Id;

    bool IHeldDevices<int>.Lasted() => !RaidEndsHold && _followed >= _done;

    void IHeldDevices<int>.LetGo(IPlayerChannelsContext player) => LetGo(player.Raid, player.Member.Id);

    bool IHeldDevices<int>.Ended(IPlayerChannelsContext player, int device, uint frame) => TakenBack(player.Raid, device, player.Member.Id, _followed);

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        if (All(player.Raid).Count == 0)
        {
            return;
        }

        Steps steps = new(this, player, now);
        _links.Advance(sender, steps);
        if (now < _relevantAt)
        {
            return;
        }

        _relevantAt = now + PlayerChannels.LootRelevanceInterval;
        Start(player, sender);
        _links.Advance(sender, steps);
    }

    // Starts to give the client those near it that it does not have, the nearest first. When every channel is taken, one that
    // waits gets the channel of the farthest beyond it, once that is closed.
    private void Start(IPlayerChannelsContext player, ReliableSender sender)
    {
        IPutDownBunches<TThing> bunches = BunchesOf(player.Raid);
        int closing = _links.Count(entry => entry.Value.Stage == ActorChannelStage.Closing);
        foreach (TThing thing in Live(player.Raid).Where(thing => Relevant(player, thing)).OrderBy(thing => Away(player, thing)))
        {
            if (_links.Contains(thing.Index) || _failed.Contains(thing.Index))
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

                if (Farthest(player) is not { } farthest || Away(player, All(player.Raid)[farthest.Index]) <= Away(player, thing))
                {
                    return;
                }

                _links.Set(farthest.Index, Close(sender, farthest.Link, Bunches.Relevancy));
                continue;
            }

            // Each class goes once per client.
            ulong archetype = bunches.Archetype(thing);
            if (!_exports.ContainsKey(archetype))
            {
                _exports[archetype] = sender.Queue(bunches.ExportBunch(archetype));
            }

            _links.Set(thing.Index, new Link(ActorChannelStage.Exporting, channel, null));
        }
    }

    // The one farthest from the player among those with an open channel.
    private (int Index, Link Link)? Farthest(IPlayerChannelsContext player)
    {
        KeyValuePair<int, Link>[] open = [.. _links.Where(entry => entry.Value.Stage == ActorChannelStage.Open)];
        if (open.Length == 0)
        {
            return null;
        }

        (int index, Link link) = open.MaxBy(entry => Away(player, All(player.Raid)[entry.Key]));
        return (index, link);
    }

    private static Link Close(ReliableSender sender, Link link, int reason) =>
        link with { Stage = ActorChannelStage.Closing, Key = sender.Queue(Bunches.Close(link.Channel, reason)) };

    private static bool Relevant(IPlayerChannelsContext player, TThing thing) => Away(player, thing) <= player.Raid.GameData.Mines.CullDistance;

    private static double Away(IPlayerChannelsContext player, TThing thing) => ArcRoutes.Distance(thing.Location, player.RelevancePosition);

    /// <summary>Shows the interaction of one when it is not as the client knows it.</summary>
    protected Link WithInteraction(RaidWorld raid, ReliableSender sender, TThing thing, Link link) =>
        thing.TakingBack is null || link.Interaction == (thing.Interaction, thing.Hold)
            ? link
            : link with { Interaction = (thing.Interaction, thing.Hold), Key = sender.Queue(BunchesOf(raid).InteractionBunch(thing, link.Channel)) };

    /// <summary>The channel of one on this connection: its stage, the bunch it waits for and what the client knows of it.</summary>
    protected readonly record struct Link(ActorChannelStage Stage, int Channel, ReliableKey? Key) : IActorChannelLink
    {
        /// <summary>Whether the client knows who put it down.</summary>
        public bool OwnerNamed { get; init; }

        /// <summary>The interaction as the client knows it: its state and who is at it. Null while it knows nothing of it.</summary>
        public (CurrentInteractionState State, TakeBackHold? Hold)? Interaction { get; init; }

        /// <summary>What else the client knows of it.</summary>
        public TShown Shown { get; init; }
    }

    // What a channel sends: the class is exported, the thing spawned and its components named; then its interaction and what
    // happens to it, until it is gone or far away.
    private readonly struct Steps(PlayerPutDown<TThing, TShown> family, IPlayerChannelsContext player, double now) : IActorChannelSteps<Link>
    {
        private IPutDownBunches<TThing> Sent => family.BunchesOf(player.Raid);

        public bool Waits(ReliableSender sender, int index, Link link) => link.Stage == ActorChannelStage.Exporting
            ? sender.Pending(family._exports[Sent.Archetype(Thing(index))])
            : link.Key is { } key && sender.Pending(key);

        public bool Abandons(int index, Link link) => link.Stage == ActorChannelStage.Exporting && Thing(index).Gone;

        public Link Spawn(ReliableSender sender, int index, Link link)
        {
            TThing thing = Thing(index);
            bool named = OwnerMapped(thing);
            return link with
            {
                Stage = ActorChannelStage.Spawning,
                Key = sender.Queue(Sent.OpenBunch(thing, link.Channel, sender.NextSequence(link.Channel), named)),
                OwnerNamed = named,
                Shown = family.Shown(thing),
            };
        }

        // The client is told about no component by name of one that nobody can take back.
        public Link Name(ReliableSender sender, int index, Link link)
        {
            TThing thing = Thing(index);
            return link with { Stage = ActorChannelStage.Naming, Key = thing.TakingBack is null ? null : sender.Queue(Sent.ComponentBunch(thing)) };
        }

        public Link Fill(ReliableSender sender, int index, Link link) =>
            family.WithInteraction(player.Raid, sender, Thing(index), link with { Stage = ActorChannelStage.Open });

        public Link Update(ReliableSender sender, int index, Link link, bool waiting)
        {
            TThing thing = Thing(index);
            if (thing.Gone)
            {
                family.ShowEnd(player.Raid, sender, thing, link);
                return Close(sender, link, Bunches.Destroyed);
            }

            if (!Relevant(player, thing))
            {
                return Close(sender, link, Bunches.Relevancy);
            }

            if (!link.OwnerNamed && OwnerMapped(thing))
            {
                link = link with { OwnerNamed = true, Key = sender.Queue(Sent.OwnerBunch(thing, link.Channel)) };
            }

            return family.Show(player.Raid, sender, thing, family.WithInteraction(player.Raid, sender, thing, link), waiting, now);
        }

        public void Closed(int index, Link link)
        {
            // It opens again once the player is near.
        }

        private TThing Thing(int index) => family.All(player.Raid)[index];

        private bool OwnerMapped(TThing thing) => player.Mapped(thing.Owner.Pawn);
    }
}
