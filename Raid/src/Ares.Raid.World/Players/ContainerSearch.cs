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

namespace Ares.Raid.World.Players;

/// <summary>A container as <see cref="ContainerSearch{TTarget}"/> needs it now.</summary>
/// <param name="Key">Tells it from the other containers of its kind.</param>
/// <param name="Interaction">Id of its search interaction.</param>
/// <param name="Location">Where that is in the world.</param>
/// <param name="Offset">Where that is relative to its actor.</param>
/// <param name="Yaw">Heading of its actor, in degrees.</param>
/// <param name="AlignmentSeconds">Seconds the character takes to line up before the hold starts.</param>
/// <param name="BreachSeconds">Seconds this player still takes to breach it, or null when the search itself takes no breach.</param>
/// <param name="DrawsTool">Whether the breach draws the raider tool.</param>
/// <param name="AnimationContainer">Object path of the animation set of the breach, or null.</param>
/// <param name="Animation">Id of that animation set, or 0.</param>
/// <param name="Opened">Whether someone opened it before.</param>
/// <param name="LootType">Tag of what is inside.</param>
/// <param name="Interactions">Asset names of the interactions a search counts as for quests and experience.</param>
internal readonly record struct SearchedContainer(
    int Key,
    ulong Interaction,
    Vector3D Location,
    Vector3D Offset,
    double Yaw,
    double AlignmentSeconds,
    double? BreachSeconds,
    bool DrawsTool,
    string? AnimationContainer,
    ulong Animation,
    bool Opened,
    string LootType,
    ImmutableArray<string> Interactions)
{
    /// <summary>Whether players can only take items out of it.</summary>
    public bool TakeOnly { get; init; }
}

/// <summary>Containers that belong to something else than the map's loot, which players search like loot containers.</summary>
/// <typeparam name="TTarget">What names one of them.</typeparam>
internal interface ISearchedContainers<in TTarget>
    where TTarget : struct
{
    /// <summary>A container as it is now.</summary>
    /// <param name="player">The player who searches it.</param>
    /// <param name="target">The container.</param>
    /// <returns>The container.</returns>
    SearchedContainer Describe(IPlayerChannelsContext player, TTarget target);

    /// <summary>What is inside.</summary>
    /// <param name="player">The player who searches it.</param>
    /// <param name="target">The container.</param>
    /// <returns>Its slots.</returns>
    IReadOnlyList<ContainerItem?> Items(IPlayerChannelsContext player, TTarget target);

    /// <summary>The player takes the container for themself.</summary>
    /// <param name="player">The player.</param>
    /// <param name="target">The container.</param>
    /// <param name="holdStartsAt">Server world time their hold starts.</param>
    /// <param name="world">Server world time.</param>
    /// <returns>False when they can't, for example because someone else has it.</returns>
    bool TryHold(IPlayerChannelsContext player, TTarget target, double holdStartsAt, double world);

    /// <summary>Whether the player still has the container they took. One that shuts by itself is theirs no more.</summary>
    /// <param name="player">The player.</param>
    /// <param name="target">The container.</param>
    /// <returns>False once their search has to end.</returns>
    bool StillHeld(IPlayerChannelsContext player, TTarget target) => true;

    /// <summary>The player opened the container, which they still hold.</summary>
    /// <param name="player">The player.</param>
    /// <param name="target">The container.</param>
    /// <param name="world">Server world time.</param>
    void Open(IPlayerChannelsContext player, TTarget target, double world);

    /// <summary>Keeps what the player left inside.</summary>
    /// <param name="player">The player.</param>
    /// <param name="target">The container.</param>
    /// <param name="items">Its slots.</param>
    void Store(IPlayerChannelsContext player, TTarget target, IReadOnlyList<ContainerItem?> items);

    /// <summary>Sets the sound the container makes while the player holds it.</summary>
    /// <param name="player">The player.</param>
    /// <param name="target">The container.</param>
    /// <param name="sound">The sound.</param>
    void SetSound(IPlayerChannelsContext player, TTarget target, ItemContainerSoundState sound);

    /// <summary>The player lets go of the container.</summary>
    /// <param name="player">The player.</param>
    /// <param name="target">The container.</param>
    /// <param name="world">Server world time.</param>
    void Release(IPlayerChannelsContext player, TTarget target, double world);

    /// <summary>Shows the player's client the container as it is now, before anything that follows.</summary>
    /// <param name="player">The player.</param>
    /// <param name="sender">The connection's sender.</param>
    /// <param name="target">The container.</param>
    void Show(IPlayerChannelsContext player, ReliableSender sender, TTarget target);
}

