using Ares.Raid.Transport;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

/// <summary>
/// The other players' bodies as one player loots them: a press on a body's loot interaction (usable once its character is
/// dead, without a hold) opens its items as a world container among the player's own, as a loot container's opening does:
/// the body's item container names the open container, and the client's loot screen opens. Like a loot container's, the
/// body's items the player has not seen in it are searched (<see cref="LootReveal"/>) with a container's default timing:
/// after the open delay of a search interaction that sets none, one slot at a time is revealed, at the player's reveal
/// speed, and the body's item container plays the search's sound. The
/// player takes and leaves items with the ordinary inventory requests; closing the looting menu or walking away closes the
/// body, which keeps what was left inside, and stops the search: the items the player saw stay revealed on a reopen. One
/// player at a time has a body open; each player searches it on their own. The other players hear the search.
/// </summary>
internal sealed class PlayerBodyLoot : ILootingFamily
{
    // The player's press on a body waiting for its opening (the body's owner), the bodies whose item container the client
    // has named or is being sent the name of, the open body (its owner and the container id the player sees), whether
    // the client closed its looting menu, the search of the bodies' items, the open body's sound the client has, and the
    // sounds of the bodies others search (by the body's owner; silent when missing).
    private long? _press;
    private Dictionary<long, ReliableKey> _naming = [];
    private Dictionary<long, (ItemContainerSoundState State, double Volume)> _heard = [];
    private (long Owner, int ItemContainer)? _open;
    private bool _closeRequested;
    private LootReveal _reveal = new();
    private ItemContainerSoundState _sound;

