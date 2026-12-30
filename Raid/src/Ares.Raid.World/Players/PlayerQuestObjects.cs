using System.Collections.Immutable;
using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

/// <summary>
/// The objects placed for quests as one player sees them (<see cref="QuestObjectCatalog"/>): once the client shows the level one is
/// in, it hears that the object's interactions are not for everyone, and drops their prompts. The object's channel closes
/// (dormant) right after, so nothing is left to do until the client shows other levels. A client that unloads a level forgets
/// what it heard of the objects in it, and hears it again when the level is back.
/// The interactions that count for an open goal of the player or a squadmate are listed for their character, which gives them
/// the prompts back (<see cref="SpecialAccess.ForQuests"/>). Several players may use an object at once.
/// </summary>
internal sealed class PlayerQuestObjects : ITimedFamily, IHeldDevices<ulong>
{
    private readonly ChannelRange _channels;
    private ActorChannelPool<ObjectLink> _links;

    // The objects in the levels the client shows: those it has heard of or is hearing of, and those still to come.
    private HashSet<int> _told = [];
    private Queue<int> _waiting = [];

    // The client's levels these are for (IPlayerChannelsContext.LevelRevision).
    private int? _levels;

    // The goals the listed interactions are for (RaidQuests.Revision); null while the list may be out of date.
    private int? _goals;

    // The crashed ARCs the client had when the list was last checked.
    private int _crashedArcs;

    // The player's use of an object: when it is done, and the time of the newest input it was followed to (raid world time).
    private DeviceHold<ulong> _hold = new();
    private double _done;
    private double _followed;

    /// <summary>Creates the objects of a connection that has heard of none.</summary>
    /// <param name="channels">The channels the objects share.</param>
    public PlayerQuestObjects(ChannelRange channels)
    {
        _channels = channels;
        _links = new ActorChannelPool<ObjectLink>(channels);
    }

    /// <summary>Objects in the levels the client shows whose prompts it has switched off.</summary>
    public int Ready => _told.Count(index => !_links.Contains(index));

    /// <summary>Channels in use.</summary>
    public int ChannelsInUse => _links.Count;

    /// <summary>Channels the client closed because it did not find the object.</summary>
    public int Failed { get; private set; }

