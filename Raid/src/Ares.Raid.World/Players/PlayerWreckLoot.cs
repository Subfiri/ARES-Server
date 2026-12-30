using System.Globalization;
using Ares.Raid.Transport;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Replication;

namespace Ares.Raid.World.Players;

/// <summary>
/// The destroyed ARCs, and the parts that broke off large ones, as one player searches them: a press on the search
/// interaction of such a part lines the character up, opens the part's items as a world container among the player's own,
/// under the id the ARC's blackboard names, and opens the client's loot screen. The items the player has not seen in it are
/// revealed one by one (<see cref="LootReveal"/>), after a delay when nobody searched the part before. The player takes and leaves items with the ordinary inventory requests.
/// Closing the looting menu or walking away closes the part, which keeps what was left inside. One player at a time
/// searches a part; each reveals its items on their own.
/// </summary>
internal sealed class PlayerWreckLoot
{
    // Farthest (cm) a wreck's middle may be from a player who presses on it: room for the largest wrecks.
    private const double MaxPressDistance = 800;

    // The wreck pressed since the last service, with the press's input frame; the wreck being lined up to, with that
    // frame, when it was requested (world time) and when it opens (raid clock); the open wreck; whether the client closed
    // its looting menu; how far (cm) the player may be from the open wreck; and the reveal of the wrecks' items.
    private (Target Wreck, uint Frame)? _press;
    private (Target Wreck, uint Frame, double RequestedAt, double OpensAt)? _search;
    private Target? _open;
    private double _closeDistance;
    private bool _closeRequested;
    private LootReveal _reveal = new();

    /// <summary>Whether the player lines up to a wreck.</summary>
    public bool Searching => _search is not null;

    /// <summary>Whether the player is after a wreck: pressed on it, lines up to it or has it open.</summary>
    public bool Busy => _press is not null || _search is not null || _open is not null;

    /// <summary>A copy for speculative packet processing.</summary>
    /// <returns>The copy.</returns>
    public PlayerWreckLoot Copy()
    {
        PlayerWreckLoot copy = (PlayerWreckLoot)MemberwiseClone();
        copy._reveal = _reveal.Copy();
        return copy;
    }

    /// <summary>Takes the client's looting-menu close while a wreck is open: it ends there.</summary>
    /// <param name="request">The request.</param>
    /// <returns>True when the request closed the looting menu.</returns>
    public bool ClosesMenu(InteractionRequest request)
    {
        if (_open is null || (request.Request & PendulumInput.LootingMenuClosedRequest) == 0)
        {
            return false;
        }

        _closeRequested = true;
        return true;
    }

    /// <summary>Takes a request on a wreck's search interaction.</summary>
    /// <param name="player">The player's channels.</param>
    /// <param name="arc">The wreck.</param>
    /// <param name="part">Which of its searched parts.</param>
    /// <param name="request">The request.</param>
    /// <param name="repeated">Whether it repeats a held press.</param>
    public void Press(IPlayerChannelsContext player, WorldArc arc, int part, InteractionRequest request, bool repeated)
    {
        if (repeated || Busy || (request.Request & PendulumInput.PressRequest) == 0)
        {
            return;
        }

        _press = (new Target(arc, part), request.Frame);

        // Lining up immobilizes the character, which blocks reloading from the press.
        player.Member.Weapons.InteractionBlocksReload(request.Frame);
    }

