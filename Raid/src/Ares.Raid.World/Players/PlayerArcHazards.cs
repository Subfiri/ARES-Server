using Ares.Raid.Transport;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities.Hazards;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Players;

/// <summary>
/// The mines, pods and seekers of ARCs as one player sees them (<see cref="WorldArcs.Hazards"/>). Their class defaults are
/// named once an ARC that throws them is in the raid. One near enough opens on a channel of its own. What flies follows
/// unreliably, with a seeker's trail so far; how much a mine feels, the moment a trail is lit and the end of each go
/// reliably. The channel closes a little after the end, for the client to show it.
/// </summary>
internal sealed class PlayerArcHazards : IPlayerFamily
{
    // Seconds between two movements, with room for an update that comes a little early.
    private const double UpdateInterval = 0.9 * ArcShells.MovementInterval;

    // Seconds between the end of a mine or a pod and the close of its channel, for the client to show it.
    private const double CloseDelay = 0.5;

    private readonly ChannelRange _channels;

    private ActorChannelPool<HazardLink> _links;
    private Dictionary<ulong, ReliableKey> _exports = [];
    private HashSet<int> _failed = [];

    /// <summary>Creates those of a connection that has none yet.</summary>
    /// <param name="channels">The channels they share.</param>
    public PlayerArcHazards(ChannelRange channels)
    {
        _channels = channels;
        _links = new ActorChannelPool<HazardLink>(channels);
    }

