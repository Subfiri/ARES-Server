using Ares.Raid.Transport;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

/// <summary>
/// The raid's ARCs as one player sees them: each ARC relevant to the player is delivered on its own channel, which
/// stays open while the ARC is relevant and closes when it is despawned or out of range. The nearest ARCs get channels
/// first; with every channel taken, the farthest delivered ARC gives its channel up to one well nearer. A flying ARC's movement, and
/// any change of its damage table or debris list, follows as blackboard frames (<see cref="ArcFrames"/>). An ARC's death
/// goes as one reliable bunch once its frame's search interaction is named (<see cref="WorldArcs.DeathBunch"/>); its
/// wreck's frames follow until it comes to rest, its search interaction following it. A searched part that breaks off an
/// ARC that lives on goes the same way (<see cref="WorldArcs.LostPartsBunch"/>). A wreck that comes into range
/// again is opened as it was just before its death (<see cref="WorldArcs.OpenState"/>) and dies at once. An ARC's target
/// is named to the client before the first frame that names it. An ARC's weapon fire goes to the clients that have its
/// channel as calls on its capability service (<see cref="ArcCapabilityService"/>); its bullets and their impacts go to every
/// client near enough, on its controller's bullet proxy.
/// </summary>
internal sealed partial class PlayerArcs : ILootingFamily
{
    // Most unconfirmed frames kept per ARC; older ones are forgotten.
    private const int MaxFramesInFlight = 32;

    // Seconds between moves of a wreck's search interaction while the wreck moves.
    private const double WreckMoveInterval = 0.3;

    // Least move of a wreck that moves its search interaction, in centimetres.
    private const double WreckMoveDistance = 1;

    // How much nearer (cm) a relevant ARC without a channel must be than the farthest delivered one to take its channel.
    private const double EvictionMargin = 5000;

    private static readonly IReadOnlyDictionary<int, PendulumSlot> s_noBaseline = new Dictionary<int, PendulumSlot>();

    private readonly ChannelRange _channels;

    // The channels that carry ARCs for this client; an ARC holds one while the client has it.
    private ActorChannelPool<ArcLink> _links;
    private Dictionary<ulong, ReliableKey> _exports = [];
    private Dictionary<int, ActorChannelStage> _failed = [];
    private double _relevantAt;
    private int _framesSent;
    private int _framesConfirmed;

    /// <summary>Creates the ARCs of a connection that has none yet.</summary>
    /// <param name="channels">The channels the ARCs share.</param>
    public PlayerArcs(ChannelRange channels)
    {
        _channels = channels;
        _links = new ActorChannelPool<ArcLink>(channels);
    }

    /// <summary>ARCs whose actor and ability system this client has.</summary>
    public int Ready => _links.Count(entry => entry.Value.Stage == ActorChannelStage.Open);

    /// <summary>Blackboard frames sent to this client after the ARCs' first ones, and how many of them it confirmed.</summary>
    public (int Sent, int Confirmed) Frames => (_framesSent, _framesConfirmed);

    /// <summary>ARC channels open now (or on the way).</summary>
    public int ChannelsInUse => _links.Count;

    /// <summary>ARCs whose channel the client refused, as index@stage.</summary>
    public IReadOnlyList<string> Failures => [.. _failed.OrderBy(entry => entry.Key).Select(entry => $"{entry.Key}@{entry.Value}")];

