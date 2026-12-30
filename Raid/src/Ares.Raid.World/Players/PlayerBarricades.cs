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
/// The barricades raiders put up (<see cref="WorldBarricades"/>) as one player sees them, each on a channel of its own while it
/// is near, and the player's dismantling of one: a hold that ends when they move. One raider at a time can be at a barricade.
/// </summary>
internal sealed class PlayerBarricades : ITimedFamily, IHeldDevices<int>
{
    private readonly ChannelRange _channels;
    private ActorChannelPool<BarricadeLink> _links;
    private Dictionary<ulong, ReliableKey> _exports = [];
    private HashSet<int> _failed = [];
    private double _relevantAt;
    private DeviceHold<int> _hold = new();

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
    public bool TryHandle(IPlayerChannelsContext player, InteractionRequest request, bool repeated, double now)
    {
        if (player.Raid.BarricadeToDismantle(request.Target) is not { } barricade)
        {
            return false;
        }

        if (!repeated && (request.Request & PendulumInput.PressRequest) != 0 && Usable(player, request.Target))
        {
            _hold.Start(player, this, barricade.Index, request, now);
        }

        return true;
    }

    /// <inheritdoc />
    /// <remarks>Whoever put it up, everybody may dismantle it, foes too: the game shows all of them the same prompt.</remarks>
    public bool Usable(IPlayerChannelsContext player, ulong target) =>
        player.Phase == DeliveryPhase.Possessed && !_hold.Running
        && player.Raid.BarricadeToDismantle(target) is { Interaction: CurrentInteractionState.Idle } barricade
        && _links.TryGet(barricade.Index, out BarricadeLink link) && link.Stage == ActorChannelStage.Open && !_failed.Contains(barricade.Index);

    /// <inheritdoc />
    public PromptReach? ReachOf(IPlayerChannelsContext player, ulong target) => player.Raid.BarricadeToDismantle(target) is { Barricade.Fold: { } fold } barricade
        ? PromptReach.Of((Double3.From(barricade.Location) + Double3.From(barricade.Rotation.Rotate(fold.Prompt))).ToVector3D(), InteractionMovementParameters.StationaryPromptDistance)
        : null;

    /// <inheritdoc />
    public bool Knows(IPlayerChannelsContext player, ulong target) => player.Raid.BarricadeToDismantle(target) is not null;

    /// <inheritdoc />
    public bool UsableWhileDowned(IPlayerChannelsContext player, ulong target) => false;

    /// <inheritdoc />
    public bool NeedsFreeHands(IPlayerChannelsContext player, ulong target) => Knows(player, target);

    /// <inheritdoc />
    public bool ShowsOthersUsing(IPlayerChannelsContext player, ulong target) => false;

    /// <inheritdoc />
    public bool HoldsFrames(IPlayerChannelsContext player) => _hold.Running;

    /// <inheritdoc />
    public void FollowInput(IPlayerChannelsContext player, double now) => _hold.Follow(player, this, now);

    /// <inheritdoc />
    public InterruptionOutcome Interrupt(IPlayerChannelsContext player, ReliableSender sender, Interruption cause, double now) => _hold.LetGo(player, this);

    BunkerInteraction IHeldDevices<int>.Interaction(IPlayerChannelsContext player, int device) => player.Raid.Barricades.All[device].Barricade.Fold!.Interaction;

    bool IHeldDevices<int>.TryHold(IPlayerChannelsContext player, int device, double world) => player.Raid.Barricades.Hold(device, player.Member.Id, world);

    // Until the hold is over or the barricade breaks or goes.
    bool IHeldDevices<int>.Holds(IPlayerChannelsContext player, int device) => player.Raid.Barricades.All[device].Hold?.Player == player.Member.Id;

    void IHeldDevices<int>.LetGo(IPlayerChannelsContext player) => player.Raid.Barricades.Release(player.Member.Id);

    bool IHeldDevices<int>.Ended(IPlayerChannelsContext player, int device, uint frame) => player.Raid.Barricades.All[device].Folding?.By == player.Member.Id;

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

        // The interaction as the client knows it: its state and who is at it. Null while it knows nothing of it.
        public (CurrentInteractionState State, BarricadeHold? Hold)? Interaction { get; init; }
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

        // One that can't be dismantled has no component the client is told about by name.
        public BarricadeLink Name(ReliableSender sender, int index, BarricadeLink link) => link with
        {
            Stage = ActorChannelStage.Naming,
            Key = Barricade(index).Barricade.Fold is null ? null : sender.Queue(BarricadeBunches.ComponentExportBunch(index)),
        };

        public BarricadeLink Fill(ReliableSender sender, int index, BarricadeLink link) => WithInteraction(sender, Barricade(index), link with { Stage = ActorChannelStage.Open });

        public BarricadeLink Update(ReliableSender sender, int index, BarricadeLink link, bool waiting)
        {
            RaidBarricade barricade = Barricade(index);

            // A client that does not know that it was dismantled would see it fall apart.
            if (!barricade.Gone || barricade.Folding is not null)
            {
                link = WithInteraction(sender, barricade, link);
            }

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

        // Shows the interaction that dismantles it when it is not as the client knows it.
        private BarricadeLink WithInteraction(ReliableSender sender, RaidBarricade barricade, BarricadeLink link) =>
            barricade.Barricade.Fold is null || link.Interaction == (barricade.Interaction, barricade.Hold)
                ? link
                : link with { Interaction = (barricade.Interaction, barricade.Hold), Key = sender.Queue(Bunch.InteractionBunch(barricade, link.Channel)) };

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
