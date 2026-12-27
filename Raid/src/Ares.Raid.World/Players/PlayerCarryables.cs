using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Players;

/// <summary>
/// The objects raiders carry as one player sees them: those relevant to the player on their own channels (dormant once the
/// client is up to date, woken when they change), and the player's requests to pick one up and to put it down.
/// </summary>
internal sealed class PlayerCarryables : ITimedFamily
{
    // Seconds between two updates of where a flying object is: about 30 a second, the rate of the object's class.
    private const double MovementInterval = 1.0 / 30;

    private readonly ChannelRange _channels;
    private ActorChannelPool<CarryableLink> _links;

    // The objects this client has (also while dormant) with the revision it has of each.
    private Dictionary<int, int> _known = [];
    private Dictionary<ulong, ReliableKey> _exports = [];
    private HashSet<int> _failed = [];
    private double _relevantAt;

    // Input frames a character lines up for: the frames after them are of a client that has the object in hand already.
    private static readonly uint s_alignmentFrames = (uint)Math.Round(Carryables.AlignmentSeconds / PawnBlackboard.TickSeconds);

    // The object the character lines up for, the input frame of the press, which way the player moved then (that frame may be
    // forgotten before the end) and when it has the object in hand (raid world time).
    private (int Object, uint Frame, InputDirection Held, double At)? _reaching;

    /// <summary>Creates the objects of a connection that has none yet.</summary>
    /// <param name="channels">The channels the objects share.</param>
    public PlayerCarryables(ChannelRange channels)
    {
        _channels = channels;
        _links = new ActorChannelPool<CarryableLink>(channels);
    }

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerCarryables copy = (PlayerCarryables)MemberwiseClone();
        copy._links = _links.Copy();
        copy._known = new Dictionary<int, int>(_known);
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

        foreach ((int index, CarryableLink link) in _links)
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
        RaidWorld raid = player.Raid;
        if (raid.CarryableBunches.ByTarget(request.Target) is not { } found)
        {
            return false;
        }

        if (repeated || (request.Request & PendulumInput.PressRequest) == 0 || !Usable(player, request.Target))
        {
            return true;
        }

        double at = raid.WorldSeconds(now);
        double ready = at + (found.PutsDown ? 0 : Carryables.AlignmentSeconds);
        if (found.PutsDown)
        {
            raid.Carryables.PutDown(player.Member.Id, at);
        }
        else
        {
            InputDirection held = player.Movement(request.Frame) is { } input ? DodgeRollMovement.Direction(input) : InputDirection.None;
            _reaching = (found.Object.Index, request.Frame, held, ready);
            player.Member.Weapons.InteractionBlocksReload(request.Frame);
            player.ExtendFrameHold(now + Carryables.AlignmentSeconds + PlayerChannels.BreachEndingSeconds);
        }