    /// <summary>Whether this client has an ARC.</summary>
    /// <param name="arc">ARC index.</param>
    /// <returns>True from the ability system's content until the channel closes.</returns>
    public bool Has(int arc) => _links.TryGet(arc, out ArcLink link) && link.Stage == ActorChannelStage.Open;

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerArcs copy = (PlayerArcs)MemberwiseClone();
        copy._links = _links.Copy();
        copy._exports = new Dictionary<ulong, ReliableKey>(_exports);
        copy._failed = new Dictionary<int, ActorChannelStage>(_failed);
        copy._wrecks = _wrecks.Copy();
        CopyShots(copy);
        return copy;
    }

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel)
    {
        if (!_channels.Contains(channel))
        {
            return false;
        }

        foreach ((int arc, ArcLink link) in _links)
        {
            if (link.Channel == channel)
            {
                _failed.TryAdd(arc, link.Stage);
            }
        }

        return true;
    }

    /// <inheritdoc />
    public bool TryHandle(IPlayerChannelsContext player, InteractionRequest request, bool repeated, double now)
    {
        if (Wreck(player, request.Target, logIgnored: !repeated && (request.Request & PendulumInput.PressRequest) != 0) is not { } wreck)
        {
            return false;
        }

        _wrecks.Press(player, wreck.Arc, wreck.Part, request, repeated);
        return true;
    }

    /// <inheritdoc />
    public bool Usable(IPlayerChannelsContext player, ulong target) => Wreck(player, target) is not null;

    /// <inheritdoc />
    public bool Knows(IPlayerChannelsContext player, ulong target) => player.Raid.Arcs.ByWreckInteraction(target) is not null;

    /// <inheritdoc />
    public bool UsableWhileDowned(IPlayerChannelsContext player, ulong target) => false;

    /// <inheritdoc />
    public bool NeedsFreeHands(IPlayerChannelsContext player, ulong target) => Knows(player, target);

    /// <inheritdoc />
    public bool ShowsOthersUsing(IPlayerChannelsContext player, ulong target) => Usable(player, target);

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        RaidWorld raid = player.Raid;
        _links.Advance(sender, new ArcSteps(this, player, now));
        ServiceWrecks(player, sender, now);
        ServiceShots(player, sender);
        if (now < _relevantAt)
        {
            return;
        }

        _relevantAt = now + PlayerChannels.LootRelevanceInterval;
        WorldArcs arcs = raid.Arcs;
        Vector3D eye = player.RelevancePosition;
        // The relevant ARCs this client lacks, nearest first: with too few channels free, the nearest get them. A wreck left
        // empty is about to go.
        IEnumerable<(WorldArc Arc, double Distance)> wanted = arcs.All
            .Where(arc => !_links.Contains(arc.Index) && !_failed.ContainsKey(arc.Index) && arcs.Relevant(arc, eye) && !arcs.WreckEmptied(arc))
            .Select(arc => (Arc: arc, Distance: ArcRoutes.Distance(arcs.Pose(arc).Location, eye)))
            .OrderBy(candidate => candidate.Distance);
        foreach ((WorldArc arc, double distance) in wanted)
        {
            if (_links.FreeChannel() is not { } channel)
            {
                Evict(arcs, eye, distance);
                break;
            }

            // The class default and the attribute set classes go once per client.
            ulong[] missing = [.. arcs.Roots(arc).Where(root => !_exports.ContainsKey(root))];
            if (missing.Length > 0)
            {
                ReliableKey key = sender.Queue(arcs.ExportBunch(missing));
                foreach (ulong root in missing)
                {
                    _exports[root] = key;
                }
            }

            _links.Set(arc.Index, new ArcLink(ActorChannelStage.Exporting, channel, null));
        }

        _links.Advance(sender, new ArcSteps(this, player, now));
    }

    // Every channel is taken while a relevant ARC this near lacks one: the farthest open ARC gives up its channel (closed
    // as no longer relevant, freed once the client has the close) when it lies more than the eviction margin farther, so
    // ARCs about as far apart do not trade channels back and forth. One closes at a time.
    private void Evict(WorldArcs arcs, Vector3D eye, double nearest)
    {
        if (_links.Any(entry => entry.Value is { Stage: ActorChannelStage.Closing } or { Evicted: true }))
        {
            return;
        }

        (int Arc, ArcLink Link, double Distance)? farthest = null;
        foreach ((int index, ArcLink link) in _links)
        {
            double distance = ArcRoutes.Distance(arcs.Pose(arcs.All[index]).Location, eye);
            if (link.Stage == ActorChannelStage.Open && !(distance <= farthest?.Distance))
            {
                farthest = (index, link, distance);
            }
        }

        if (farthest is { } evicted && evicted.Distance - nearest > EvictionMargin)
        {
            _links.Set(evicted.Arc, evicted.Link with { Evicted = true });
        }
    }

    // Whether this client can resolve an ARC's target: the target's component is named to it and it has the names. The first
    // time, the names are queued and the frames wait for them. A target that is neither a player's nor a lure's goes as it is.
    private bool TargetNamed(IPlayerChannelsContext player, ReliableSender sender, ulong target)
    {
        if (target == 0)
        {
            return true;
        }

        if (_exports.TryGetValue(target, out ReliableKey key))
        {
            return !sender.Pending(key);
        }

        if ((player.Raid.State.FindAiTarget(target)?.Pawn ?? player.Raid.LureTargeted(target)) is not { } targeted)
        {
            return true;
        }

        _exports[target] = sender.Queue(Bunches.Exports(WorldState.AiTargetExports(targeted, target), [target]));
        return false;
    }

    // An ARC's channel on this connection: its stage and the bunch it waits for, then its blackboard frames: the
    // number of the last one sent and when, the newest one the client confirmed (number and state; no state while a
    // reset is on its way), and the frames whose delivery is not known yet. Once the ARC is dead: whether its search
    // interactions are named and its death sent. Once it is dead or lost a part: which of its searched parts have their search
    // interaction named and the last bunch that did so, and the last move of these interactions (its bunch and when).
    // Evicted: it gives its channel up to a nearer ARC at its next update. FireCursor: the position in its fire log up to
    // which the client has its calls. StartSentAt: when it was last sent a start of one of its weapons.
    private readonly record struct ArcLink(ActorChannelStage Stage, int Channel, ReliableKey? Key) : IActorChannelLink
    {
        public uint Sent { get; init; }

        public double SentAt { get; init; }

        public uint Baseline { get; init; }

        public IReadOnlyDictionary<int, PendulumSlot>? State { get; init; }

        public ArcFrame[] InFlight { get; init; } = [];

        public bool WreckNamed { get; init; }

        public bool Evicted { get; init; }

        public bool DeathSent { get; init; }

        public IReadOnlyList<int> PartsNamed { get; init; } = [];

        public ReliableKey? PartsKey { get; init; }

        public ReliableKey? WreckKey { get; init; }

        public double WreckMovedAt { get; init; }

        // Whether its search interactions are where the wreck came to rest.
        public bool WreckRests { get; init; }

        // The search of each searched part, null for one this client was not shown; none before the first is.
        public ShownSearch?[] Searches { get; init; } = [];

        // How often the wreck's searches had changed when they were shown (ArcWreckLoot.Changes).
        public int SearchesAt { get; init; }

        public long FireCursor { get; init; }

        // Its dome as the client was told; null for an ARC without one.
        public ArcShieldView? Shield { get; init; }

        // Whether it can be breached as the client was told; null for one that never can, or before the client was told.
        public ArcBreachView? Breach { get; init; }

        public double StartSentAt { get; init; } = double.NegativeInfinity;

        // What the client is told of first: the attacks that ran when its channel opened.
        public IReadOnlyList<ArcFireMessage> Running { get; init; } = [];

        // The number of the flame this client is shown (0 for none), and the keys of its list of gameplay cues.
        public int FlameShown { get; init; }

        public ActiveEffectKeys FlameKeys { get; init; } = ActiveEffectKeys.Initial;

        // What the client knows the ARC is or does, and whom it knows it is attached to.
        public ArcStatuses StatusesShown { get; init; }

        public ArcHold? HoldShown { get; init; }
    }

    // A blackboard frame sent to this client: unreliable, or riding in a reliable bunch (the death, or parts that broke off).
    private readonly record struct ArcFrame(ReliableKey Key, uint Number, IReadOnlyDictionary<int, PendulumSlot> State, bool Reliable = false);

    // What an ARC's channel sends: the classes are exported, the actor spawned with its attribute sets and first frame,
    // its ability system named, then filled in; the channel then stays open, carrying the ARC's frames, until the ARC
    // is despawned or no longer relevant.
    private readonly struct ArcSteps(PlayerArcs arcs, IPlayerChannelsContext player, double now) : IActorChannelSteps<ArcLink>
    {
        private WorldArcs World => player.Raid.Arcs;

        public bool Waits(ReliableSender sender, int index, ArcLink link)
        {
            if (link.Stage != ActorChannelStage.Exporting)
            {
                return link.Key is { } key && sender.Pending(key);
            }

            Dictionary<ulong, ReliableKey> exports = arcs._exports;
            WorldArc arc = World.All[index];
            return World.Roots(arc).Any(root => sender.Pending(exports[root])) || !arcs.TargetNamed(player, sender, World.Target(arc));
        }

        // The client refused the channel, or the ARC went away before it opened: nothing more goes to it.
        public bool Abandons(int index, ArcLink link) =>
            arcs._failed.ContainsKey(index)
            || (link.Stage == ActorChannelStage.Exporting && !World.Relevant(World.All[index], player.RelevancePosition));

        // The first frame rides in the reliable open bunch, so it is the baseline once the channel is open. What the ARC fires
        // from here on reaches the client, once the channel is ready for it; what it fired before stays with the clients
        // that had it then, also when it is in the middle of a burst.
        public ArcLink Spawn(ReliableSender sender, int index, ArcLink link)
        {
            WorldArc arc = World.All[index];
            IReadOnlyDictionary<int, PendulumSlot> state = World.OpenState(arc);
            return link with
            {
                Stage = ActorChannelStage.Spawning,
                Key = sender.Queue(World.OpenBunch(arc, link.Channel, sender.NextSequence(link.Channel), state)),
                Sent = ArcFrames.First,
                SentAt = now,
                Baseline = ArcFrames.First,
                State = state,
                FireCursor = World.FireLog(arc).End,
                Running = World.IsWreck(arc) ? [] : World.FireLog(arc).Running(),
            };
        }

        public ArcLink Name(ReliableSender sender, int index, ArcLink link) =>
            link with { Stage = ActorChannelStage.Naming, Key = sender.Queue(WorldArcs.ComponentExportBunch(World.All[index])) };

        // Its tags follow at once: the client poses it by them from the start.
        public ArcLink Fill(ReliableSender sender, int index, ArcLink link)
        {
            WorldArc arc = World.All[index];
            link = link with { Stage = ActorChannelStage.Open, Shield = World.Shield(arc), Key = sender.Queue(World.AbilitySystemBunch(arc, link.Channel)) };
            return SendTags(player, sender, arc, link, now);
        }

        // The channel stays open while the ARC is relevant, sending its frames; a channel waiting for the client is left as it is.
        public ArcLink Update(ReliableSender sender, int index, ArcLink link, bool waiting)
        {
            WorldArc arc = World.All[index];
            if (waiting)
            {
                return link;
            }

            if (link.Evicted || !World.Relevant(arc, player.RelevancePosition))
            {
                return link with { Stage = ActorChannelStage.Closing, Key = sender.Queue(Bunches.Close(link.Channel, arc.Destroyed ? Bunches.Destroyed : Bunches.Relevancy)) };
            }

            if (link.Stage != ActorChannelStage.Open)
            {
                return link;
            }

            link = SendFlame(sender, World, arc, arcs.SendFire(player, sender, arc, SendBreach(sender, arc, SendShield(sender, arc, link)), now));
            link = SendHold(player, sender, arc, SendTags(player, sender, arc, link, now), now);
            if (World.IsWreck(arc) && !link.DeathSent)
            {
                return Die(sender, arc, link);
            }

            link = link.DeathSent ? SendFrame(sender, arc, link) : ShowLostParts(sender, arc, link);
            return link.Searches.Length > 0 ? SendSearch(World, sender, arc, MoveWreck(sender, arc, link)) : link;
        }

        // Its dome when it went up or down since the client was told.
        private ArcLink SendShield(ReliableSender sender, WorldArc arc, ArcLink link)
        {
            if (World.Shield(arc) is not { } shield || shield == link.Shield)
            {
                return link;
            }

            sender.Queue(World.ShieldBunch(arc, link.Channel, shield));
            return link with { Shield = shield };
        }

        // Whether it can be breached, when that changed since the client was told.
        private ArcLink SendBreach(ReliableSender sender, WorldArc arc, ArcLink link)
        {
            if (arc.Class.Docking is null || World.BreachView(arc) is not { } breach || breach == link.Breach)
            {
                return link;
            }

            sender.Queue(World.BreachBunch(arc, link.Channel, breach));
            return link with { Breach = breach };
        }

        // The next frame of a moving ARC (flying, or a wreck that has not come to rest), or of one whose state differs from
        // what the client confirmed, once its interval for this client's distance has passed, coded against the newest
        // frame the client confirmed; a reset when none is recent enough.
        private ArcLink SendFrame(ReliableSender sender, WorldArc arc, ArcLink link)
        {
            link = Confirmed(sender, link);
            ArcPose pose = World.Pose(arc);
            if (HoldsFrame(sender, link) || now - link.SentAt < ArcFrames.Interval(ArcRoutes.Distance(pose.Location, player.RelevancePosition))
                || !arcs.TargetNamed(player, sender, World.Target(arc)))
            {
                return link;
            }

            IReadOnlyDictionary<int, PendulumSlot> state = World.State(arc);
            bool moving = pose.Flying && !World.WreckAtRest(arc);
            if (!moving && link.State is { } confirmed && Same(state, confirmed))
            {
                return link;
            }

            (ActorContentBlock frame, uint number, bool reset) = Next(arc, link, state);
            ArcFrame sent = new(sender.QueueUnreliable(Bunches.Actor(link.Channel, frame), UnreliableContent.ArcFrame), number, state);
            return Record(link, sent, reset);
        }

        // Whether the next frame waits. A reset clears the client's frames: its outcome comes first. So does that of a frame
        // larger than a packet (a blast that damaged many parts): the ones after it would carry the same damage again.
        private static bool HoldsFrame(ReliableSender sender, ArcLink link) =>
            (link.State is null && link.InFlight.Length != 0) || link.InFlight.Any(pending => sender.PendingInPieces(pending.Key));

        // A dead ARC's search interactions are named first; once the client has the names, the death goes as one reliable
        // bunch carrying the next frame. The client keeps those of the parts that broke off before.
        private ArcLink Die(ReliableSender sender, WorldArc arc, ArcLink link)
        {
            if (link.PartsKey is { } naming && sender.Pending(naming))
            {
                return link;
            }

            int[] parts = Unshown(arc, link);
            if (!link.WreckNamed)
            {
                link = link with { WreckNamed = true };
                int[] unnamed = [.. parts.Except(link.PartsNamed)];
                if (unnamed.Length > 0)
                {
                    return link with { Key = sender.Queue(World.WreckExportBunch(arc, unnamed)) };
                }
            }

            link = Confirmed(sender, link);
            link = WithSearch(World, arc, link, parts);
            IReadOnlyDictionary<int, PendulumSlot> state = World.DeathState(arc);
            (ActorContentBlock frame, uint number, bool reset) = Next(arc, link, state);
            ReliableKey key = sender.Queue(World.DeathBunch(arc, link.Channel, frame, Views(link, parts)));
            return Record(link, new ArcFrame(key, number, state, Reliable: true), reset) with
            {
                Key = key,
                DeathSent = true,
                WreckMovedAt = now,
            };
        }

        // The next frame of an ARC that lives, with the search interactions of the searched parts that broke off it since the
        // last one. These are named first, while the frames go on; once the client has the names, they go as one reliable
        // bunch with the next frame, since the client takes them only once it saw the parts break.
        private ArcLink ShowLostParts(ReliableSender sender, WorldArc arc, ArcLink link)
        {
            int[] parts = Unshown(arc, link);
            if (parts.Length == 0 || (link.PartsKey is { } naming && sender.Pending(naming)))
            {
                return SendFrame(sender, arc, link);
            }

            int[] unnamed = [.. parts.Except(link.PartsNamed)];
            if (unnamed.Length > 0)
            {
                return SendFrame(sender, arc, link with { PartsNamed = [.. link.PartsNamed, .. unnamed], PartsKey = sender.Queue(World.WreckExportBunch(arc, unnamed)) });
            }

            link = Confirmed(sender, link);
            if (HoldsFrame(sender, link) || !arcs.TargetNamed(player, sender, World.Target(arc)))
            {
                return link;
            }

            link = WithSearch(World, arc, link, parts);
            IReadOnlyDictionary<int, PendulumSlot> state = World.State(arc);
            (ActorContentBlock frame, uint number, bool reset) = Next(arc, link, state);
            ReliableKey key = sender.Queue(World.LostPartsBunch(arc, link.Channel, frame, Views(link, parts)));
            return Record(link, new ArcFrame(key, number, state, Reliable: true), reset) with { WreckMovedAt = now };
        }

        // The searched parts whose search this client is to be shown and was not yet.
        private int[] Unshown(WorldArc arc, ArcLink link) =>
            World.ShownParts(arc) is { Count: > 0 } parts ? [.. parts.Where(part => link.Searches.Length == 0 || link.Searches[part] is null)] : [];

        // What the search interactions of some parts show, null for the others.
        private static ArcWreckView?[] Views(ArcLink link, int[] parts) =>
            [.. link.Searches.Select((search, index) => parts.Contains(index) ? search?.View : null)];

        // The search interactions follow their parts while they move, one move at a time.
        private ArcLink MoveWreck(ReliableSender sender, WorldArc arc, ArcLink link)
        {
            bool rests = World.WreckAndPartsAtRest(arc);
            if ((rests && link.WreckRests) || now - link.WreckMovedAt < WreckMoveInterval || (link.WreckKey is { } pending && sender.Pending(pending)))
            {
                return link;
            }

            // A new array: a copy of the link may still be used.
            ShownSearch?[] searches = [.. link.Searches];
            List<int> moved = [];
            for (int index = 0; index < searches.Length; index++)
            {
                if (searches[index] is not { } shown || (World.WreckLocation(arc, index) is var place && ArcRoutes.Distance(place, shown.Place) < WreckMoveDistance))
                {
                    continue;
                }

                searches[index] = shown with { Place = place };
                moved.Add(index);
            }

            return moved.Count > 0
                ? link with { WreckKey = sender.Queue(World.WreckLocationBunch(arc, link.Channel, moved)), WreckMovedAt = now, Searches = searches, WreckRests = rests }
                : link with { WreckRests = rests };
        }

        // The next frame of a state: its number, and a reset when the client confirmed none recent enough.
        private static (ActorContentBlock Frame, uint Number, bool Reset) Next(WorldArc arc, ArcLink link, IReadOnlyDictionary<int, PendulumSlot> state)
        {
            uint number = link.Sent + 1;
            bool reset = link.State is null || number - link.Baseline >= PendulumFrames.History;
            ActorContentBlock frame = reset
                ? WorldArcs.Frame(arc, 0, number, state, s_noBaseline)
                : WorldArcs.Frame(arc, link.Baseline, number, state, link.State!);
            return (frame, number, reset);
        }

        private ArcLink Record(ArcLink link, ArcFrame sent, bool reset)
        {
            arcs._framesSent++;
            return link with
            {
                Sent = sent.Number,
                SentAt = now,
                State = reset ? null : link.State,
                InFlight = reset ? [sent] : [.. link.InFlight.TakeLast(MaxFramesInFlight - 1), sent],
            };
        }

        private static bool Same(IReadOnlyDictionary<int, PendulumSlot> state, IReadOnlyDictionary<int, PendulumSlot> other) =>
            state.Count == other.Count && state.All(slot => other.TryGetValue(slot.Key, out PendulumSlot? known) && slot.Value.Value.AsSpan().SequenceEqual(known.Value));

        // The link with its baseline moved to the newest frame the client confirmed; lost or forgotten frames are dropped.
        private ArcLink Confirmed(ReliableSender sender, ArcLink link)
        {
            if (link.InFlight.Length == 0)
            {
                return link;
            }

            ArcLink result = link;
            List<ArcFrame> waiting = [];
            foreach (ArcFrame frame in link.InFlight)
            {
                bool arrived = frame.Reliable ? !sender.Pending(frame.Key) : sender.Arrived(frame.Key) is true;
                arcs._framesConfirmed += arrived ? 1 : 0;
                switch (arrived)
                {
                    case true when result.State is null || frame.Number > result.Baseline:
                        result = result with { Baseline = frame.Number, State = frame.State };
                        break;
                    case false when sender.Pending(frame.Key):
                        waiting.Add(frame);
                        break;
                }
            }

            return result with { InFlight = [.. waiting.Where(frame => frame.Number > result.Baseline)] };
        }

        public void Closed(int index, ArcLink link)
        {
        }
    }
}