    /// <summary>Uses of quest objects this player completed.</summary>
    public int Used { get; private set; }

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerQuestObjects copy = (PlayerQuestObjects)MemberwiseClone();
        copy._links = _links.Copy();
        copy._told = [.. _told];
        copy._waiting = new Queue<int>(_waiting);
        copy._hold = _hold.Copy();
        return copy;
    }

    /// <inheritdoc />
    /// <remarks>It is not sent again, unless the client loads the object's level anew.</remarks>
    public bool ChannelFailed(IPlayerChannelsContext player, int channel)
    {
        if (!_channels.Contains(channel))
        {
            return false;
        }

        Failed++;
        return true;
    }

    /// <inheritdoc />
    public bool TryHandle(IPlayerChannelsContext player, InteractionRequest request, bool repeated, double now)
    {
        if (!Knows(player, request.Target))
        {
            return false;
        }

        if (!repeated && (request.Request & PendulumInput.PressRequest) != 0 && Usable(player, request.Target))
        {
            _hold.Start(player, this, request.Target, request, now);
        }

        return true;
    }

    /// <inheritdoc />
    public bool Usable(IPlayerChannelsContext player, ulong target) =>
        player.Phase == DeliveryPhase.Possessed && !_hold.Running && player.Access.ForQuests.Contains(target) && Offered(player, target);

    /// <inheritdoc />
    public PromptReach? ReachOf(IPlayerChannelsContext player, ulong target) =>
        Find(player, target)?.Interaction.Location is { } prompt ? PromptReach.Of(prompt, InteractionMovementParameters.StationaryPromptDistance) : null;

    /// <inheritdoc />
    public bool Knows(IPlayerChannelsContext player, ulong target) => Find(player, target) is not null;

    /// <inheritdoc />
    public bool UsableWhileDowned(IPlayerChannelsContext player, ulong target) => false;

    /// <inheritdoc />
    public bool NeedsFreeHands(IPlayerChannelsContext player, ulong target) => Knows(player, target);

    /// <inheritdoc />
    public bool ShowsOthersUsing(IPlayerChannelsContext player, ulong target) => Find(player, target) is { } use && Named(player, use);

    /// <inheritdoc />
    public bool HoldsFrames(IPlayerChannelsContext player) => _hold.Running;

    /// <inheritdoc />
    public InterruptionOutcome Interrupt(IPlayerChannelsContext player, ReliableSender sender, Interruption cause, double now) => _hold.LetGo(player, this);

    /// <inheritdoc />
    public void Release(IPlayerChannelsContext player) => _hold.LetGo(player, this);

    /// <inheritdoc />
    public void FollowInput(IPlayerChannelsContext player, double now)
    {
        _followed = player.Raid.WorldSeconds(now);
        _hold.Follow(player, this, now);
    }

    BunkerInteraction IHeldDevices<ulong>.Interaction(IPlayerChannelsContext player, ulong device) =>
        Find(player, device)?.Interaction.Interaction
        ?? throw new InvalidOperationException($"Quest object {device} has no active interaction.");

    bool IHeldDevices<ulong>.TryHold(IPlayerChannelsContext player, ulong device, double world)
    {
        if (Find(player, device)?.Interaction.Interaction is not { } interaction)
        {
            return false;
        }

        (_done, _followed) = (interaction.EndsAt(world), world);
        return true;
    }

    // Until it has lasted long enough, or a squadmate was faster and it counts for nothing any more.
    bool IHeldDevices<ulong>.Holds(IPlayerChannelsContext player, ulong device) => Offered(player, device);

    bool IHeldDevices<ulong>.Lasted() => _followed >= _done;

    void IHeldDevices<ulong>.LetGo(IPlayerChannelsContext player)
    {
        // Only this player knows of it.
    }

    bool IHeldDevices<ulong>.Ended(IPlayerChannelsContext player, ulong device, uint frame)
    {
        if (_followed < _done || !Offered(player, device))
        {
            return false;
        }

        Used++;
        player.Raid.UsedQuestObject(player.Member, Find(player, device)!);
        return true;
    }

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        QuestObjectCatalog catalog = player.Raid.QuestObjects;
        if (_levels != player.LevelRevision)
        {
            _levels = player.LevelRevision;
            _goals = null;
            int[] shown = [.. catalog.Cells.Where(level => player.LevelVisible(level.Cell)).SelectMany(level => level.Objects)];
            _told.IntersectWith(shown);
            _waiting = new Queue<int>(shown.Where(index => !_told.Contains(index)));
        }

        if (_links.Count > 0)
        {
            _links.Advance(sender, new ObjectSteps(this, catalog));
        }

        // An object still on a channel from before its level was unloaded waits until that one is closed.
        while (_waiting.TryPeek(out int index) && !_links.Contains(index) && _links.FreeChannel() is { } channel)
        {
            _waiting.Dequeue();
            _told.Add(index);
            _links.Set(index, new ObjectLink(ActorChannelStage.Exporting, channel, [.. catalog.ExportBunches(index).Select(sender.Queue)]));
        }

        if (_crashedArcs != player.CrashedArcsReady)
        {
            _crashedArcs = player.CrashedArcsReady;
            _goals = null;
        }

        if (_goals != player.Raid.Quests.Revision && ShowUsable(player, sender))
        {
            _goals = player.Raid.Quests.Revision;
        }
    }

    // Lists the interactions the player may use now, of the objects the client knows by name. False while the client does not have
    // the interactor yet that lists them. A client takes only so many: each goal gets one before any gets another, and the rest
    // come once those are used.
    private bool ShowUsable(IPlayerChannelsContext player, ReliableSender sender)
    {
        QuestObjectCatalog catalog = player.Raid.QuestObjects;
        ulong[] usable =
        [
            .. player.Raid.Quests.Uses(player.Member.Id)
                .SelectMany(goal => catalog.For(goal.Goal.Target)
                    .Concat(player.Raid.CrashedArcCatalog?.QuestUsesFor(goal.Goal.Target) ?? [])
                    .Where(use => Named(player, use) && player.Raid.CountsUse(goal, use)).Index())
                .OrderBy(use => use.Index).ThenBy(use => use.Item.Id)
                .Select(use => use.Item.Id).Distinct().Take(PropertyCodec.MaxArrayElements).Order(),
        ];
        if (usable.SequenceEqual(player.Access.ForQuests))
        {
            return true;
        }

        player.ExportInteractor(sender);
        if (!player.InteractorExported)
        {
            return false;
        }

        player.ShowAccess(sender, player.Access with { ForQuests = usable });
        return true;
    }

    // Whether a use would count for an open goal now.
    private static bool Offered(IPlayerChannelsContext player, ulong target) =>
        Find(player, target) is { } use && player.Raid.Quests.Uses(player.Member.Id).Any(goal => player.Raid.CountsUse(goal, use));

    // The client has the names of an object from when it hears of it until it drops the level, or of a crashed ARC once spawned.
    private bool Named(IPlayerChannelsContext player, QuestUse use) =>
        player.Raid.CrashedArcCatalog?.WreckOfQuestUse(use.Id) is { } wreck
            ? player.HasCrashedArc(wreck)
            : use.Index is { } index && _told.Contains(index) && !_links.Contains(index);

    private static QuestUse? Find(IPlayerChannelsContext player, ulong target) =>
        player.Raid.QuestObjects.Find(target) is { Index: not null } use
            ? use
            : player.Raid.CrashedArcCatalog?.FindQuestUse(target);

    // An object's channel on this connection: its stage and the bunches it waits for.
    private readonly record struct ObjectLink(ActorChannelStage Stage, int Channel, ImmutableArray<ReliableKey> Keys) : IActorChannelLink;

    // What an object's channel sends: who may use its interactions, then its end.
    private readonly struct ObjectSteps(PlayerQuestObjects owner, QuestObjectCatalog catalog) : IActorChannelSteps<ObjectLink>
    {
        public bool Waits(ReliableSender sender, int index, ObjectLink link) => link.Keys.Any(sender.Pending);

        // Its level went before the channel opened: the client would not find the object.
        public bool Abandons(int index, ObjectLink link) => link.Stage == ActorChannelStage.Exporting && !owner._told.Contains(index);

        public ObjectLink Spawn(ReliableSender sender, int index, ObjectLink link) =>
            Opened(link, sender.Queue(catalog.OpenBunch(index, link.Channel, sender.NextSequence(link.Channel))));

        public ObjectLink Name(ReliableSender sender, int index, ObjectLink link) => Opened(link);

        public ObjectLink Fill(ReliableSender sender, int index, ObjectLink link) => Opened(link);

        public ObjectLink Update(ReliableSender sender, int index, ObjectLink link, bool waiting) => waiting
            ? link
            : link with { Stage = ActorChannelStage.Closing, Keys = [sender.Queue(Bunches.Close(link.Channel, Bunches.Dormancy))] };

        // The client has the object's names now, so its interactions can be listed.
        public void Closed(int index, ObjectLink link) => owner._goals = null;

        private static ObjectLink Opened(ObjectLink link, params ImmutableArray<ReliableKey> keys) => link with { Stage = ActorChannelStage.Open, Keys = keys };
    }
}
