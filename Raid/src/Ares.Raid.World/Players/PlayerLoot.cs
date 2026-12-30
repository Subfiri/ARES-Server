using System.Collections.Immutable;
using Ares.Raid.Transport;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Players;

/// <summary>
/// The loot containers as one player sees them: containers relevant to the player delivered on their own channels
/// (dormant once the client is up to date, woken when they change), and the player's searches and open container,
/// whose hidden items <see cref="LootReveal"/> reveals; other players see the search as the character's interaction. A
/// container another player holds shows their search and cannot be searched. The loot sees every interaction request first: a looting-menu close ends there.
/// </summary>
internal sealed class PlayerLoot : ILootingFamily
{
    // Loot containers are dormant: a channel opens to send a container's state and closes again, so a few channels
    // serve them all. New deliveries start only while most of them are free; the rest stay free for state changes.
    private const int MaxDeliveries = 24;
    private const int RequestLog = 40;
    private const int FailureLog = 16;

    /// <summary>Containers in a page of what the client knows of them.</summary>
    internal const int KnownPageSize = 32;

    private readonly ChannelRange _channels;
    // The last state each container's client copy got, or null while the client does not have it. Immutable, so that the
    // copy made for a packet shares it: it covers the whole map. In pages of KnownPageSize containers, unset until the client
    // gets one of them, so that a change copies one page instead of the map.
    private ImmutableArray<ImmutableArray<LootView?>> _known = [];
    private ActorChannelPool<LootLink> _links;
    private Dictionary<ulong, ReliableKey> _classExports = [];
    private HashSet<int> _dirty = [];
    private HashSet<int> _failed = [];
    private BoundedLog _failures = new(FailureLog);
    private int _openings;
    private int _changes;
    private LootReveal _reveal = new();
    private double _relevantAt;
    private BoundedLog _requests = new(RequestLog);
    private (LootContainer Container, bool DrawsTool)? _press;
    private bool _closeRequested;
    private (LootContainer Container, uint Frame, double RequestedAt, double HoldStartsAt, double OpensAt)? _search;
    private InteractionRequest? _lastRequest;

    // Whether the request being routed repeats the previous request on loot (a held press).
    private bool _repeated;
    private (LootContainer Container, int ItemContainer)? _open;

    /// <summary>Creates the loot of a connection that has none yet.</summary>
    /// <param name="channels">The channels the containers share.</param>
    public PlayerLoot(ChannelRange channels)
    {
        _channels = channels;
        _links = new ActorChannelPool<LootLink>(channels);
    }

    /// <summary>Loot containers whose actor and search interaction this client has.</summary>
    public int Ready => _known.Where(page => !page.IsDefault).Sum(page => page.Count(known => known is not null));

    /// <summary>Loot channels open now (or on the way): containers being delivered or updated.</summary>
    public int ChannelsInUse => _links.Count;

    /// <summary>Loot channel opens so far: first deliveries and state changes.</summary>
    public int ChannelOpens { get; private set; }

    /// <summary>Loot containers whose channel the client closed: they are not delivered again to this player.</summary>
    public int Failed => _failed.Count;

    /// <summary>
    /// The first loot containers whose channel the client closed, oldest first, as source:class@stage (the step whose
    /// bunch the channel was on: Spawning = the open, Naming = the component names, Open = a state).
    /// </summary>
    public IReadOnlyList<string> Failures => _failures;

    /// <summary>Searches started on loot containers.</summary>
    public int Searches { get; private set; }

    /// <summary>Searches the player stopped by moving, or that had no room for the contents.</summary>
    public int CancelledSearches { get; private set; }

    /// <summary>Loot containers this player opened, or whose contents went into their backpack.</summary>
    public int Opens { get; private set; }

    /// <summary>Requests received on loot search interactions, oldest first, as request@input frame.</summary>
    public IReadOnlyList<string> Requests => _requests;