/// <summary>
/// One player's search of such containers, one at a time: a press starts it unless someone else has the container, moving ends
/// it, and when its hold ends the container opens. Its unseen items are revealed one by one (<see cref="LootReveal"/>). It
/// closes when the player closes the looting menu, walks away or is stopped, and what they left inside stays.
/// </summary>
/// <typeparam name="TTarget">What names a container.</typeparam>
internal sealed class ContainerSearch<TTarget>
    where TTarget : struct, IEquatable<TTarget>
{
    // How far (cm) the middle of the character may be from the container whose loot screen they have open.
    private const double CloseDistance = InteractionMovementParameters.StationaryPromptDistance + LootInteractions.ServerPromptLeeway;

    private LootReveal _reveal = new();

    // The container pressed since the last service, and whether the press takes the raider tool out first; the search that
    // runs; and whether the client closed the looting menu of the container that is open.
    private (TTarget Target, bool DrawsTool)? _press;
    private Running? _search;
    private bool _closeRequested;

    /// <summary>The container this player has open, and its id among the player's containers.</summary>
    public (TTarget Target, int ItemContainer)? Opened { get; private set; }

    /// <summary>Whether a search runs that has not opened its container yet.</summary>
    public bool Searching => _search is not null;

    /// <summary>Whether the player is at a container, or about to be.</summary>
    public bool Busy => _press is not null || _search is not null || Opened is not null;

    /// <summary>Searches this player broke off, or that had no room for what is inside.</summary>
    public int Cancelled { get; private set; }

    /// <summary>The same search for a packet that may not be sent.</summary>
    /// <returns>The copy.</returns>
    public ContainerSearch<TTarget> Copy()
    {
        ContainerSearch<TTarget> copy = (ContainerSearch<TTarget>)MemberwiseClone();
        copy._reveal = _reveal.Copy();
        return copy;
    }

    /// <summary>Whether the player searches a container or has it open.</summary>
    /// <param name="target">The container.</param>
    /// <returns>True when they do.</returns>
    public bool Has(TTarget target) => (_search is { } search && search.Target.Equals(target)) || (Opened is { } open && open.Target.Equals(target));

    /// <summary>The player pressed the search of a container; it starts with the next service.</summary>
    /// <param name="player">The player's channels.</param>
    /// <param name="target">The container.</param>
    /// <param name="request">The press.</param>
    public void Press(IPlayerChannelsContext player, TTarget target, InteractionRequest request)
    {
        _press = (target, (request.Request & PendulumInput.EquipToolRequestFlag) != 0);

        // The search immobilizes the character, which blocks reloading from the press.
        player.Member.Weapons.InteractionBlocksReload(request.Frame);
    }

    /// <summary>Whether a request closes the looting menu of the open container, which it then does with the next service.</summary>
    /// <param name="request">The request.</param>
    /// <returns>True when it does.</returns>
    public bool ClosesMenu(InteractionRequest request)
    {
        if (Opened is null || (request.Request & PendulumInput.LootingMenuClosedRequest) == 0)
        {
            return false;
        }

        _closeRequested = true;
        return true;
    }

    /// <summary>The player's search ends, and the container they have open closes with what they left inside.</summary>
    /// <param name="player">The player's channels.</param>
    /// <param name="containers">The containers.</param>
    /// <returns>Whether there was one.</returns>
    public bool LetGo(IPlayerChannelsContext player, ISearchedContainers<TTarget> containers)
    {
        _press = null;
        _closeRequested = false;
        double world = player.Raid.WorldSeconds(player.Raid.Clock());
        if (Opened is { } open)
        {
            Close(player, containers, open.Target, world);
            return true;
        }

        if (_search is not { } search)
        {
            return false;
        }

        _search = null;
        containers.Release(player, search.Target, world);
        return true;
    }

    /// <summary>Moves the search on. Call it for every packet to the player, before the containers are shown.</summary>
    /// <param name="player">The player's channels.</param>
    /// <param name="sender">The connection's sender.</param>
    /// <param name="containers">The containers.</param>
    /// <param name="now">Raid clock.</param>
    public void Service(IPlayerChannelsContext player, ReliableSender sender, ISearchedContainers<TTarget> containers, double now)
    {
        if (_press is { } press)
        {
            _press = null;
            Start(player, sender, containers, press.Target, press.DrawsTool, now);
        }

        if (_search is not null)
        {
            // The loot screen's call names the character's interactor.
            player.ExportInteractor(sender);
        }

        if (_search is { } search)
        {
            bool held = containers.StillHeld(player, search.Target);
            if (!held || player.MovedSince(search.Frame) || !player.Member.Inventory.CanOpen(containers.Items(player, search.Target)))
            {
                _search = null;
                containers.Release(player, search.Target, player.Raid.WorldSeconds(now));
                containers.Show(player, sender, search.Target);
                Cancelled++;
                player.ShownInteractionEvent(LastInteractionEvent.Failed);
                if (!held && player.InteractorExported)
                {
                    sender.Queue(Bunches.Actor(ChannelLayout.Pawn, player.Raid.State.InteractorCall(player.Player, FunctionNames.ClientEndInteractionUnsuccessfullyImplementation).Write));
                }
            }
            else if (now >= search.OpensAt && player.InteractorExported)
            {
                Open(player, sender, containers, search, now);
            }
            else if (player.Raid.WorldSeconds(now) >= search.HoldStartsAt)
            {
                containers.SetSound(player, search.Target, ItemContainerSoundState.Opening);
            }
        }
        else if (Opened is { } open)
        {
            SearchedContainer container = containers.Describe(player, open.Target);
            if (_closeRequested || !containers.StillHeld(player, open.Target) || PromptReach.Leaves(player, container.Location, CloseDistance))
            {
                Close(player, containers, open.Target, player.Raid.WorldSeconds(now));
                containers.Show(player, sender, open.Target);
                player.SucceedInteraction();
                player.ShownInteractionEvent(LastInteractionEvent.Succeeded);
                sender.Queue(Bunches.Actor(ChannelLayout.Pawn, player.Raid.State.InteractorCall(player.Player, FunctionNames.ClientEndInteractionSuccessfullyImplementation,
                    container.Interaction, LootContainerBlueprintMembers.InteractionClassPath).Write));
            }
            else
            {
                Reveal(player, containers, open.Target, now);
            }
        }

        _closeRequested = false;
    }

    // Where the search starts relative to the actor, as the interactor reports it.
    private static Vector3D SearchLocation(Vector3D offset)
    {
        return new Vector3D(Floor(offset.X), Floor(offset.Y), Floor(offset.Z));

        static double Floor(double value) => Math.Floor(value / LootContainerBlueprintMembers.SearchLocationStep) * LootContainerBlueprintMembers.SearchLocationStep;
    }

    // Starts a search, with the breach it may take first.
    private void Start(IPlayerChannelsContext player, ReliableSender sender, ISearchedContainers<TTarget> containers, TTarget target, bool drawsTool, double now)
    {
        RaidWorld raid = player.Raid;
        SearchedContainer container = containers.Describe(player, target);
        double draw = drawsTool && container is { DrawsTool: true, BreachSeconds: not null } ? PlayerLoot.ToolDrawSeconds(raid.GameData.Items, player.Member.Weapons) : 0;
        double requested = raid.WorldSeconds(now) + draw;
        double holdStartsAt = requested + container.AlignmentSeconds;
        if (player.InteractionRunning || !player.Member.Inventory.CanOpen(containers.Items(player, target)) || !containers.TryHold(player, target, holdStartsAt, raid.WorldSeconds(now)))
        {
            return;
        }

        double hold = container.BreachSeconds ?? LootInteractions.OpenedHoldSeconds;
        _search = new Running(target, player.InputFrame ?? 0, requested, holdStartsAt, now + draw + container.AlignmentSeconds + hold);
        containers.Show(player, sender, target);
        InteractNodeSource? node = container.BreachSeconds is null
            ? null
            : InteractNodeSource.Of(raid.GameData.Data, container.AnimationContainer, container.Location, container.Yaw * Math.PI / 180, container.AlignmentSeconds, hold, restages: true);
        player.ShowInteraction(new PawnInteraction(container.Interaction, LastInteractionEvent.AlignmentStarted, requested, requested, holdStartsAt, 0,
            SearchLocation(container.Offset), container.Animation, Immobilizes: true), null, node);
    }

    // Opens the container at the end of the hold, its unseen items hidden, and the client's loot screen on it.
    private void Open(IPlayerChannelsContext player, ReliableSender sender, ISearchedContainers<TTarget> containers, Running search, double now)
    {
        RaidWorld raid = player.Raid;
        TTarget target = search.Target;
        SearchedContainer container = containers.Describe(player, target);
        IReadOnlyList<ContainerItem?> items = containers.Items(player, target);
        IReadOnlyList<ItemSearchStatus>? statuses = _reveal.Start(container.Key, items, now,
            raid.GameData.LootRules.RevealDelaySeconds(null, [container.LootType]) ?? LootInteractionDefaults.MinOpenDelaySeconds, player.Member.LootReveal.DurationMultiplier);
        int id = player.Member.Inventory.OpenWorldContainer(items, raid.GameData.Items.UnitWeights, statuses, revealTime: _reveal.Interval, takeOnly: container.TakeOnly);
        raid.Interacted(player.Member, container.Interaction, container.Interactions, !container.Opened);
        containers.Open(player, target, raid.WorldSeconds(now));
        containers.SetSound(player, target, _reveal.Sound(now));
        _search = null;
        Opened = (target, id);
        containers.Show(player, sender, target);
        sender.Queue(Bunches.Actor(ChannelLayout.Pawn,
            raid.State.InteractorCall(player.Player, FunctionNames.ClientOpenUiInteractionScreen, container.Interaction, LootContainerBlueprintMembers.InteractionClassPath).Write));
        player.RunInteraction(new PawnInteraction(container.Interaction, LastInteractionEvent.Restaged, search.RequestedAt, search.RequestedAt,
            search.RequestedAt + container.AlignmentSeconds, player.NextInteractionSequence(), SearchLocation(container.Offset), container.Animation));
        player.ShownInteractionEvent(LastInteractionEvent.Restaged);
    }

    // Shows the hidden slots whose reveal is due.
    private void Reveal(IPlayerChannelsContext player, ISearchedContainers<TTarget> containers, TTarget target, double now)
    {
        RaidInventory inventory = player.Member.Inventory;
        LootStates states = player.Raid.LootStates;
        double chance = player.Member.LootReveal.DoubleRevealChance;
        while (_reveal.Next(now, inventory.LootItems, inventory.LootSearchStatuses, () => states.RollsDoubleReveal(chance)) is { } reveal)
        {
            inventory.RevealLootSlots(reveal.Revealed, reveal.Searching);
        }

        containers.SetSound(player, target, _reveal.Sound(now));
    }

    // Closes the open container: the reveal stops and what the player left inside stays.
    private void Close(IPlayerChannelsContext player, ISearchedContainers<TTarget> containers, TTarget target, double world)
    {
        RaidInventory inventory = player.Member.Inventory;
        _reveal.Stop(inventory.LootItems, inventory.LootSearchStatuses);
        containers.Store(player, target, inventory.CloseWorldContainer());
        containers.Release(player, target, world);
        Opened = null;
    }

    // A search that runs: its input frame, when it was requested and when its hold starts (world time), and when the container
    // opens (raid clock).
    private sealed record Running(TTarget Target, uint Frame, double RequestedAt, double HoldStartsAt, double OpensAt);
}
