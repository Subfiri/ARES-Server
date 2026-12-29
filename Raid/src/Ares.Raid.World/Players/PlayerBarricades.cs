using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Replication;

namespace Ares.Raid.World.Players;

/// <summary>The channels of the barricades raiders put down (<see cref="WorldBarricades"/>) on one player's connection.</summary>
internal sealed class PlayerBarricades : IPlayerFamily
{
    private readonly ChannelRange _channels;
    private ActorChannelPool<BarricadeLink> _links;
    private Dictionary<ulong, ReliableKey> _exports = [];
    private HashSet<int> _failed = [];
    private double _relevantAt;

    /// <summary>Creates the barricade channels of a connection that has sent nothing yet.</summary>
    /// <param name="channels">The barricade channels in the connection's layout.</param>
    public PlayerBarricades(ChannelRange channels)
    {
        _channels = channels;
        _links = new ActorChannelPool<BarricadeLink>(channels);
    }

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerBarricades copy = (PlayerBarricades)MemberwiseClone();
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

        foreach ((int index, BarricadeLink link) in _links)
        {
            if (link.Channel != channel)
            {
                continue;
            }

            _failed.Add(index);
            return true;
        }

        return false;
    }

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        RaidWorld raid = player.Raid;
        if (raid.Barricades.All.Count == 0)
        {
            return;
        }

        BarricadeSteps steps = new(this, player);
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
        foreach (RaidBarricade barricade in raid.Barricades.Live.Where(barricade => Relevant(player, barricade)).OrderBy(barricade => Away(player, barricade)))
        {
            if (_links.Contains(barricade.Index) || _failed.Contains(barricade.Index))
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

                if (Farthest(player) is not { } farthest || Away(player, raid.Barricades.All[farthest.Index]) <= Away(player, barricade))
                {
                    return;
                }

                _links.Set(farthest.Index, Close(sender, farthest.Link, Bunches.Relevancy));
                continue;
            }

            ulong archetype = raid.BarricadeBunches.Archetype(barricade);
            if (!_exports.ContainsKey(archetype))
            {
                _exports[archetype] = sender.Queue(raid.BarricadeBunches.ExportBunch(archetype));
            }

            _links.Set(barricade.Index, new BarricadeLink(ActorChannelStage.Exporting, channel, null));
        }
    }

    private (int Index, BarricadeLink Link)? Farthest(IPlayerChannelsContext player)
    {
        KeyValuePair<int, BarricadeLink>[] open = [.. _links.Where(entry => entry.Value.Stage == ActorChannelStage.Open)];
        if (open.Length == 0)
        {
            return null;
        }

        (int index, BarricadeLink link) = open.MaxBy(entry => Away(player, player.Raid.Barricades.All[entry.Key]));
        return (index, link);
    }

    private static BarricadeLink Close(ReliableSender sender, BarricadeLink link, int reason) =>
        link with { Stage = ActorChannelStage.Closing, Key = sender.Queue(Bunches.Close(link.Channel, reason)) };

    private static bool Relevant(IPlayerChannelsContext player, RaidBarricade barricade) =>
        Away(player, barricade) <= player.Raid.GameData.Mines.CullDistance;

    private static double Away(IPlayerChannelsContext player, RaidBarricade barricade) =>
        ArcRoutes.Distance(barricade.Location, player.RelevancePosition);

    private readonly record struct BarricadeLink(ActorChannelStage Stage, int Channel, ReliableKey? Key) : IActorChannelLink
    {
        public bool OwnerNamed { get; init; }

        // The health the client knows of; null while it knows of none, which is one that nothing hurt.
        public double? Health { get; init; }
    }

    private readonly struct BarricadeSteps(PlayerBarricades barricades, IPlayerChannelsContext player) : IActorChannelSteps<BarricadeLink>
    {
        private BarricadeBunches Bunch => player.Raid.BarricadeBunches;

        public bool Waits(ReliableSender sender, int index, BarricadeLink link) => link.Stage == ActorChannelStage.Exporting
            ? sender.Pending(barricades._exports[Bunch.Archetype(Barricade(index))])
            : link.Key is { } key && sender.Pending(key);

        public bool Abandons(int index, BarricadeLink link) => link.Stage == ActorChannelStage.Exporting && Barricade(index).Gone;

        public BarricadeLink Spawn(ReliableSender sender, int index, BarricadeLink link)
        {
            bool named = OwnerMapped(index);
            return link with
            {
                Stage = ActorChannelStage.Spawning,
                Key = sender.Queue(Bunch.OpenBunch(Barricade(index), link.Channel, sender.NextSequence(link.Channel), named)),
                OwnerNamed = named,
            };
        }

        // The client uses none of its components by name.
        public BarricadeLink Name(ReliableSender sender, int index, BarricadeLink link) => link with { Stage = ActorChannelStage.Naming, Key = null };

        public BarricadeLink Fill(ReliableSender sender, int index, BarricadeLink link) => link with { Stage = ActorChannelStage.Open };

        public BarricadeLink Update(ReliableSender sender, int index, BarricadeLink link, bool waiting)
        {
            RaidBarricade barricade = Barricade(index);
            if (barricade.Gone)
            {
                if (barricade.Phase == BarricadePhase.Broken && link.Health is null)
                {
                    sender.Queue(Bunch.FullHealthBunch(barricade, link.Channel));
                }

                if (barricade.Phase == BarricadePhase.Broken && link.Health is not 0)
                {
                    sender.Queue(Bunch.HealthBunch(barricade, link.Channel));
                }

                sender.Queue(Bunch.EndBunch(barricade, link.Channel));
                return Close(sender, link, Bunches.Destroyed);
            }

            if (!Relevant(player, barricade))
            {
                return Close(sender, link, Bunches.Relevancy);
            }

            link = WithOwner(sender, index, link);

            // The client has to know the full health before it can notice a loss.
            return (waiting, link.Health) switch
            {
                (_, null) when barricade.Health < barricade.Barricade.Health => link with
                {
                    Health = barricade.Barricade.Health,
                    Key = sender.Queue(Bunch.FullHealthBunch(barricade, link.Channel)),
                },
                (false, { } known) when !known.Equals(barricade.Health) => link with { Health = barricade.Health, Key = sender.Queue(Bunch.HealthBunch(barricade, link.Channel)) },
                _ => link,
            };
        }

        public void Closed(int index, BarricadeLink link)
        {
        }

        // Names the raider who put it up as soon as the client knows their pawn.
        private BarricadeLink WithOwner(ReliableSender sender, int index, BarricadeLink link)
        {
            if (link.OwnerNamed || !OwnerMapped(index))
            {
                return link;
            }

            sender.Queue(Bunch.OwnerBunch(Barricade(index), link.Channel));
            return link with { OwnerNamed = true };
        }

        private RaidBarricade Barricade(int index) => player.Raid.Barricades.All[index];

        private bool OwnerMapped(int index) => player.Mapped(Barricade(index).Owner.Pawn);
    }
}
