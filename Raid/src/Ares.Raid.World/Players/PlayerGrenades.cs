using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Replication;

namespace Ares.Raid.World.Players;

/// <summary>
/// The standard timed grenades raiders throw as one player sees them, each on a channel of its own while live
/// and briefly after detonation so clients receive the real <c>AGrenadeWorldItem</c> spawn, unreliable movement
/// updates, and explosion RPC.
/// </summary>
internal sealed class PlayerGrenades : IPlayerFamily
{
    // How far away players see one, in centimetres, and how many seconds pass between two updates of where it is (AWorldItem).
    private const double CullDistance = 20000;
    private const double MovementInterval = 0.1;

    // How long after a detonation a grenade stays eligible to open and play its explosion, so a close throw whose
    // archetype export is still in flight is not silently skipped.
    private const double LateWindowSeconds = 2.0;

    // How long after a throwable stuck to something its countdown still starts for a client.
    private const double LateCountdownSeconds = 0.5;

    private readonly ChannelRange _channels;
    private ActorChannelPool<GrenadeLink> _links;
    private Dictionary<ulong, ReliableKey> _exports = [];
    private HashSet<int> _failed = [];

    // Those whose end this client was sent: a grenade goes off only once for it.
    private HashSet<int> _shown = [];

    /// <summary>Creates the grenade tracker for a connection that has seen none yet.</summary>
    /// <param name="channels">The channels grenades share.</param>
    public PlayerGrenades(ChannelRange channels)
    {
        _channels = channels;
        _links = new ActorChannelPool<GrenadeLink>(channels);
    }

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerGrenades copy = (PlayerGrenades)MemberwiseClone();
        copy._links = _links.Copy();
        copy._exports = new Dictionary<ulong, ReliableKey>(_exports);
        copy._failed = [.. _failed];
        copy._shown = [.. _shown];
        return copy;
    }

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel)
    {
        if (!_channels.Contains(channel))
        {
            return false;
        }

        foreach ((int grenade, GrenadeLink link) in _links)
        {
            if (link.Channel == channel)
            {
                _failed.Add(grenade);
            }
        }

        return true;
    }

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        RaidWorld raid = player.Raid;
        if (raid.Grenades.All.Count == 0)
        {
            return;
        }

        GrenadeSteps steps = new(this, player, now);
        _links.Advance(sender, steps);
        foreach (RaidGrenade grenade in raid.Grenades.All)
        {
            if (!WorthOpening(grenade, raid.WorldSeconds(now)) || _links.Contains(grenade.Index) || _failed.Contains(grenade.Index) || _shown.Contains(grenade.Index)
                || !Relevant(player, grenade))
            {
                continue;
            }

            if (_links.FreeChannel() is not { } channel)
            {
                break;
            }

            ulong archetype = raid.GrenadeBunches.Archetype(grenade);
            if (!_exports.ContainsKey(archetype))
            {
                _exports[archetype] = sender.Queue(raid.GrenadeBunches.ExportBunch(archetype));
            }

            _links.Set(grenade.Index, new GrenadeLink(ActorChannelStage.Exporting, channel, null, SentAt: now));
        }

        _links.Advance(sender, steps);
    }

    private static bool WorthOpening(RaidGrenade grenade, double world) =>
        !grenade.Expired && (!grenade.Detonated || (GrenadeBunches.ShowsEnd(grenade) && world - grenade.DetonatedAt <= LateWindowSeconds));

    private static bool Relevant(IPlayerChannelsContext player, RaidGrenade grenade) =>
        ArcRoutes.Distance(grenade.Location, player.RelevancePosition) <= CullDistance;

    // A throwable's channel on this connection. Stuck: whether the client was told that it stuck to something. Searched: whether its
    // search for an ARC is over for the client.
    private readonly record struct GrenadeLink(ActorChannelStage Stage, int Channel, ReliableKey? Key, double SentAt) : IActorChannelLink
    {
        public bool Stuck { get; init; }

        public bool Searched { get; init; }
    }

    private readonly struct GrenadeSteps(PlayerGrenades grenades, IPlayerChannelsContext player, double now) : IActorChannelSteps<GrenadeLink>
    {
        private GrenadeBunches Bunch => player.Raid.GrenadeBunches;

        public bool Waits(ReliableSender sender, int index, GrenadeLink link) => link.Stage == ActorChannelStage.Exporting
            ? sender.Pending(grenades._exports[Bunch.Archetype(Grenade(index))])
            : link.Key is { } key && sender.Pending(key);

        public bool Abandons(int index, GrenadeLink link) =>
            grenades._failed.Contains(index) || (link.Stage == ActorChannelStage.Exporting && !WorthOpening(Grenade(index), player.Raid.WorldSeconds(now)));

        public GrenadeLink Spawn(ReliableSender sender, int index, GrenadeLink link)
        {
            RaidGrenade grenade = Grenade(index);
            bool named = player.Mapped(grenade.Owner.Pawn);
            return link with
            {
                Stage = ActorChannelStage.Spawning,
                Key = sender.Queue(Bunch.OpenBunch(grenade, link.Channel, sender.NextSequence(link.Channel), named)),
                SentAt = now,
            };
        }

        public GrenadeLink Name(ReliableSender sender, int index, GrenadeLink link) =>
            link with { Stage = ActorChannelStage.Open };

        public GrenadeLink Fill(ReliableSender sender, int index, GrenadeLink link) =>
            link with { Stage = ActorChannelStage.Open };

        public GrenadeLink Update(ReliableSender sender, int index, GrenadeLink link, bool waiting)
        {
            if (grenades._failed.Contains(index))
            {
                return link with { Stage = ActorChannelStage.Closing, Key = null };
            }

            RaidGrenade grenade = Grenade(index);
            if (grenade.Expired)
            {
                return link with { Stage = ActorChannelStage.Closing, Key = sender.Queue(Bunches.Close(link.Channel, Bunches.Destroyed)) };
            }

            if (grenade.Detonated)
            {
                if (Bunch.EndBunch(grenade, link.Channel) is { } end)
                {
                    sender.Queue(end);
                }

                return link with { Stage = ActorChannelStage.Closing, Key = sender.Queue(Bunches.Close(link.Channel, Bunches.Destroyed)) };
            }

            if (grenade.StuckAt is { } stuck && !link.Stuck)
            {
                sender.Queue(Bunch.StuckBunch(grenade, link.Channel));

                // Who comes later gets it as it is, without the countdown, which would be behind.
                if (player.Raid.WorldSeconds(now) - stuck <= LateCountdownSeconds && Bunch.CountdownBunch(grenade, link.Channel) is { } countdown)
                {
                    sender.Queue(countdown);
                }

                return link with { Stuck = true, SentAt = now };
            }

            if ((grenade.FoundAt ?? grenade.GaveUpAt) is { } searched && !link.Searched)
            {
                link = link with { Searched = true };

                // Who comes later than that only sees it lie there.
                if (player.Raid.WorldSeconds(now) - searched <= LateCountdownSeconds && Bunch.SearchBunch(grenade, link.Channel) is { } search)
                {
                    sender.Queue(search);
                }
            }

            // One that stuck to the map does not move any more.
            if (waiting || now - link.SentAt < MovementInterval || grenade is { StuckAt: not null, Holder: null })
            {
                return link;
            }

            sender.QueueUnreliable(Bunch.MovementBunch(grenade, link.Channel), UnreliableContent.MissileFrame);
            return link with { SentAt = now };
        }

        public void Closed(int index, GrenadeLink link) => grenades._shown.Add(index);

        private RaidGrenade Grenade(int index) => player.Raid.Grenades.All[index];
    }
}
