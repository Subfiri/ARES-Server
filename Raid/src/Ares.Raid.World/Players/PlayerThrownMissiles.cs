using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Players;

/// <summary>
/// The missiles of throwables as one player sees them (<see cref="ThrownMissiles"/>), each on a channel of its own while it flies near
/// them. Its class default is named as soon as the throwable itself is near, so that the missile opens right when it leaves. Its movement
/// follows unreliably. Where it hit something goes reliably, and the channel closes a moment later.
/// </summary>
internal sealed class PlayerThrownMissiles : IPlayerFamily
{
    // How far away players see one, in centimetres (AWorldItem).
    private const double CullDistance = 20000;

    // Seconds between two movements of a missile, with room for an update that comes a little early.
    private const double MovementInterval = 0.9 * ArcShells.MovementInterval;

    // Seconds between a missile's end and the close of its channel, for the client to show what came of it.
    private const double CloseDelay = 0.5;

    // For this long after its end a missile still opens for a client, so that nobody misses the explosion of one that flew only briefly.
    private const double LateSeconds = 1;

    private readonly ChannelRange _channels;
    private ActorChannelPool<MissileLink> _links;
    private Dictionary<ulong, ReliableKey> _exports = [];

    // Those this client is done with: it had them, or their channel failed.
    private HashSet<int> _done = [];