        // Whether a reach succeeds shows when it ends.
        player.ShowInteraction(new PawnInteraction(request.Target, LastInteractionEvent.AlignmentStarted, at, at, ready, 0, Immobilizes: !found.PutsDown),
            found.PutsDown ? ready : null);
        return true;
    }

    /// <inheritdoc />
    public bool Usable(IPlayerChannelsContext player, ulong target)
    {
        RaidWorld raid = player.Raid;
        if (player.Phase != DeliveryPhase.Possessed || _reaching is not null || raid.CarryableBunches.ByTarget(target) is not { } found
            || !_known.ContainsKey(found.Object.Index) || _failed.Contains(found.Object.Index))
        {
            return false;
        }

        CarryingHands hands = raid.Carryables.Hands(player.Member.Id);
        return found.PutsDown
            ? hands.Object == found.Object.Index && !hands.Dropping
            : hands.Object is null && found.Object is { Carrier: null, Destroyed: false };
    }

    /// <inheritdoc />
    public PromptReach? ReachOf(IPlayerChannelsContext player, ulong target) =>
        player.Raid.CarryableBunches.ByTarget(target) is { PutsDown: false, Object: { Carrier: null, Destroyed: false } loose }
            ? PromptReach.OfLoose(loose.Location, loose.Velocity, InteractionMovementParameters.StationaryPromptDistance)
            : null;

    /// <inheritdoc />
    public bool Knows(IPlayerChannelsContext player, ulong target) => player.Raid.CarryableBunches.ByTarget(target) is not null;

    /// <inheritdoc />
    public bool UsableWhileDowned(IPlayerChannelsContext player, ulong target) => false;

    /// <inheritdoc />
    /// <remarks>
    /// Another raider's character reaches for an object, and holds it, in the way of the object whose interaction it is seen
    /// using: without it the character stays as it is and the object floats in front of it.
    /// </remarks>
    public bool ShowsOthersUsing(IPlayerChannelsContext player, ulong target) =>
        player.Raid.CarryableBunches.ByTarget(target) is { } found && _known.ContainsKey(found.Object.Index) && !_failed.Contains(found.Object.Index);

    /// <inheritdoc />
    public bool HoldsFrames(IPlayerChannelsContext player) => _reaching is not null;

    /// <inheritdoc />
    /// <remarks>
    /// The character does not get the object it lines up for. What it has in its hands already is the raid's to drop
    /// (<see cref="RaidWorld.Carryables"/>).
    /// </remarks>
    public InterruptionOutcome Interrupt(IPlayerChannelsContext player, ReliableSender sender, Interruption cause, double now) => Miss(player);

    /// <inheritdoc />
    public void Release(IPlayerChannelsContext player) => Miss(player);

    /// <inheritdoc />
    /// <remarks>
    /// The character goes on lining up for an object, which comes into its hands at the end. It does not get it when the
    /// player walks off in another direction, somebody was faster, it is too far away or an ARC holds on to the character.
    /// </remarks>
    public void FollowInput(IPlayerChannelsContext player, double now)
    {
        if (_reaching is not { } reaching)
        {
            return;
        }

        double at = player.Raid.WorldSeconds(now);
        if (WalksOff(player, reaching.Frame, reaching.Held) || !Reachable(player, reaching.Object) || player.Member.Grabs.PhaseAt(at) == GrabbedPhase.Held)
        {
            Miss(player);
            return;
        }

        if (at < reaching.At)
        {
            return;
        }

        _reaching = null;
        player.ShownInteractionEvent(player.Raid.Carryables.PickUp(reaching.Object, player.Member.Id) ? LastInteractionEvent.Succeeded : LastInteractionEvent.Failed);
    }

    // Whether an object is there for the taking, near enough to where the client last reported to be.
    private bool Reachable(IPlayerChannelsContext player, int index) => ReachOf(player, CarryableBunches.CarryInteraction(index)) is { } reach
        && (player.InputPosition is not { } feet || reach.From(feet) <= reach.Distance);

    // Whether the player moves in another direction than the one held at the press, while the character lines up. The client
    // ends the interaction by the same rule.
    private static bool WalksOff(IPlayerChannelsContext player, uint pressed, InputDirection held)
    {
        InputDirection acceptable = held;
        for (uint frame = pressed + 1; frame <= pressed + s_alignmentFrames; frame++)
        {
            if (player.Movement(frame) is not { } input)
            {
                continue;
            }

            if (InteractionMovement.StillAcceptable(acceptable, DodgeRollMovement.Direction(input), GroundNodeState.Strength(input)) is not { } still)
            {
                return true;
            }

            acceptable = still;
        }

        return false;
    }

    // The character does not get the object it lined up for, if it did for one.
    private InterruptionOutcome Miss(IPlayerChannelsContext player)
    {
        if (_reaching is null)
        {
            return InterruptionOutcome.Nothing;
        }

        _reaching = null;
        player.ShownInteractionEvent(LastInteractionEvent.Failed);
        return InterruptionOutcome.Failed;
    }

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        RaidWorld raid = player.Raid;
        if (raid.Carryables.All.Count == 0)
        {
            return;
        }

        CarryableSteps steps = new(this, raid, now);
        _links.Advance(sender, steps);
        Wake(sender, raid);
        if (now >= _relevantAt)
        {
            _relevantAt = now + PlayerChannels.LootRelevanceInterval;
            Start(player, sender);
            _links.Advance(sender, steps);
        }

        AllowPuttingDown(player, sender);
    }

    // A dormant object that changed opens again with its whole state; one that is gone is opened and closed for good.
    private void Wake(ReliableSender sender, RaidWorld raid)
    {
        foreach ((int index, int revision) in _known.ToArray())
        {
            WorldCarryable carryable = raid.Carryables.All[index];
            if (_links.Contains(index) || carryable.Revision == revision)
            {
                continue;
            }

            if (_links.FreeChannel() is not { } channel)
            {
                return;
            }

            if (carryable.Destroyed)
            {
                _known.Remove(index);
                _links.Set(index, new CarryableLink(ActorChannelStage.Closing, channel, sender.Queue(CarryableBunches.DestroyBunch(index, channel)), revision));
                continue;
            }

            sender.Queue(raid.CarryableBunches.OpenBunch(carryable, channel, sender.NextSequence(channel)));
            _links.Set(index, new CarryableLink(ActorChannelStage.Open, channel, sender.Queue(raid.CarryableBunches.StateBunch(carryable, channel)), carryable.Revision));
            _known[index] = carryable.Revision;
        }
    }

    // Starts to give the client the objects near it that it does not have.
    private void Start(IPlayerChannelsContext player, ReliableSender sender)
    {
        RaidWorld raid = player.Raid;
        foreach (WorldCarryable carryable in raid.Carryables.Relevant(player.RelevancePosition))
        {
            if (_known.ContainsKey(carryable.Index) || _links.Contains(carryable.Index) || _failed.Contains(carryable.Index))
            {
                continue;
            }

            if (_links.FreeChannel() is not { } channel)
            {
                return;
            }

            // Each class goes once per client.
            ulong archetype = raid.CarryableBunches.Archetype(carryable);
            if (!_exports.ContainsKey(archetype))
            {
                _exports[archetype] = sender.Queue(raid.CarryableBunches.ExportBunch(archetype));
            }

            _links.Set(carryable.Index, new CarryableLink(ActorChannelStage.Exporting, channel, null, carryable.Revision));
        }
    }

    // Only the carrier may use the interaction that puts an object down, once their client has the object.
    private void AllowPuttingDown(IPlayerChannelsContext player, ReliableSender sender)
    {
        ulong? wanted = player.Raid.Carryables.Hands(player.Member.Id).Object is { } held && _known.ContainsKey(held) ? CarryableBunches.DropInteraction(held) : null;
        if (wanted == player.Access.PutDown)
        {
            return;
        }

        player.ExportInteractor(sender);
        if (player.InteractorExported)
        {
            player.ShowAccess(sender, player.Access with { PutDown = wanted });
        }
    }

    // An object's channel on this connection: its stage, the bunch it waits for, the revision it sent and when it last sent a
    // flying object's place (raid clock).
    private readonly record struct CarryableLink(ActorChannelStage Stage, int Channel, ReliableKey? Key, int Sent) : IActorChannelLink
    {
        public double MovedAt { get; init; }
    }

    // What an object's channel sends: one the client does not have yet is exported, spawned and named first; an open channel
    // sends the object's place while it flies and its changes until the client has the latest, then closes dormant.
    private readonly struct CarryableSteps(PlayerCarryables carryables, RaidWorld raid, double now) : IActorChannelSteps<CarryableLink>
    {
        public bool Waits(ReliableSender sender, int index, CarryableLink link) => link.Stage == ActorChannelStage.Exporting
            ? sender.Pending(carryables._exports[raid.CarryableBunches.Archetype(raid.Carryables.All[index])])
            : link.Key is { } key && sender.Pending(key);

        public bool Abandons(int index, CarryableLink link) => link.Stage == ActorChannelStage.Exporting && raid.Carryables.All[index].Destroyed;

        public CarryableLink Spawn(ReliableSender sender, int index, CarryableLink link) => link with
        {
            Stage = ActorChannelStage.Spawning,
            Key = sender.Queue(raid.CarryableBunches.OpenBunch(raid.Carryables.All[index], link.Channel, sender.NextSequence(link.Channel))),
        };

        public CarryableLink Name(ReliableSender sender, int index, CarryableLink link) =>
            link with { Stage = ActorChannelStage.Naming, Key = sender.Queue(CarryableBunches.ComponentExportBunch(raid.Carryables.All[index])) };

        public CarryableLink Fill(ReliableSender sender, int index, CarryableLink link) => Send(sender, index, link with { Stage = ActorChannelStage.Open });

        public CarryableLink Update(ReliableSender sender, int index, CarryableLink link, bool waiting)
        {
            WorldCarryable carryable = raid.Carryables.All[index];
            if (carryable.Destroyed)
            {
                carryables._known.Remove(index);
                return link with { Stage = ActorChannelStage.Closing, Key = sender.Queue(Bunches.Close(link.Channel, Bunches.Destroyed)) };
            }

            if (carryable.Revision != link.Sent)
            {
                return Send(sender, index, link);
            }

            if (!carryable.Falling)
            {
                return waiting ? link : link with { Stage = ActorChannelStage.Closing, Key = sender.Queue(Bunches.Close(link.Channel, Bunches.Dormancy)) };
            }

            // A lost update does not matter: the next one follows, and the resting place goes reliably.
            if (now - link.MovedAt < MovementInterval)
            {
                return link;
            }

            sender.QueueUnreliable(raid.CarryableBunches.MovementBunch(carryable, link.Channel), UnreliableContent.CarryableFrame);
            return link with { MovedAt = now };
        }

        public void Closed(int index, CarryableLink link)
        {
            if (carryables._failed.Contains(index))
            {
                carryables._known.Remove(index);
            }
        }

        private CarryableLink Send(ReliableSender sender, int index, CarryableLink link)
        {
            WorldCarryable carryable = raid.Carryables.All[index];
            carryables._known[index] = carryable.Revision;
            return link with { Key = sender.Queue(raid.CarryableBunches.StateBunch(carryable, link.Channel)), Sent = carryable.Revision };
        }
    }
}
