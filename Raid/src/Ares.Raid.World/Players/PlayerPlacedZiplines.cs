using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.World.Players;

/// <summary>
/// Player-placed ziplines as one client sees them: each live zipline within range holds a pooled channel with its attach
/// interaction idle; pressing attach rides the line, and removing the zipline closes its channel.
/// </summary>
internal sealed class PlayerPlacedZiplines : IUsableFamily
{
    // Replicate placed ziplines up to twice the maximum zipline length so players approaching either anchor see them.
    private const double RelevancyDistance = DeployableZiplineDefaults.MaxLength * 2;

    private readonly ChannelRange _channels;
    private ActorChannelPool<PlacedZiplineLink> _links;
    private ReliableKey? _exportKey;
    private HashSet<int> _failed = [];
    private double _relevantAt;

    /// <summary>Creates the placed-ziplines family for a connection.</summary>
    /// <param name="channels">Pooled channels dedicated to player-placed ziplines.</param>
    public PlayerPlacedZiplines(ChannelRange channels)
    {
        _channels = channels;
        _links = new ActorChannelPool<PlacedZiplineLink>(channels);
    }

    /// <summary>Placed ziplines whose attach interaction this client has open.</summary>
    public int Ready => _links.Count(entry => entry.Value.Stage == ActorChannelStage.Open);

    /// <summary>Attach presses handled on placed ziplines for this client.</summary>
    public int Attaches { get; private set; }

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerPlacedZiplines copy = (PlayerPlacedZiplines)MemberwiseClone();
        copy._links = _links.Copy();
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

        foreach ((int index, PlacedZiplineLink link) in _links)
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
        if (player.Raid.PlacedZiplineOf(request.Target, interaction: true) is not { Gone: false } zipline
            || !_links.TryGet(zipline.Index, out PlacedZiplineLink link)
            || link.Stage != ActorChannelStage.Open)
        {
            return false;
        }

        if ((request.Request & PendulumInput.PressRequest) == 0 || repeated)
        {
            return true;
        }

