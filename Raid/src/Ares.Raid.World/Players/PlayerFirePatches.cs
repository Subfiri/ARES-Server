using Ares.Raid.Transport;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Players;

/// <summary>
/// The ground ARCs and raiders set on fire as one player sees it (<see cref="WorldArcs.Fires"/>): each patch within
/// <see cref="ArcFirePatches.NetCullDistance"/>, and scorched ground within the distance its ARC is shown from, opens on a
/// channel of its own, then tells of every flame it has, and of each new one as it settles. The channel closes when the
/// patch is out.
/// </summary>
internal sealed class PlayerFirePatches : IPlayerFamily
{
    private readonly ChannelRange _channels;

    private ActorChannelPool<PatchLink> _links;
    private Dictionary<ArcFireLook, ReliableKey> _exports = [];
    private HashSet<int> _failed = [];

    /// <summary>Creates the patches of a connection that has none yet.</summary>
    /// <param name="channels">The channels the patches share.</param>
    public PlayerFirePatches(ChannelRange channels)
    {
        _channels = channels;
        _links = new ActorChannelPool<PatchLink>(channels);
    }

    /// <summary>Patch channels open now (or on the way).</summary>
    public int ChannelsInUse => _links.Count;

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerFirePatches copy = (PlayerFirePatches)MemberwiseClone();
        copy._links = _links.Copy();
        copy._exports = new Dictionary<ArcFireLook, ReliableKey>(_exports);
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

        foreach ((int patch, PatchLink link) in _links)
        {
            if (link.Channel == channel)
            {
                _failed.Add(patch);
            }
        }

        return true;
    }

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        IReadOnlyList<WorldArcFire> patches = player.Raid.Arcs.Fires;
        if (patches.Count == 0 && _links.Count == 0)
        {
            return;
        }

        PatchSteps steps = new(this, player, now);
        _links.Advance(sender, steps);
        bool added = false;
        foreach (WorldArcFire patch in patches)
        {
            if (_links.Contains(patch.Number) || _failed.Contains(patch.Number)
                || ArcRoutes.Distance(patch.Location, player.RelevancePosition) > (patch is { Look.IsWorldItem: false, Arc: { } arc } ? arc.Class.NetCullDistance : ArcFirePatches.NetCullDistance))
            {
                continue;
            }

            if (_links.FreeChannel() is not { } channel)
            {
                break;
            }

            ReliableKey export = _exports.TryGetValue(patch.Look, out ReliableKey sent) ? sent : _exports[patch.Look] = sender.Queue(ArcFirePatchBunches.ExportBunch(patch.Look));
            _links.Set(patch.Number, new PatchLink(ActorChannelStage.Exporting, channel, export, patch.Look.IsWorldItem, 0));
            added = true;
        }

        if (added)
        {
            _links.Advance(sender, steps);
        }
    }

    // A patch's channel on this connection: its stage, the bunch it waits for, what it is and how many flames it told of.
    private readonly record struct PatchLink(ActorChannelStage Stage, int Channel, ReliableKey? Key, bool IsWorldItem, int Flames) : IActorChannelLink;

    // What a patch's channel sends: the actor, then its flames as they settle. The calls keep their order on the channel, so
    // they need not wait until the client has the actor.
    private readonly struct PatchSteps(PlayerFirePatches owner, IPlayerChannelsContext player, double now) : IActorChannelSteps<PatchLink>
    {
        private ReplicationContext Replication => player.Raid.State.Replication;

        public bool Waits(ReliableSender sender, int index, PatchLink link) => link.Key is { } key && sender.Pending(key);

        // Out before its channel opened: this client does not get it.
        public bool Abandons(int index, PatchLink link) => link.Stage == ActorChannelStage.Exporting && (Patch(index) is null || owner._failed.Contains(index));

        public PatchLink Spawn(ReliableSender sender, int index, PatchLink link)
        {
            WorldArcFire patch = Patch(index)!;
            uint? pawn = patch.Raider?.By.Pawn;
            bool named = patch.Arc is { } arc ? player.HasArc(arc.Index) : pawn is { } lit && player.Mapped(lit);
            sender.Queue(ArcFirePatchBunches.OpenBunch(Replication, patch, link.Channel, sender.NextSequence(link.Channel), named, named && pawn is { } by ? player.Raid.State.Objects([by]) : null));
            return Tell(sender, patch, link with { Stage = ActorChannelStage.Open, Key = null });
        }

        public PatchLink Name(ReliableSender sender, int index, PatchLink link) => link with { Stage = ActorChannelStage.Open, Key = null };

        public PatchLink Fill(ReliableSender sender, int index, PatchLink link) => link with { Stage = ActorChannelStage.Open, Key = null };

        public PatchLink Update(ReliableSender sender, int index, PatchLink link, bool waiting)
        {
            if (Patch(index) is { } patch && !owner._failed.Contains(index))
            {
                return Tell(sender, patch, link);
            }

            if (link.IsWorldItem)
            {
                sender.Queue(ArcFirePatchBunches.EndBunch(Replication, link.Channel));
            }

            return link with { Stage = ActorChannelStage.Closing, Key = sender.Queue(Bunches.Close(link.Channel, Bunches.Destroyed)) };
        }

        public void Closed(int index, PatchLink link)
        {
        }

        private PatchLink Tell(ReliableSender sender, WorldArcFire patch, PatchLink link)
        {
            for (int flame = link.Flames; flame < patch.Flames.Count; flame++)
            {
                if (patch.Shows(flame, now))
                {
                    sender.Queue(ArcFirePatchBunches.FlameBunch(Replication, patch, flame, link.Channel));
                }
            }

            return link with { Flames = patch.Flames.Count };
        }

        private WorldArcFire? Patch(int number) => player.Raid.Arcs.Fires.FirstOrDefault(patch => patch.Number == number);
    }
}