    /// <summary>Creates the missiles of a connection that has none yet.</summary>
    /// <param name="channels">The channels the missiles share.</param>
    public PlayerThrownMissiles(ChannelRange channels)
    {
        _channels = channels;
        _links = new ActorChannelPool<MissileLink>(channels);
    }

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerThrownMissiles copy = (PlayerThrownMissiles)MemberwiseClone();
        copy._links = _links.Copy();
        copy._exports = new Dictionary<ulong, ReliableKey>(_exports);
        copy._done = [.. _done];
        return copy;
    }

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel)
    {
        if (!_channels.Contains(channel))
        {
            return false;
        }

        foreach ((int missile, MissileLink link) in _links)
        {
            if (link.Channel == channel)
            {
                _done.Add(missile);
            }
        }

        return true;
    }

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        RaidWorld raid = player.Raid;
        NameClasses(player, sender);
        if (raid.ThrownMissiles.All.Count == 0)
        {
            return;
        }

        MissileSteps steps = new(this, player, now);
        _links.Advance(sender, steps);
        bool added = false;

        // The newest first: those before them are over as well once one is.
        for (int index = raid.ThrownMissiles.All.Count - 1; index >= 0; index--)
        {
            ThrownMissile missile = raid.ThrownMissiles.All[index];
            if (now - missile.LaunchedAt > raid.GameData.ThrownMissiles.Lifetime + LateSeconds)
            {
                break;
            }

            if (!WorthOpening(missile, now) || _links.Contains(index) || _done.Contains(index) || !Relevant(player, missile))
            {
                continue;
            }

            if (_links.FreeChannel() is not { } channel)
            {
                break;
            }

            Name(raid, missile.Missiles, sender);
            _links.Set(index, new MissileLink(ActorChannelStage.Exporting, channel, null));
            added = true;
        }

        if (added)
        {
            _links.Advance(sender, steps);
        }
    }

    // Names the class defaults of the missiles that throwables near the player will send.
    private void NameClasses(IPlayerChannelsContext player, ReliableSender sender)
    {
        RaidWorld raid = player.Raid;
        foreach (RaidGrenade grenade in raid.Grenades.All)
        {
            if (grenade is { Definition.Missiles: { Flight: not null } missiles, Detonated: false, Expired: false }
                && ArcRoutes.Distance(grenade.Location, player.RelevancePosition) <= CullDistance)
            {
                Name(raid, missiles, sender);
            }
        }
    }

    private void Name(RaidWorld raid, ThrowableMissiles missiles, ReliableSender sender)
    {
        ulong archetype = raid.ThrownMissileBunches.Archetype(missiles);
        if (!_exports.ContainsKey(archetype))
        {
            _exports[archetype] = sender.Queue(raid.ThrownMissileBunches.ExportBunch(archetype));
        }
    }

    private static bool WorthOpening(ThrownMissile missile, double now) =>
        missile.EndedAt is not { } ended || (missile.Ending != ThrownMissileEnding.Gone && now - ended <= LateSeconds);

    private static bool Relevant(IPlayerChannelsContext player, ThrownMissile missile) => ArcRoutes.Distance(missile.Location, player.RelevancePosition) <= CullDistance;

    // A missile's channel on this connection: its stage and the bunch it waits for, when its movement last went, whether the client
    // knows that it has a target, and when it was told of its end.
    private readonly record struct MissileLink(ActorChannelStage Stage, int Channel, ReliableKey? Key) : IActorChannelLink
    {
        public double SentAt { get; init; }

        public bool Armed { get; init; }

        public double? StoppedAt { get; init; }
    }

    private readonly struct MissileSteps(PlayerThrownMissiles owner, IPlayerChannelsContext player, double now) : IActorChannelSteps<MissileLink>
    {
        private ThrownMissileBunches Bunch => player.Raid.ThrownMissileBunches;

        public bool Waits(ReliableSender sender, int index, MissileLink link) => link.Stage == ActorChannelStage.Exporting
            ? sender.Pending(owner._exports[Bunch.Archetype(Missile(index).Missiles)])
            : link.Key is { } key && sender.Pending(key);

        // Over before its channel opened: this client does not get it.
        public bool Abandons(int index, MissileLink link) => link.Stage == ActorChannelStage.Exporting && !WorthOpening(Missile(index), now);

        public MissileLink Spawn(ReliableSender sender, int index, MissileLink link)
        {
            ThrownMissile missile = Missile(index);
            sender.Queue(ThrownMissileBunches.ComponentExportBunch(missile));
            return link with
            {
                Stage = ActorChannelStage.Spawning,
                Key = sender.Queue(Bunch.OpenBunch(missile, link.Channel, sender.NextSequence(link.Channel), player.Mapped(missile.Grenade.Owner.Pawn))),
                SentAt = now,
                Armed = missile.Armed,
            };
        }

        // Its components came with the spawn: the channel is open once the client has that.
        public MissileLink Name(ReliableSender sender, int index, MissileLink link) => link with { Stage = ActorChannelStage.Open, Key = null };

        public MissileLink Fill(ReliableSender sender, int index, MissileLink link) => link with { Stage = ActorChannelStage.Open, Key = null };

        public MissileLink Update(ReliableSender sender, int index, MissileLink link, bool waiting)
        {
            ThrownMissile missile = Missile(index);
            if (link.StoppedAt is { } stopped)
            {
                return now - stopped < CloseDelay ? link : Close(sender, link, Bunches.Destroyed);
            }

            if (missile.Ending == ThrownMissileEnding.Gone)
            {
                return Close(sender, link, Bunches.Destroyed);
            }

            // Before its end, which looks different with a target.
            if (missile.Armed && !link.Armed)
            {
                link = link with { Armed = true, Key = sender.Queue(ThrownMissileBunches.ArmedBunch(missile, link.Channel)) };
            }

            if (missile.EndedAt is not null)
            {
                return link with { StoppedAt = now, Key = sender.Queue(Bunch.HitBunch(missile, link.Channel)) };
            }

            if (!Relevant(player, missile))
            {
                return Close(sender, link, Bunches.Relevancy);
            }

            if (now - link.SentAt < MovementInterval)
            {
                return link;
            }

            sender.QueueUnreliable(Bunch.MovementBunch(missile, link.Channel), UnreliableContent.MissileFrame);
            return link with { SentAt = now };
        }

        // One that only flew out of sight may come back.
        public void Closed(int index, MissileLink link)
        {
            if (Missile(index).EndedAt is not null)
            {
                owner._done.Add(index);
            }
        }

        private static MissileLink Close(ReliableSender sender, MissileLink link, int reason) =>
            link with { Stage = ActorChannelStage.Closing, Key = sender.Queue(Bunches.Close(link.Channel, reason)) };

        private ThrownMissile Missile(int index) => player.Raid.ThrownMissiles.All[index];
    }
}