    /// <summary>Channels open now (or on the way).</summary>
    public int ChannelsInUse => _links.Count;

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerArcHazards copy = (PlayerArcHazards)MemberwiseClone();
        copy._links = _links.Copy();
        copy._exports = new Dictionary<ulong, ReliableKey>(_exports);
        copy._failed = [.. _failed];
        return copy;
    }

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel)
    {
        if (!_channels.Contains(channel))
        {
            return false;
        }

        foreach ((int hazard, HazardLink link) in _links)
        {
            if (link.Channel == channel)
            {
                _failed.Add(hazard);
            }
        }

        return true;
    }

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        foreach (string path in player.Raid.Arcs.HazardPaths)
        {
            ulong archetype = player.Raid.ArcProjectiles.Default(path);
            if (!_exports.ContainsKey(archetype))
            {
                _exports[archetype] = sender.Queue(Bunches.Exports(player.Raid.ArcProjectiles.Exports, [archetype]));
            }
        }

        HazardSteps steps = new(this, player, now);
        _links.Advance(sender, steps);
        bool added = false;
        foreach (WorldArcHazard hazard in player.Raid.Arcs.Hazards)
        {
            if (hazard.EndedAt is not null || _links.Contains(hazard.Number) || _failed.Contains(hazard.Number) || !Relevant(player, hazard))
            {
                continue;
            }

            if (_links.FreeChannel() is not { } channel)
            {
                break;
            }

            _links.Set(hazard.Number, new HazardLink(ActorChannelStage.Exporting, channel, null));
            added = true;
        }

        if (added)
        {
            _links.Advance(sender, steps);
        }
    }

    private static bool Relevant(IPlayerChannelsContext player, WorldArcHazard hazard) => ArcRoutes.Distance(hazard.Location, player.RelevancePosition) <= ArcWorldHazards.NetCullDistance;

    // The channel of something on this connection: its stage and the bunch it waits for, when its movement last went, what
    // the client knows of it, and when it was told of its end.
    private readonly record struct HazardLink(ActorChannelStage Stage, int Channel, ReliableKey? Key) : IActorChannelLink
    {
        public double SentAt { get; init; }

        // The points of a seeker's trail the client has, and whether it knows that it is lit.
        public int Points { get; init; }

        public bool Lit { get; init; }

        // How much a mine feels, as far as the client knows.
        public ArcMineState Feels { get; init; }

        public double? EndedAt { get; init; }
    }

    private readonly struct HazardSteps(PlayerArcHazards owner, IPlayerChannelsContext player, double now) : IActorChannelSteps<HazardLink>
    {
        private RaidWorld Raid => player.Raid;

        public bool Waits(ReliableSender sender, int index, HazardLink link) =>
            link.Stage == ActorChannelStage.Exporting
                ? Hazard(index) is { } hazard && (!owner._exports.TryGetValue(Raid.ArcProjectiles.Default(hazard.ActorPath), out ReliableKey named) || sender.Pending(named))
                : link.Key is { } key && sender.Pending(key);

        // Over before its channel opened: this client does not get it.
        public bool Abandons(int index, HazardLink link) =>
            link.Stage == ActorChannelStage.Exporting && (Hazard(index) is not { EndedAt: null } hazard || !Relevant(player, hazard));

        public HazardLink Spawn(ReliableSender sender, int index, HazardLink link)
        {
            WorldArcHazard hazard = Hazard(index)!;
            return Known(hazard, link) with
            {
                Stage = ActorChannelStage.Spawning,
                Key = sender.Queue(ArcHazardBunches.OpenBunch(Raid, hazard, link.Channel, sender.NextSequence(link.Channel), player.HasArc(hazard.Arc.Index))),
            };
        }

        public HazardLink Name(ReliableSender sender, int index, HazardLink link) => Hazard(index) is ArcMineItem mine
            ? link with { Stage = ActorChannelStage.Naming, Key = sender.Queue(ArcHazardBunches.ComponentBunch(mine)) }
            : link with { Stage = ActorChannelStage.Open, Key = null };

        public HazardLink Fill(ReliableSender sender, int index, HazardLink link) => link with { Stage = ActorChannelStage.Open, Key = null };

        public HazardLink Update(ReliableSender sender, int index, HazardLink link, bool waiting)
        {
            if (Hazard(index) is not { } hazard || (link.EndedAt is { } ended && now - ended >= (hazard is ArcSeekerItem ? ArcWorldHazards.TrailShowSeconds : CloseDelay)))
            {
                return link with { Stage = ActorChannelStage.Closing, Key = sender.Queue(Bunches.Close(link.Channel, Bunches.Destroyed)) };
            }

            if (link.EndedAt is not null)
            {
                return link;
            }

            if (hazard.EndedAt is null && !Relevant(player, hazard))
            {
                return link with { Stage = ActorChannelStage.Closing, Key = sender.Queue(Bunches.Close(link.Channel, Bunches.Relevancy)) };
            }

            // A client only shows the explosion of a mine when it was told before how much it feels.
            link = hazard switch
            {
                ArcMineItem mine when mine.State != link.Feels =>
                    link with { Feels = mine.State, Key = sender.Queue(ArcHazardBunches.StateBunch(Raid.State.Replication, mine, mine.State, link.Channel)) },
                ArcSeekerItem { IgnitedAt: not null } when !link.Lit =>
                    Known(hazard, link) with { Key = sender.Queue(ArcHazardBunches.MovementBunch(Raid, hazard, trail: true, link.Channel)) },
                _ => link,
            };

            if (hazard.EndedAt is not null)
            {
                return link with
                {
                    EndedAt = now,
                    Key = hazard.EndReason is { } reason ? sender.Queue(ArcHazardBunches.EndBunch(Raid.State.Replication, hazard, reason, link.Channel)) : link.Key,
                };
            }

            if (!hazard.Flies || now - link.SentAt < UpdateInterval)
            {
                return link;
            }

            bool grew = hazard is ArcSeekerItem seeker && seeker.Trail.Count != link.Points;
            sender.QueueUnreliable(ArcHazardBunches.MovementBunch(Raid, hazard, grew, link.Channel), UnreliableContent.MissileFrame);
            return Known(hazard, link);
        }

        public void Closed(int index, HazardLink link)
        {
        }

        // What the client knows once it has all of something.
        private HazardLink Known(WorldArcHazard hazard, HazardLink link) => hazard is ArcSeekerItem seeker
            ? link with { SentAt = now, Points = seeker.Trail.Count, Lit = seeker.IgnitedAt is not null }
            : link with { SentAt = now };

        private WorldArcHazard? Hazard(int number) => Raid.Arcs.HazardOf(number);
    }
}