    /// <summary>Bodies this player opened.</summary>
    public int Opens { get; private set; }

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerBodyLoot copy = (PlayerBodyLoot)MemberwiseClone();
        copy._naming = new Dictionary<long, ReliableKey>(_naming);
        copy._heard = new Dictionary<long, (ItemContainerSoundState State, double Volume)>(_heard);
        copy._reveal = _reveal.Copy();
        return copy;
    }

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel) => false;

    /// <inheritdoc />
    public bool ClosesMenu(IPlayerChannelsContext player, InteractionRequest request)
    {
        if (_open is null || (request.Request & PendulumInput.LootingMenuClosedRequest) == 0)
        {
            return false;
        }

        _closeRequested = true;
        return true;
    }

    /// <inheritdoc />
    public bool TryHandle(IPlayerChannelsContext player, InteractionRequest request, bool repeated, double now)
    {
        if (BodyOf(player, request.Target) is not { } owner)
        {
            return false;
        }

        if (!repeated && (request.Request & PendulumInput.PressRequest) != 0 && _open is null)
        {
            _press = owner.Id;
        }

        return true;
    }

    /// <inheritdoc />
    public bool Usable(IPlayerChannelsContext player, ulong target) => BodyOf(player, target) is not null;

    /// <inheritdoc />
    public bool Knows(IPlayerChannelsContext player, ulong target) => Usable(player, target);

    /// <inheritdoc />
    public bool UsableWhileDowned(IPlayerChannelsContext player, ulong target) => false;

    /// <inheritdoc />
    public bool NeedsFreeHands(IPlayerChannelsContext player, ulong target) => Knows(player, target);

    /// <inheritdoc />
    public bool ShowsOthersUsing(IPlayerChannelsContext player, ulong target) => Usable(player, target);

    /// <inheritdoc />
    /// <remarks>A body opens at the press: the player does not go through a search of it first.</remarks>
    public bool HoldsFrames(IPlayerChannelsContext player) => false;

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        RaidWorld raid = player.Raid;
        double world = raid.WorldSeconds(now);
        ServiceOthersSearches(player, sender, world);
        if (_press is { } pressed)
        {
            if (raid.Player(pressed) is not { Body: { } body } owner || raid.State.FindPlayer(pressed) is not { } dead || !body.Present(world))
            {
                _press = null;
            }
            else if (Named(player, sender, owner, dead))
            {
                // Another player looting the body keeps it closed to this one, and so does an inventory without room for any of it.
                bool first = body.OpenedAt is null;
                IReadOnlyList<ContainerItem?> items = [.. body.Items.Take(player.Member.Inventory.RoomFor(body.Items))];
                if (items.Count != 0 && body.TryOpen(player.Member.Id, world, items.Count))
                {
                    Open(player, sender, owner, dead, items, now);
                    body.PlaySearch(player.Member.Id, _sound, player.Member.LootReveal.Volume);
                    raid.Interacted(player.Member, raid.State.DownedInteractionsOf(dead).Loot, [GameNames.Interactions.LootRaider], first);
                }

                _press = null;
            }
        }

        if (_open is not { } open)
        {
            _closeRequested = false;
            return;
        }

        RaidPlayer? openOwner = raid.Player(open.Owner);
        bool gone = openOwner is not { Vanished: false, Body: { } openBody } || !openBody.Present(world);
        bool away = player.InputPosition is { } position && openOwner?.Motion is { } motion
            && Distance(position, motion.Motion.Position) > InteractionMovementParameters.StandardPromptDistance + LootInteractions.ServerPromptLeeway;
        if (gone || away || _closeRequested)
        {
            Close(player, sender);
        }
        else if (openOwner is not null && raid.State.FindPlayer(open.Owner) is { } openDead)
        {
            Reveal(player, sender, openOwner, openDead, now);
        }

        _closeRequested = false;
    }

    /// <inheritdoc />
    /// <remarks>The body they have open closes with what they left inside.</remarks>
    public void Release(IPlayerChannelsContext player)
    {
        _press = null;
        if (_open is not { } open)
        {
            return;
        }

        RaidInventory inventory = player.Member.Inventory;
        _reveal.Stop(inventory.LootItems, inventory.LootSearchStatuses);
        player.Raid.Player(open.Owner)?.Body?.Close(player.Member.Id, inventory.CloseWorldContainer());
        _open = null;
        _sound = ItemContainerSoundState.None;
    }

    // Plays the other players' searches of the bodies the client has, as they start, change and end.
    private void ServiceOthersSearches(IPlayerChannelsContext player, ReliableSender sender, double world)
    {
        RaidWorld raid = player.Raid;
        foreach (RaidPlayer owner in raid.Players)
        {
            if (owner.Vanished)
            {
                // The client lost the body with everything it knew of it.
                _heard.Remove(owner.Id);
                _naming.Remove(owner.Id);
                continue;
            }

            if (owner.Id == player.Member.Id || owner.Body is not { } body || body.Looter == player.Member.Id
                || _heard.GetValueOrDefault(owner.Id, PlayerBody.Silent) == body.Sound || !body.Present(world)
                || raid.State.FindPlayer(owner.Id) is not { } dead || !player.Mapped(dead.Pawn) || !Named(player, sender, owner, dead))
            {
                continue;
            }

            (ItemContainerSoundState sound, double volume) = body.Sound;
            sender.Queue(Bunches.Actor(PawnChannel(raid, owner), raid.State.BodyContainerContent(dead, null, sound, volume).Write));
            _heard[owner.Id] = body.Sound;
        }
    }

    // The client has the body's item container named; names it once.
    private bool Named(IPlayerChannelsContext player, ReliableSender sender, RaidPlayer owner, WorldPlayer dead)
    {
        if (_naming.TryGetValue(owner.Id, out ReliableKey naming))
        {
            return !sender.Pending(naming);
        }

        (ObjectExports exports, ulong root) = player.Raid.State.BodyContainerExports(dead);
        _naming[owner.Id] = sender.Queue(Bunches.Exports(exports, [root]));
        return false;
    }

    // Opens the body's items among the player's containers, those the player has not seen in it hidden, shows the body's
    // item container naming them with its sound and its loot as used, and opens the client's loot screen on it.
    private void Open(IPlayerChannelsContext player, ReliableSender sender, RaidPlayer owner, WorldPlayer dead, IReadOnlyList<ContainerItem?> items, double now)
    {
        RaidWorld raid = player.Raid;
        IReadOnlyList<ItemSearchStatus>? statuses = _reveal.Start(owner.Id, items, now, LootInteractionDefaults.OpenDelaySeconds,
            player.Member.LootReveal.DurationMultiplier);
        int id = player.Member.Inventory.OpenWorldContainer(items, raid.GameData.Items.UnitWeights, statuses, revealTime: _reveal.Interval);
        _open = (owner.Id, id);
        _sound = _reveal.Sound(now);
        Opens++;
        DownedInteractions interactions = raid.State.DownedInteractionsOf(dead);
        sender.Queue(Bunches.Actor(PawnChannel(raid, owner), writer =>
        {
            raid.State.BodyContainerContent(dead, id, _sound, player.Member.LootReveal.Volume).Write(writer);
            raid.State.DownedInteractionContent(interactions.Loot, true, CurrentInteractionState.Ongoing).Write(writer);
        }));
        sender.Queue(Bunches.Actor(ChannelLayout.Pawn,
            raid.State.InteractorCall(player.Player, FunctionNames.ClientOpenUiInteractionScreen, interactions.Loot, DownedProtocol.LootInteractionClass).Write));
    }

    // Shows the open body's hidden slots whose reveal is due, and its sound when the search starts or ends.
    private void Reveal(IPlayerChannelsContext player, ReliableSender sender, RaidPlayer owner, WorldPlayer dead, double now)
    {
        RaidWorld raid = player.Raid;
        RaidInventory inventory = player.Member.Inventory;
        double chance = player.Member.LootReveal.DoubleRevealChance;
        while (_reveal.Next(now, inventory.LootItems, inventory.LootSearchStatuses, () => raid.LootStates.RollsDoubleReveal(chance)) is { } reveal)
        {
            inventory.RevealLootSlots(reveal.Revealed, reveal.Searching);
        }

        ItemContainerSoundState sound = _reveal.Sound(now);
        if (sound == _sound)
        {
            return;
        }

        _sound = sound;
        owner.Body?.PlaySearch(player.Member.Id, sound, player.Member.LootReveal.Volume);
        sender.Queue(Bunches.Actor(PawnChannel(raid, owner), raid.State.BodyContainerContent(dead, null, sound, player.Member.LootReveal.Volume).Write));
    }

    /// <inheritdoc />
    /// <remarks>The body it has open closes, keeping what it left inside, and its loot is usable again.</remarks>
    public InterruptionOutcome Interrupt(IPlayerChannelsContext player, ReliableSender sender, Interruption cause, double now)
    {
        _closeRequested = false;
        if (_open is null)
        {
            _press = null;
            return InterruptionOutcome.Nothing;
        }

        Close(player, sender, succeeded: false);
        return InterruptionOutcome.Failed;
    }

    // Closes the open body: the search stops, it keeps what the player left inside, its sound stops, its loot is usable
    // again and, when the player closed it, the interaction ends successfully.
    private void Close(IPlayerChannelsContext player, ReliableSender sender, bool succeeded = true)
    {
        RaidWorld raid = player.Raid;
        (long ownerId, _) = _open!.Value;
        Release(player);
        if (raid.Player(ownerId) is not { } owner || raid.State.FindPlayer(ownerId) is not { } dead)
        {
            return;
        }

        DownedInteractions interactions = raid.State.DownedInteractionsOf(dead);
        if (!owner.Vanished && owner.Body?.Present(raid.WorldSeconds(raid.Clock())) == true)
        {
            sender.Queue(Bunches.Actor(PawnChannel(raid, owner), writer =>
            {
                raid.State.BodyContainerContent(dead, null, ItemContainerSoundState.None, player.Member.LootReveal.Volume).Write(writer);
                raid.State.DownedInteractionContent(interactions.Loot, true, CurrentInteractionState.Idle).Write(writer);
            }));
        }

        if (!succeeded)
        {
            return;
        }

        sender.Queue(Bunches.Actor(ChannelLayout.Pawn,
            raid.State.InteractorCall(player.Player, FunctionNames.ClientEndInteractionSuccessfullyImplementation, interactions.Loot, DownedProtocol.LootInteractionClass).Write));
    }

    // The dead player whose body's loot interaction this is, when the client has that body: another player's character
    // that is a body still in the raid, shown on this connection.
    private static RaidPlayer? BodyOf(IPlayerChannelsContext player, ulong interaction)
    {
        RaidWorld raid = player.Raid;
        double world = raid.WorldSeconds(raid.Clock());
        foreach (RaidPlayer other in raid.Players)
        {
            if (other.Id != player.Member.Id && other is { Vanished: false, Body: { } body } && body.Present(world) && raid.State.FindPlayer(other.Id) is { } dead
                && player.Mapped(dead.Pawn) && raid.State.DownedInteractionsOf(dead).Loot == interaction)
            {
                return other;
            }
        }

        return null;
    }

    // The channel of another player's character on this connection.
    private static int PawnChannel(RaidWorld raid, RaidPlayer owner)
    {
        IReadOnlyList<RaidPlayer> players = raid.Players;
        int index = 0;
        while (index < players.Count && players[index].Id != owner.Id)
        {
            index++;
        }

        return raid.Channels.ObservedState(index) + 1;
    }

    private static double Distance(Vector3D a, Vector3D b) =>
        Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)) + ((a.Z - b.Z) * (a.Z - b.Z)));
}