    /// <summary>Whether this player has a container open now.</summary>
    public bool ContainerOpen => _open is not null;

    /// <summary>Whether this client has a loot container (it keeps it while the container is dormant).</summary>
    /// <param name="container">Container index.</param>
    /// <returns>True once the container's state reached the client.</returns>
    public bool Has(int container) => Known(container) is not null;

    /// <summary>Loot containers relevant to the player that the client does not have yet.</summary>
    /// <param name="player">The player's channels.</param>
    /// <returns>Their count.</returns>
    public int Waiting(IPlayerChannelsContext player) =>
        player.Raid.Loot.Relevant(player.RelevancePosition).Count(container => Known(container.Index) is null && !_failed.Contains(container.Index));

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerLoot copy = (PlayerLoot)MemberwiseClone();
        copy._reveal = _reveal.Copy();
        copy._links = _links.Copy();
        copy._classExports = new Dictionary<ulong, ReliableKey>(_classExports);
        copy._dirty = [.. _dirty];
        copy._failed = [.. _failed];
        copy._failures = _failures.Copy();
        copy._requests = _requests.Copy();
        return copy;
    }

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel)
    {
        if (!_channels.Contains(channel))
        {
            return false;
        }

        foreach ((int container, LootLink link) in _links)
        {
            if (link.Channel != channel || !_failed.Add(container) || _failures.IsFull)
            {
                continue;
            }

            LootContainer failed = player.Raid.Loot.Containers[container];
            _failures.Add($"{failed.Source}:{FreeStandingAreas.ShortName(failed.Class.Container.Class)}@{link.Stage}");
        }

        return true;
    }

    /// <inheritdoc />
    /// <remarks>It also follows the requests on loot here, before their repeat is counted for the logs, so it has to see every one.</remarks>
    public bool ClosesMenu(IPlayerChannelsContext player, InteractionRequest request)
    {
        LootContainer? loot = Searchable(player, request.Target);
        _repeated = _lastRequest is { } last && last.Frame + 1 == request.Frame && last.Target == request.Target && last.Request == request.Request;
        if (loot is not null || request.Target == 0 || _open is not null)
        {
            _lastRequest = request;
        }

        // An open container closes when the client says its looting menu closed.
        if (_open is null || (request.Request & PendulumInput.LootingMenuClosedRequest) == 0)
        {
            return false;
        }

        if (!_repeated)
        {
            _requests.Add($"{request.Request}@{request.Frame}");
        }

        _closeRequested = true;
        return true;
    }

    /// <summary>The request <see cref="ClosesMenu"/> saw last was refused: the next one of a button still held is a press of its own.</summary>
    public void PressRefused() => _lastRequest = null;

    /// <inheritdoc />
    /// <remarks>A held press on loot is told by the requests on loot alone (see <see cref="ClosesMenu"/>).</remarks>
    public bool TryHandle(IPlayerChannelsContext player, InteractionRequest request, bool repeated, double now)
    {
        if (Searchable(player, request.Target) is not { } loot)
        {
            return false;
        }

        // While a container is open, the requests on loot do nothing.
        if (_open is not null)
        {
            return true;
        }

        // Like a breach, one press starts the search, also when it takes the raider tool out first.
        if (_repeated)
        {
            return true;
        }

        _requests.Add($"{request.Request}@{request.Frame}");
        if ((request.Request & PendulumInput.PressRequest) == 0 || _search is not null)
        {
            return true;
        }

        _press = (loot, (request.Request & PendulumInput.EquipToolRequestFlag) != 0);
        // The search immobilizes the character, which blocks reloading from the press.
        player.Member.Weapons.InteractionBlocksReload(request.Frame);
        return true;
    }

    /// <inheritdoc />
    /// <remarks>Their search ends and the container they have open closes with what they left inside.</remarks>
    public void Release(IPlayerChannelsContext player)
    {
        if (_search is { } search)
        {
            player.Raid.LootStates.Release(search.Container.Index, player.Member.Id);
            _search = null;
        }

        if (_open is { } open)
        {
            Close(player, open.Container);
        }
    }

    /// <inheritdoc />
    /// <remarks>Its search ends and the container it has open closes with what it left inside, so others may search it.</remarks>
    public InterruptionOutcome Interrupt(IPlayerChannelsContext player, ReliableSender sender, Interruption cause, double now)
    {
        RaidWorld raid = player.Raid;
        _press = null;
        _closeRequested = false;
        LootContainer? ended = _search?.Container ?? _open?.Container;
        if (_search is { } search)
        {
            raid.LootStates.Release(search.Container.Index, player.Member.Id);
            _search = null;
        }

        if (_open is { } open)
        {
            Close(player, open.Container);
        }

        if (ended is null)
        {
            return InterruptionOutcome.Nothing;
        }

        Push(sender, raid, ended);
        player.ShownInteractionEvent(LastInteractionEvent.Failed);
        return InterruptionOutcome.Failed;
    }

    /// <inheritdoc />
    public bool Usable(IPlayerChannelsContext player, ulong target) => Searchable(player, target) is not null;

    /// <inheritdoc />
    public PromptReach? ReachOf(IPlayerChannelsContext player, ulong target)
    {
        ArgumentNullException.ThrowIfNull(player);
        return Delivered(player.Raid, target) is { } container
            ? PromptReach.Of(container.Prompt, Math.Max(container.Class.PromptDistance, container.Class.OpenedPromptDistance))
            : null;
    }

    /// <inheritdoc />
    public bool Knows(IPlayerChannelsContext player, ulong target) => player.Raid.Loot.ByInteraction(target) is not null;

    /// <inheritdoc />
    public bool UsableWhileDowned(IPlayerChannelsContext player, ulong target) => false;

    /// <inheritdoc />
    public bool NeedsFreeHands(IPlayerChannelsContext player, ulong target) => Knows(player, target);

    /// <inheritdoc />
    public bool ShowsOthersUsing(IPlayerChannelsContext player, ulong target) => Delivered(player.Raid, target) is not null;

    /// <inheritdoc />
    public bool HoldsFrames(IPlayerChannelsContext player) => _search is not null;

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        // Gives the client the loot containers once map actors are allowed. Containers are dormant: a channel opens
        // for a container that becomes relevant (within the net cull distance; nearest first, a few at a time) to export
        // its class, spawn it at its socket, name its components and send its state, then closes dormant while the
        // client keeps the actor. A later change (a first opening by anyone, this player's search) opens a channel
        // again for a client that has the container, wherever the player is, and sends the new state.
        RaidWorld raid = player.Raid;
        IReadOnlyList<int> openings = raid.LootStates.Openings;
        for (; _openings < openings.Count; _openings++)
        {
            if (Known(openings[_openings]) is not null)
            {
                _dirty.Add(openings[_openings]);
            }
        }

        _links.Advance(sender, new LootSteps(this, raid));
        ServiceSearch(player, sender, now);

        // A container someone holds, releases or makes a sound with changed for every client that has it.
        IReadOnlyList<int> changes = raid.LootStates.Changes;
        for (; _changes < changes.Count; _changes++)
        {
            if (Known(changes[_changes]) is not null)
            {
                _dirty.Add(changes[_changes]);
            }
        }
        foreach (int index in _dirty.ToArray())
        {
            if (_links.Contains(index))
            {
                continue;
            }

            // A dormant container shows the raid's state of it; it needs its channel again when that changed or this
            // player searches it.
            LootContainer container = raid.Loot.Containers[index];
            bool current = !Held(container) && ViewOf(raid, container) == Known(index);
            if (current || _failed.Contains(index) || Push(sender, raid, container))
            {
                _dirty.Remove(index);
            }
        }

        if (now < _relevantAt)
        {
            return;
        }

        _relevantAt = now + PlayerChannels.LootRelevanceInterval;
        int started = 0;
        foreach (LootContainer container in raid.Loot.Relevant(player.RelevancePosition))
        {
            if (_links.Count >= MaxDeliveries || started >= PlayerChannels.MaxLootStartsPerCheck)
            {
                break;
            }

            if (Known(container.Index) is not null || _links.Contains(container.Index) || _failed.Contains(container.Index)
                || _links.FreeChannel() is not { } channel)
            {
                continue;
            }

            // The class default goes once per client; containers of a class wait for its export.
            ReliableKey? export = _classExports.TryGetValue(container.Archetype, out ReliableKey key) && sender.Pending(key) ? key : null;
            if (!_classExports.ContainsKey(container.Archetype))
            {
                export = _classExports[container.Archetype] = sender.Queue(raid.Loot.ExportBunch(container));
            }

            _links.Set(container.Index, new LootLink(ActorChannelStage.Exporting, channel, export, default));
            started++;
        }

        _links.Advance(sender, new LootSteps(this, raid));
    }

    /// <summary>Time to put the item in hand away and draw the raider tool.</summary>
    /// <param name="items">The raid's items.</param>
    /// <param name="weapons">The player's weapons.</param>
    /// <returns>The time in seconds.</returns>
    internal static double ToolDrawSeconds(RaidItems items, RaidWeapons weapons) => weapons.PutAwaySeconds + items.RaiderTool.EquipSeconds;

    // Runs this player's search: names the character's interactor once, starts a requested search (the client
    // lines up, then holds) unless another player holds the container, cancels it on movement, opens the container
    // when the hold ends, reveals its hidden items, and closes it when the player closes the looting menu or walks
    // away. What the player leaves inside stays in the raid's loot state; the container's sound follows the search.
    // A container without a loot screen gives its contents when the hold ends instead.
    private void ServiceSearch(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        RaidWorld raid = player.Raid;
        LootStates states = raid.LootStates;
        player.ExportInteractor(sender);
        // Another player may have collected all of it since the press.
        if (_press is { } press && _search is null && _open is null && !states.IsSpent(press.Container.Index) && HasRoom(player, press.Container))
        {
            (LootContainer pressed, bool drawsTool) = press;
            LootContainerClass type = pressed.Class;

            // An opened container has no breach left: it opens again once the character is lined up. A press
            // that takes the raider tool out first lines up only once the held item is put away and the tool drawn.
            double? opened = states.OpenedAt(pressed.Index);
            double draw = drawsTool && type.EquipsRaiderTool && opened is null ? ToolDrawSeconds(raid.GameData.Items, player.Member.Weapons) : 0;
            double requested = raid.WorldSeconds(now) + draw;
            if (states.TryHold(pressed.Index, player.Member.Id, requested + type.AlignmentSeconds, player.Member.LootReveal.Volume))
            {
                // A container that needs the raider tool is breached, which a skill makes faster.
                bool held = opened is null || type.HoldsEverySearch;
                double hold = type.EquipsRaiderTool ? SkilledCharacter.BreachSeconds(player.Member.Skills, type.HoldSeconds) : type.HoldSeconds;
                _search = (pressed, player.InputFrame ?? 0, requested, requested + type.AlignmentSeconds,
                    now + draw + type.AlignmentSeconds + (held ? hold : LootInteractions.OpenedHoldSeconds));
                Push(sender, raid, pressed);
                Searches++;
                // A first search of a pried or kicked container plays it in the interact node.
                InteractNodeSource? node = held
                    ? InteractNodeSource.Of(raid.GameData.Data, type.SearchAnimation, Offset(pressed.Location, pressed.Rotation.Rotate(type.SearchLocation)),
                        pressed.Rotation.Yaw * Math.PI / 180, type.AlignmentSeconds, hold, restages: type.Acquisition == LootAcquisitionMethod.LootUi)
                    : null;
                player.ShowInteraction(new PawnInteraction(pressed.Interaction, LastInteractionEvent.AlignmentStarted, requested, requested,
                    requested + type.AlignmentSeconds, 0, type.SearchLocation, pressed.SearchAnimation, Immobilizes: true), null, node);
            }
        }

        _press = null;
        if (_search is { } search)
        {
            (LootContainer container, uint frame, double requestedAt, double holdStartsAt, double opensAt) = search;
            // A body opens at once, also during the hold: one container at a time. What the player took up since the press can
            // also leave no room for this one.
            if (player.MovedSince(frame) || !HasRoom(player, container))
            {
                CancelSearch(player, sender, container);
            }
            else if (now >= opensAt && player.InteractorExported)
            {
                if (container.Class.Acquisition == LootAcquisitionMethod.LootUi)
                {
                    Open(player, sender, container, requestedAt, now);
                }
                else if (InReach(player, container))
                {
                    Collect(player, sender, container, now);
                }
                else
                {
                    // A loot screen closes for a player who is away; what is collected has no screen.
                    CancelSearch(player, sender, container);
                }
            }
            else if (raid.WorldSeconds(now) >= holdStartsAt)
            {
                states.SetSound(container.Index, ItemContainerSoundState.Opening);
            }
        }

        if (_open is { } open)
        {
            if (_closeRequested || PromptReach.Leaves(player, open.Container.Prompt, open.Container.CloseDistance))
            {
                Close(player, open.Container);
                Push(sender, raid, open.Container);
                player.SucceedInteraction();
                player.ShownInteractionEvent(LastInteractionEvent.Succeeded);
                sender.Queue(Bunches.Actor(ChannelLayout.Pawn, raid.State.InteractorCall(player.Player, FunctionNames.ClientEndInteractionSuccessfullyImplementation, open.Container.Interaction, open.Container.InteractionClass).Write));
            }
            else
            {
                Reveal(player, open.Container, now);
            }
        }

        _closeRequested = false;
    }

    // A location moved by an offset.
    private static Vector3D Offset(Vector3D location, Vector3D offset) => new(location.X + offset.X, location.Y + offset.Y, location.Z + offset.Z);

    // Whether the player's client can take the container's loot screen now; one without a screen only needs no other to be open.
    private static bool HasRoom(IPlayerChannelsContext player, LootContainer container) => container.Class.Acquisition == LootAcquisitionMethod.LootUi
        ? player.Member.Inventory.CanOpen(player.Raid.LootStates.Items(container.Index))
        : player.Member.Inventory.OpenLoot is null;

    // Whether the player is still where they could press the container; one whose client reports no place counts as there.
    private bool InReach(IPlayerChannelsContext player, LootContainer container) =>
        player.InputPosition is not { } feet || ReachOf(player, container.Interaction) is not { } reach || reach.From(feet) <= reach.Distance;

    // Ends the search with nothing gained; anyone may search the container again.
    private void CancelSearch(IPlayerChannelsContext player, ReliableSender sender, LootContainer container)
    {
        _search = null;
        player.Raid.LootStates.Release(container.Index, player.Member.Id);
        Push(sender, player.Raid, container);
        CancelledSearches++;
        player.ShownInteractionEvent(LastInteractionEvent.Failed);
    }

    // Gives what the container holds at the end of its hold: a tree drops its fruit, any other's contents go into the inventory. When none of it
    // fits there, the search was for nothing.
    private void Collect(IPlayerChannelsContext player, ReliableSender sender, LootContainer container, double now)
    {
        RaidWorld raid = player.Raid;
        LootStates states = raid.LootStates;
        bool dispenses = container.Class.Acquisition == LootAcquisitionMethod.Dispenser;
        if ((dispenses ? [] : PickUp(player, states.Items(container.Index))) is not { } left)
        {
            CancelSearch(player, sender, container);
            return;
        }

        raid.Searched(player.Member, container.Class, container.Interaction, !states.WasOpened(container.Index));
        states.Open(container.Index, raid.WorldSeconds(now));
        if (dispenses)
        {
            raid.Dispense(container, player.Member.Id, raid.WorldSeconds(now));
        }
        else
        {
            states.Store(container.Index, left);
        }

        states.Release(container.Index, player.Member.Id);
        _search = null;
        Opens++;
        Push(sender, raid, container);
        player.HoldFrames(now + PlayerChannels.BreachEndingSeconds);
        player.ShownInteractionEvent(LastInteractionEvent.Succeeded);
    }

    // Puts items into the inventory as pickups go there; returns what does not fit, which stays for a next search, or null when nothing fits.
    private static List<ContainerItem?>? PickUp(IPlayerChannelsContext player, IReadOnlyList<ContainerItem?> items)
    {
        int taken = 0;
        List<ContainerItem?> left = [];
        foreach (ContainerItem? item in items)
        {
            int carried = item is null ? 0 : player.Member.Inventory.PickUp(item);
            taken += carried;
            left.Add(item is null || carried == item.Amount ? null : item with { Amount = item.Amount - carried });
        }

        return taken == 0 ? null : left;
    }

    // Opens the container at the end of its hold, its unseen items hidden.
    private void Open(IPlayerChannelsContext player, ReliableSender sender, LootContainer container, double requestedAt, double now)
    {
        RaidWorld raid = player.Raid;
        IReadOnlyList<ContainerItem?> items = raid.LootStates.Items(container.Index);
        IReadOnlyList<ItemSearchStatus>? statuses = _reveal.Start(container.Index, items, now, container.RevealDelaySeconds(raid.GameData.LootRules),
            player.Member.LootReveal.DurationMultiplier);
        int id = player.Member.Inventory.OpenWorldContainer(items, raid.GameData.Items.UnitWeights, statuses, revealTime: _reveal.Interval, takeOnly: container.Class.TakeOnly);
        bool first = raid.LootStates.OpenedAt(container.Index) is null;
        raid.Searched(player.Member, container.Class, container.Interaction, first);
        raid.LootStates.Open(container.Index, raid.WorldSeconds(now));
        raid.LootStates.SetSound(container.Index, _reveal.Sound(now));
        _search = null;
        _open = (container, id);
        Push(sender, raid, container);
        sender.Queue(Bunches.Actor(ChannelLayout.Pawn, raid.State.InteractorCall(player.Player, FunctionNames.ClientOpenUiInteractionScreen, container.Interaction, container.InteractionClass).Write));
        player.RunInteraction(new PawnInteraction(container.Interaction, LastInteractionEvent.Restaged, requestedAt, requestedAt,
            requestedAt + container.Class.AlignmentSeconds, player.NextInteractionSequence(), container.Class.SearchLocation, container.SearchAnimation));
        player.ShownInteractionEvent(LastInteractionEvent.Restaged);
        Opens++;
        if (first && container.Class is { EquipsRaiderTool: true, BreachItems: { } list })
        {
            PlayerBreaches.GiveItems(player, raid.GameData.Data.Loot.FindBreachItemList(list), now);
        }
    }

    // Shows the hidden slots whose reveal is due.
    private void Reveal(IPlayerChannelsContext player, LootContainer container, double now)
    {
        RaidInventory inventory = player.Member.Inventory;
        LootStates states = player.Raid.LootStates;
        double chance = player.Member.LootReveal.DoubleRevealChance;
        while (_reveal.Next(now, inventory.LootItems, inventory.LootSearchStatuses, () => states.RollsDoubleReveal(chance)) is { } reveal)
        {
            inventory.RevealLootSlots(reveal.Revealed, reveal.Searching);
        }

        states.SetSound(container.Index, _reveal.Sound(now));
    }

    // Closes the open container: the reveal stops, what the player left inside stays, and anyone may search it again.
    private void Close(IPlayerChannelsContext player, LootContainer container)
    {
        RaidInventory inventory = player.Member.Inventory;
        _reveal.Stop(inventory.LootItems, inventory.LootSearchStatuses);
        player.Raid.LootStates.Store(container.Index, inventory.CloseWorldContainer());
        player.Raid.LootStates.Release(container.Index, player.Member.Id);
        _open = null;
    }

    // Brings the client's copy of a container up to date now: on its open channel, or by opening a channel again
    // for a dormant container. Returns false when no channel is free yet.
    private bool Push(ReliableSender sender, RaidWorld raid, LootContainer container)
    {
        if (_links.TryGet(container.Index, out LootLink link))
        {
            if (link.Stage == ActorChannelStage.Open)
            {
                _links.Set(container.Index, SendState(sender, raid, container, link));
            }
            else
            {
                _dirty.Add(container.Index);
            }

            return true;
        }

        if (Known(container.Index) is not { } known || _links.FreeChannel() is not { } channel)
        {
            _dirty.Add(container.Index);
            return false;
        }

        sender.Queue(OpenBunch(sender, raid, container, channel));
        LootView view = ViewOf(raid, container);
        _links.Set(container.Index, new LootLink(ActorChannelStage.Open, channel, sender.Queue(raid.Loot.StateBunch(container, channel, view, known)), view));
        SetKnown(container.Index, view);
        return true;
    }

    // Sends a container's state on its open channel when the client's copy differs.
    private LootLink SendState(ReliableSender sender, RaidWorld raid, LootContainer container, LootLink link)
    {
        LootView view = ViewOf(raid, container);
        if (view == link.Sent)
        {
            return link;
        }

        SetKnown(container.Index, view);
        return link with { Key = sender.Queue(raid.Loot.StateBunch(container, link.Channel, view, link.Sent)), Sent = view };
    }

    private ChannelBunch OpenBunch(ReliableSender sender, RaidWorld raid, LootContainer container, int channel)
    {
        ChannelOpens++;
        return raid.Loot.OpenBunch(container, channel, sender.NextSequence(channel), raid.LootStates.OpenedAt(container.Index), raid.LootStates.IsHidden(container.Index));
    }

    // What this player's client should show of a container: this player's search or open container, else another
    // player's hold of it (their search shows on every client), else the raid's state of it. Its sound is the same for all.
    private LootView ViewOf(RaidWorld raid, LootContainer container) => raid.Buried.Show(container, SearchOf(raid, container));

    private LootView SearchOf(RaidWorld raid, LootContainer container)
    {
        double? opened = raid.LootStates.OpenedAt(container.Index);
        LootHold? hold = raid.LootStates.HoldOf(container.Index);
        (ItemContainerSoundState sound, double volume) = hold is { } holding ? (holding.Sound, holding.Volume) : (ItemContainerSoundState.None, 1);
        if (_open is { } open && open.Container == container)
        {
            return new LootView(CurrentInteractionState.Ongoing, null, opened, open.ItemContainer, sound, volume);
        }

        if (_search is { } search && search.Container == container)
        {
            return new LootView(CurrentInteractionState.Ongoing, search.HoldStartsAt, opened, null, sound, volume);
        }

        if (hold is { } other)
        {
            return new LootView(CurrentInteractionState.Ongoing, other.HoldStartsAt, opened, null, sound, volume);
        }

        CurrentInteractionState free = opened is null ? CurrentInteractionState.Idle
            : raid.LootStates.IsSpent(container.Index) ? CurrentInteractionState.SuccessDisabled
            : CurrentInteractionState.SuccessIdle;
        return new LootView(free, null, opened, null) { Hidden = raid.LootStates.IsHidden(container.Index) };
    }

    private LootView? Known(int index) =>
        index / KnownPageSize < _known.Length && _known[index / KnownPageSize] is { IsDefault: false } page ? page[index % KnownPageSize] : null;

    // Keeps what the client's copy of a container shows now; null once the client does not have it any more.
    private void SetKnown(int index, LootView? view)
    {
        (int number, int place) = Math.DivRem(index, KnownPageSize);
        if (number >= _known.Length)
        {
            _known = _known.AddRange(new ImmutableArray<LootView?>[number + 1 - _known.Length]);
        }

        ImmutableArray<LootView?> page = _known[number].IsDefault ? [.. new LootView?[KnownPageSize]] : _known[number];
        _known = _known.SetItem(number, page.SetItem(place, view));
    }

    // Whether this player searches the container or has it open: its channel stays open meanwhile.
    private bool Held(LootContainer container) => _search?.Container == container || _open?.Container == container;

    // The loot container of a search interaction the client has.
    private LootContainer? Delivered(RaidWorld raid, ulong interaction) =>
        raid.Loot.ByInteraction(interaction) is { } container && Known(container.Index) is not null && !_failed.Contains(container.Index) ? container : null;

    // The loot container of a search interaction the player may use: the client has it, it is not spent, it does not lie buried
    // and gave no single item, and the character has the skill it needs.
    private LootContainer? Searchable(IPlayerChannelsContext player, ulong interaction) =>
        Delivered(player.Raid, interaction) is { GivesOneItem: false } container && !player.Raid.LootStates.IsSpent(container.Index) && !player.Raid.Buried.IsBuried(container)
        && SkilledCharacter.MaySearch(player.Member.Skills, player.Raid.GameData.Data.Skills, container.Class.RequiredSkill) ? container : null;

    // A loot container's channel on this connection: its stage, the bunch it waits for and the state last sent.
    private readonly record struct LootLink(ActorChannelStage Stage, int Channel, ReliableKey? Key, LootView Sent) : IActorChannelLink;

    // What a loot container's channel sends: a container the client does not have yet is exported, spawned and named
    // first; an open channel sends the container's state until the client has the latest, then closes dormant.
    private readonly struct LootSteps(PlayerLoot loot, RaidWorld raid) : IActorChannelSteps<LootLink>
    {
        public bool Waits(ReliableSender sender, int index, LootLink link) => link.Key is { } key && sender.Pending(key);

        public bool Abandons(int index, LootLink link) => false;

        public LootLink Spawn(ReliableSender sender, int index, LootLink link) =>
            link with { Stage = ActorChannelStage.Spawning, Key = sender.Queue(loot.OpenBunch(sender, raid, raid.Loot.Containers[index], link.Channel)) };

        public LootLink Name(ReliableSender sender, int index, LootLink link) =>
            link with { Stage = ActorChannelStage.Naming, Key = sender.Queue(LootCatalog.ComponentExportBunch(raid.Loot.Containers[index])) };

        public LootLink Fill(ReliableSender sender, int index, LootLink link)
        {
            LootContainer container = raid.Loot.Containers[index];
            LootView first = loot.ViewOf(raid, container);
            link = link with { Stage = ActorChannelStage.Open, Key = sender.Queue(raid.Loot.StateBunch(container, link.Channel, first)), Sent = first };
            loot.SetKnown(index, first);
            return link;
        }

        public LootLink Update(ReliableSender sender, int index, LootLink link, bool waiting)
        {
            LootContainer container = raid.Loot.Containers[index];
            link = loot.SendState(sender, raid, container, link);
            if (link.Key is { } sent && sender.Pending(sent))
            {
                return link;
            }

            // Nothing left to send: the container goes dormant, unless this player is searching it.
            return loot.Held(container)
                ? link
                : link with { Stage = ActorChannelStage.Closing, Key = sender.Queue(Bunches.Close(link.Channel, Bunches.Dormancy)) };
        }

        public void Closed(int index, LootLink link)
        {
            if (loot._failed.Contains(index))
            {
                loot.SetKnown(index, null);
            }
            else if (loot.ViewOf(raid, raid.Loot.Containers[index]) != link.Sent)
            {
                loot._dirty.Add(index);
            }
        }
    }
}