        Attaches++;
        player.RideZipline(request.Frame, zipline.ToRideLine());
        return true;
    }

    /// <inheritdoc />
    public bool Usable(IPlayerChannelsContext player, ulong target) => false;

    /// <inheritdoc />
    public bool Knows(IPlayerChannelsContext player, ulong target) => player.Raid.PlacedZiplineOf(target, interaction: true) is not null;

    /// <inheritdoc />
    public bool UsableWhileDowned(IPlayerChannelsContext player, ulong target) => false;

    /// <inheritdoc />
    public bool ShowsOthersUsing(IPlayerChannelsContext player, ulong target) => false;

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        RaidWorld raid = player.Raid;
        if (raid.PlacedZiplines.All.Count == 0)
        {
            return;
        }

        PlacedZiplineSteps steps = new(this, player);
        _links.Advance(sender, steps);
        if (now < _relevantAt)
        {
            return;
        }

        _relevantAt = now + PlayerChannels.LootRelevanceInterval;
        Start(player, sender);
        _links.Advance(sender, steps);
    }

    private void Start(IPlayerChannelsContext player, ReliableSender sender)
    {
        RaidWorld raid = player.Raid;
        int closing = _links.Count(entry => entry.Value.Stage == ActorChannelStage.Closing);
        foreach (RaidPlacedZipline zipline in raid.PlacedZiplines.Live
            .Select(index => raid.PlacedZiplines.All[index])
            .Where(zipline => Relevant(player, zipline))
            .OrderBy(zipline => Away(player, zipline)))
        {
            if (_links.Contains(zipline.Index) || _failed.Contains(zipline.Index))
            {
                continue;
            }

            if (_links.FreeChannel() is not { } channel)
            {
                if (closing > 0)
                {
                    closing--;
                    continue;
                }

                if (Farthest(player) is not { } farthest
                    || Away(player, raid.PlacedZiplines.All[farthest.Index]) <= Away(player, zipline))
                {
                    return;
                }

                _links.Set(farthest.Index, Close(sender, farthest.Link, Bunches.Relevancy));
                continue;
            }

            if (_exportKey is null)
            {
                _exportKey = sender.Queue(raid.PlacedZiplineBunches.ExportBunch());
            }

            _links.Set(zipline.Index, new PlacedZiplineLink(ActorChannelStage.Exporting, channel, null));
        }
    }

    private (int Index, PlacedZiplineLink Link)? Farthest(IPlayerChannelsContext player)
    {
        KeyValuePair<int, PlacedZiplineLink>[] open = [.. _links.Where(entry => entry.Value.Stage == ActorChannelStage.Open)];
        if (open.Length == 0)
        {
            return null;
        }

        (int index, PlacedZiplineLink link) = open.MaxBy(entry => Away(player, player.Raid.PlacedZiplines.All[entry.Key]));
        return (index, link);
    }

    private static PlacedZiplineLink Close(ReliableSender sender, PlacedZiplineLink link, int reason) =>
        link with { Stage = ActorChannelStage.Closing, Key = sender.Queue(Bunches.Close(link.Channel, reason)) };

    private static bool Relevant(IPlayerChannelsContext player, RaidPlacedZipline zipline) => Away(player, zipline) <= RelevancyDistance;

    private static double Away(IPlayerChannelsContext player, RaidPlacedZipline zipline)
    {
        double toStart = ArcRoutes.Distance(zipline.Start, player.RelevancePosition);
        double toEnd = ArcRoutes.Distance(zipline.End, player.RelevancePosition);
        return Math.Min(toStart, toEnd);
    }

    private readonly record struct PlacedZiplineLink(ActorChannelStage Stage, int Channel, ReliableKey? Key) : IActorChannelLink;

    private readonly struct PlacedZiplineSteps(PlayerPlacedZiplines family, IPlayerChannelsContext player) : IActorChannelSteps<PlacedZiplineLink>
    {
        private PlacedZiplineBunches Bunch => player.Raid.PlacedZiplineBunches;

        public bool Waits(ReliableSender sender, int index, PlacedZiplineLink link) => link.Stage == ActorChannelStage.Exporting
            ? family._exportKey is { } exportKey && sender.Pending(exportKey)
            : link.Key is { } key && sender.Pending(key);

        public bool Abandons(int index, PlacedZiplineLink link) => link.Stage == ActorChannelStage.Exporting && Zipline(index).Gone;

        public PlacedZiplineLink Spawn(ReliableSender sender, int index, PlacedZiplineLink link) =>
            link with
            {
                Stage = ActorChannelStage.Spawning,
                Key = sender.Queue(Bunch.OpenBunch(Zipline(index), link.Channel, sender.NextSequence(link.Channel))),
            };

        public PlacedZiplineLink Name(ReliableSender sender, int index, PlacedZiplineLink link) =>
            link with
            {
                Stage = ActorChannelStage.Naming,
                Key = sender.Queue(PlacedZiplineBunches.ComponentExportBunch(index)),
            };

        public PlacedZiplineLink Fill(ReliableSender sender, int index, PlacedZiplineLink link) =>
            link with
            {
                Stage = ActorChannelStage.Open,
                Key = sender.Queue(Bunch.InteractionBunch(index, link.Channel)),
            };

        public PlacedZiplineLink Update(ReliableSender sender, int index, PlacedZiplineLink link, bool waiting)
        {
            RaidPlacedZipline zipline = Zipline(index);
            if (zipline.Gone)
            {
                return Close(sender, link, Bunches.Destroyed);
            }

            if (!Relevant(player, zipline))
            {
                return Close(sender, link, Bunches.Relevancy);
            }

            return link;
        }

        public void Closed(int index, PlacedZiplineLink link)
        {
            // Removed lines stay closed; evicted relevant lines may reopen when a channel frees.
        }

        private RaidPlacedZipline Zipline(int index) => player.Raid.PlacedZiplines.All[index];
    }
}