    /// <summary>Moves the search on: starts, cancels, opens, reveals and closes.</summary>
    /// <param name="player">The player's channels.</param>
    /// <param name="sender">The connection's sender.</param>
    /// <param name="now">Raid clock.</param>
    /// <param name="show">Shows this client how a wreck's search stands now, before anything that follows.</param>
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now, Action<WorldArc> show)
    {
        RaidWorld raid = player.Raid;
        if (raid.Arcs.WreckLoot is not { } loot)
        {
            return;
        }

        if (_press is { } press)
        {
            _press = null;
            double distance = DistanceTo(player, press.Wreck);
            string? reason = player.InteractionRunning ? "interaction_running"
                : distance > MaxPressDistance ? "too_far"
                : !raid.Arcs.PartSearchable(press.Wreck.Arc, press.Wreck.Index) ? "not_searchable"
                : !player.Member.Inventory.CanOpen(loot.Items(press.Wreck.Part)) ? "inventory_cannot_open"
                : !loot.TryHold(press.Wreck.Part, player.Member.Id, player.Member.LootReveal.Volume) ? "hold_refused"
                : null;
            if (reason is null)
            {
                double requested = raid.WorldSeconds(now);
                _search = (press.Wreck, press.Frame, requested, now + loot.Settings.OpenSeconds);
                show(press.Wreck.Arc);
                player.ShowInteraction(Interaction(player, press.Wreck, LastInteractionEvent.AlignmentStarted, requested, loot) with { Immobilizes = true }, null);
            }
            else
            {
                raid.Arcs.DamageEvents.Add(new ArcDamageLogEntry(WorldArcs.WreckPressRejectedEventName, string.Create(CultureInfo.InvariantCulture,
                    $"player {player.Member.Id} arc {press.Wreck.Arc.Class.EnemyType}#{press.Wreck.Arc.Index} part {press.Wreck.Index} distance {distance:0} reason {reason} (clock {now:0.00})")));
            }
        }

        // The loot screen's call names the character's interactor.
        if (_search is not null)
        {
            player.ExportInteractor(sender);
        }

        if (_search is { } search)
        {
            if (player.MovedSince(search.Frame) || Gone(raid, search.Wreck.Arc) || !player.Member.Inventory.CanOpen(loot.Items(search.Wreck.Part)))
            {
                _search = null;
                loot.Release(search.Wreck.Part, player.Member.Id);
                show(search.Wreck.Arc);
                player.ShownInteractionEvent(LastInteractionEvent.Failed);
            }
            else if (now >= search.OpensAt && player.InteractorExported)
            {
                _search = null;
                Open(player, sender, loot, search.Wreck, search.RequestedAt, now, show);
            }
        }
        else if (_open is { } open)
        {
            if (DistanceTo(player, open) > _closeDistance || _closeRequested || Gone(raid, open.Arc))
            {
                Close(player, loot, now);
                show(open.Arc);
                player.SucceedInteraction();
                player.ShownInteractionEvent(LastInteractionEvent.Succeeded);
                sender.Queue(Bunches.Actor(ChannelLayout.Pawn,
                    raid.State.InteractorCall(player.Player, FunctionNames.ClientEndInteractionSuccessfullyImplementation, open.InteractionId, Arcs.PartInteractionClass).Write));
            }
            else
            {
                Reveal(player, loot, open, now);
            }
        }

        _closeRequested = false;
    }

    /// <summary>
    /// The player's connection closed, or their character went down or died: their search ends and the wreck they have open
    /// closes with what they left inside.
    /// </summary>
    /// <param name="player">The player's channels.</param>
    /// <returns>Whether a search or an open wreck ended.</returns>
    public bool Release(IPlayerChannelsContext player)
    {
        _press = null;
        _closeRequested = false;
        if (player.Raid.Arcs.WreckLoot is not { } loot)
        {
            return false;
        }

        if (_open is not null)
        {
            Close(player, loot, player.Raid.Clock());
            return true;
        }

        if (_search is not { } search)
        {
            return false;
        }

        _search = null;
        loot.Release(search.Wreck.Part, player.Member.Id);
        return true;
    }

    // The wreck was despawned, or fell out of the map.
    private static bool Gone(RaidWorld raid, WorldArc arc) => raid.Arcs.All[arc.Index].Destroyed;

    private static double DistanceTo(IPlayerChannelsContext player, Target wreck) =>
        player.InputPosition is { } position ? ArcRoutes.Distance(position, player.Raid.Arcs.WreckLocation(wreck.Arc, wreck.Index)) : 0;

    // The interaction as the character's interactor shows it: at the searched part, in that part's own axes, or for a giant that
    // walked, where the player is from the part.
    private static PawnInteraction Interaction(IPlayerChannelsContext player, Target wreck, LastInteractionEvent @event, double requestedAt, ArcWreckLoot loot, uint sequence = 0)
    {
        WorldArcs arcs = player.Raid.Arcs;
        Vector3D at = arcs.WreckLocation(wreck.Arc, wreck.Index);
        Vector3D from = player.InputPosition ?? at;
        return new PawnInteraction(wreck.InteractionId, @event, requestedAt, requestedAt, requestedAt + loot.Settings.OpenSeconds, sequence,
            arcs.WreckSearchPoint(wreck.Arc, wreck.Index) ?? new Vector3D(from.X - at.X, from.Y - at.Y, from.Z - at.Z));
    }

    // Opens the wreck, its unseen items hidden, and the client's loot screen on it.
    private void Open(IPlayerChannelsContext player, ReliableSender sender, ArcWreckLoot loot, Target wreck, double requestedAt, double now, Action<WorldArc> show)
    {
        RaidWorld raid = player.Raid;
        IReadOnlyList<ContainerItem?> items = loot.Items(wreck.Part);
        int container = ArcWreckLoot.ContainerId(wreck.Arc.Index, raid.Arcs.SearchedPartId(wreck.Arc, wreck.Index));
        IReadOnlyList<ItemSearchStatus>? statuses = _reveal.Start(container, items, now, loot.ViewOf(wreck.Part).Searched ? 0 : loot.Settings.RevealDelaySeconds,
            player.Member.LootReveal.DurationMultiplier);
        player.Member.Inventory.OpenWorldContainer(items, raid.GameData.Items.UnitWeights, statuses, container,
            _reveal.Interval);
        loot.Open(wreck.Part, raid.WorldSeconds(now));
        loot.SetSound(wreck.Part, _reveal.Sound(now));
        _open = wreck;
        double distance = DistanceTo(player, wreck);
        raid.Arcs.LogWreckOpened(wreck.Arc, wreck.Index, player.Member.Id, distance);

        // The prompt of a small wreck is at its middle; a large one is searched from its edge.
        _closeDistance = Math.Max(InteractionMovementParameters.StandardPromptDistance, distance) + LootInteractions.ServerPromptLeeway;
        show(wreck.Arc);
        sender.Queue(Bunches.Actor(ChannelLayout.Pawn,
            raid.State.InteractorCall(player.Player, FunctionNames.ClientOpenUiInteractionScreen, wreck.InteractionId, Arcs.PartInteractionClass).Write));
        player.RunInteraction(Interaction(player, wreck, LastInteractionEvent.Restaged, requestedAt, loot, player.NextInteractionSequence()));
        player.ShownInteractionEvent(LastInteractionEvent.Restaged);
    }

    // Shows the hidden slots whose reveal is due.
    private void Reveal(IPlayerChannelsContext player, ArcWreckLoot loot, Target wreck, double now)
    {
        RaidInventory inventory = player.Member.Inventory;
        LootStates states = player.Raid.LootStates;
        double chance = player.Member.LootReveal.DoubleRevealChance;
        while (_reveal.Next(now, inventory.LootItems, inventory.LootSearchStatuses, () => states.RollsDoubleReveal(chance)) is { } reveal)
        {
            inventory.RevealLootSlots(reveal.Revealed, reveal.Searching);
        }

        loot.SetSound(wreck.Part, _reveal.Sound(now));
    }

    // Closes the open wreck: the reveal stops and what the player left inside stays.
    private void Close(IPlayerChannelsContext player, ArcWreckLoot loot, double now)
    {
        RaidInventory inventory = player.Member.Inventory;
        _reveal.Stop(inventory.LootItems, inventory.LootSearchStatuses);
        loot.Close(_open!.Value.Part, player.Member.Id, inventory.CloseWorldContainer(), now);
        _open = null;
    }

    // A part of a wreck.
    private readonly record struct Target(WorldArc Arc, int Index)
    {
        public WreckPart Part => new(Arc.Index, Index);

        public ulong InteractionId => Arc.PartInteraction(Index);
    }
}
