using System.Collections.Immutable;
using Ares.Common.Game.Enemies;
using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Game;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Players;

/// <summary>
/// The map doors as one player sees them: the doors of the cells the client reports visible, with their state
/// changes, and the player's presses, holds, breaches and unlocks (a breach is loud to the raid's ARCs). Other players see the
/// player's presses, holds and breaches as the character's interaction. The doors come last among the families taking
/// interaction requests: they take every request the others left.
/// </summary>
internal sealed class PlayerDoors : ITimedFamily
{
    private const int MaxDoorsInFlight = 8;

    private readonly ChannelRange _channels;
    private Dictionary<int, (DoorChannel State, ReliableKey[] Keys)> _doors = [];
    private Dictionary<int, int> _revisions = [];
    private Dictionary<int, ReliableKey> _updates = [];
    private HashSet<int> _failed = [];

    // The doors taken out of the raid that the client was told of.
    private HashSet<int> _removed = [];
    private Dictionary<int, int> _breachRequests = [];
    private Dictionary<int, int> _unlockRequests = [];

    // The door this player breaches, or holds open, and the input frame of the press.
    private (int Door, bool Opens, uint Press)? _hold;

    /// <summary>Creates the doors of a connection that has none yet.</summary>
    /// <param name="channels">The doors' channels, one each.</param>
    public PlayerDoors(ChannelRange channels) => _channels = channels;

    private enum DoorChannel
    {
        Closed,
        Exporting,
        Opening,
        Open,
        Closing,
    }

    /// <summary>Door presses applied.</summary>
    public int Presses { get; private set; }

    /// <summary>Doors this player held open.</summary>
    public int HeldOpen { get; private set; }

    /// <summary>Door requests ignored (not a press, door not open on this connection, or still moving).</summary>
    public int IgnoredRequests { get; private set; }

    /// <summary>Door breaches started.</summary>
    public int Breaches { get; private set; }

    /// <summary>Door breaches this player stopped by moving.</summary>
    public int CancelledBreaches { get; private set; }

    /// <summary>Request values received on breach buttons, with their counts (a hold sends more than a press).</summary>
    public IReadOnlyDictionary<int, int> BreachRequests => _breachRequests;

    /// <summary>Doors unlocked.</summary>
    public int Unlocks { get; private set; }

    /// <summary>Unlock presses refused because the player lacked the unlock items.</summary>
    public int MissingKeys { get; private set; }

    /// <summary>Request values received on unlock buttons, with their counts.</summary>
    public IReadOnlyDictionary<int, int> UnlockRequests => _unlockRequests;

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerDoors copy = (PlayerDoors)MemberwiseClone();
        copy._doors = new Dictionary<int, (DoorChannel, ReliableKey[])>(_doors);
        copy._revisions = new Dictionary<int, int>(_revisions);
        copy._updates = new Dictionary<int, ReliableKey>(_updates);
        copy._failed = [.. _failed];
        copy._removed = [.. _removed];
        copy._breachRequests = new Dictionary<int, int>(_breachRequests);
        copy._unlockRequests = new Dictionary<int, int>(_unlockRequests);
        return copy;
    }

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel)
    {
        if (_channels.IndexOf(channel) is not { } index)
        {
            return false;
        }

        _failed.Add(index);
        return true;
    }

    /// <inheritdoc />
    public bool TryHandle(IPlayerChannelsContext player, InteractionRequest request, bool repeated, double now)
    {
        RaidWorld raid = player.Raid;
        // The door of the ambush has a breach of its own, and is the only one of its raid.
        BunkerInteraction? ambush = raid.Ambush?.Design.Breach;
        double breachHold = SkilledCharacter.BreachSeconds(player.Member.Skills, ambush?.HoldSeconds ?? DoorClasses.BreachHoldSeconds);
        if (raid.Doors.ByBreach(request.Target) is not null)
        {
            _breachRequests[request.Request] = _breachRequests.GetValueOrDefault(request.Request) + 1;
        }
        else if (raid.Doors.ByUnlock(request.Target) is not null)
        {
            _unlockRequests[request.Request] = _unlockRequests.GetValueOrDefault(request.Request) + 1;
        }

        // The request is a set of flags; a press has the press flag, with the take-out-raider-tool flag when
        // the breach is pressed with the tool holstered. Other flags are not decoded yet.
        if ((request.Request & PendulumInput.PressRequest) == 0)
        {
            IgnoredRequests++;
        }
        else if (UsableDoor(player, request.Target) is { } door && raid.DoorStates.Press(door.Index, now))
        {
            Presses++;
            double pressed = raid.WorldSeconds(now);
            double started = pressed + InteractionMovementParameters.DoorButtonAlignmentSeconds;
            player.ShowInteraction(new PawnInteraction(request.Target, LastInteractionEvent.AlignmentStarted, pressed, pressed, started, 0), started);
        }
        else if (!repeated && _hold is null && raid.Carryables.Hands(player.Member.Id).Object is null && UsableDoor(player, request.Target) is { } shut
            && raid.DoorStates.StartHold(shut.Index, player.Member.Id, shut.Buttons[0] == request.Target, now) is { } held)
        {
            _hold = (shut.Index, true, request.Frame);
            player.Member.Weapons.InteractionBlocksReload(request.Frame);
            double pressed = raid.WorldSeconds(now);
            player.ShowInteraction(new PawnInteraction(request.Target, LastInteractionEvent.AlignmentStarted, pressed, pressed, held.HoldStartsAt(pressed), 0, Immobilizes: true), null);
        }
        else if (BreachableDoor(player, request.Target) is { } barricaded && raid.DoorStates.StartBreach(barricaded.Index, now, breachHold))
        {
            Breaches++;
            _hold = (barricaded.Index, false, request.Frame);
            player.Member.Weapons.InteractionBlocksReload(request.Frame);
            double pressed = raid.WorldSeconds(now);
            player.ShowInteraction(new PawnInteraction(request.Target, LastInteractionEvent.AlignmentStarted, pressed, pressed, pressed + DoorClasses.BreachAlignmentSeconds, 0,
                Immobilizes: true), null, InteractNodeSource.Of(raid.GameData.Data, ambush?.AnimationContainer ?? raid.GameData.Data.Names.DoorBreachAnimation.Path, null, 0,
                DoorClasses.BreachAlignmentSeconds, breachHold, restages: false));
        }
        else if (UnlockableDoor(player, request.Target) is { } locked && Unlock(player, locked, request.Frame))
        {
            Unlocks++;
        }
        else
        {
            IgnoredRequests++;
            if (!repeated)
            {
                player.LogUnhandled(request);
            }
        }

        return true;
    }

    /// <inheritdoc />
    public bool Usable(IPlayerChannelsContext player, ulong target) =>
        UsableDoor(player, target) is not null || BreachableDoor(player, target) is not null || UnlockableDoor(player, target) is not null;

    /// <inheritdoc />
    /// <remarks>Of a door whose buttons' places the game data lacks, every press counts.</remarks>
    public PromptReach? ReachOf(IPlayerChannelsContext player, ulong target)
    {
        ArgumentNullException.ThrowIfNull(player);
        return player.Raid.Doors.PlaceOf(target) is { } place ? PromptReach.Of(place, InteractionMovementParameters.StationaryPromptDistance) : null;
    }

    /// <inheritdoc />
    /// <remarks>An unlock button is not among them: the presses on it that find no door to unlock are logged.</remarks>
    public bool Knows(IPlayerChannelsContext player, ulong target) => player.Raid.Doors.ByButton(target) is not null || player.Raid.Doors.ByBreach(target) is not null;

    /// <inheritdoc />
    public bool UsableWhileDowned(IPlayerChannelsContext player, ulong target)
    {
        DoorCatalog doors = player.Raid.Doors;
        string? component = doors.ByButton(target) is { } door ? DoorClasses.InteractionComponents[door.Buttons.ToList().IndexOf(target)]
            : doors.ByUnlock(target) is not null ? DoorClasses.UnlockInteractionComponent
            : doors.ByBreach(target) is not null ? DoorClasses.BreachInteractionComponent
            : null;
        return component is not null && DownedInteractable.Allows(DoorClasses.ActorClass, component);
    }

    /// <inheritdoc />
    /// <remarks>The game lets a character with full hands open and close doors, except the Harvester's, which players hold open.</remarks>
    public bool NeedsFreeHands(IPlayerChannelsContext player, ulong target) => player.Raid.Doors.ByBreach(target) is not null
        || (player.Raid.Doors.ByButton(target) is { } door && player.Raid.DoorStates.Held(door.Index) is not null);

    /// <inheritdoc />
    public bool ShowsOthersUsing(IPlayerChannelsContext player, ulong target) =>
        (player.Raid.Doors.ByButton(target) ?? player.Raid.Doors.ByBreach(target) ?? player.Raid.Doors.ByUnlock(target)) is { } door && Replicated(player, door);

    /// <inheritdoc />
    public bool HoldsFrames(IPlayerChannelsContext player) => _hold is not null;

    /// <inheritdoc />
    /// <remarks>Watches the movement axes of the player who breaches a door or holds one open after the start frame, and ends what is through.</remarks>
    public void FollowInput(IPlayerChannelsContext player, double now)
    {
        if (_hold is not { } hold)
        {
            return;
        }

        if (!Running(player))
        {
            _hold = null;
            player.HoldFrames(now + EndingSeconds(player.Raid, hold.Opens));
            player.ShownInteractionEvent(LastInteractionEvent.Succeeded);
            Succeed(player, hold.Door, hold.Opens, now);
            return;
        }

        if (!player.MovedSince(hold.Press))
        {
            return;
        }

        LetGo(player);
        CancelledBreaches += hold.Opens ? 0 : 1;
    }

    // How long the client plays the way out of what the player did at a door. The breach of the ambush ends with its whole film, in
    // which the player lies on the ground: a frame before it is over would stand them up.
    private static double EndingSeconds(RaidWorld raid, bool opens)
    {
        int container = !opens && raid.Ambush?.Design.Breach.AnimationContainer is { } path ? raid.GameData.Data.Movement.InteractNodeIndex(path) : -1;
        return container < 0 ? PlayerChannels.BreachEndingSeconds
            : raid.GameData.Data.Movement.InteractNodeContainers[container].Animations
                .FirstOrDefault(animation => animation.Type == InteractionAnimationType.DetachmentSuccess)?.Length ?? PlayerChannels.BreachEndingSeconds;
    }

    // Counts a door the player held open, or gives them what they get for the one they breached.
    private void Succeed(IPlayerChannelsContext player, int door, bool opens, double now)
    {
        if (opens)
        {
            HeldOpen++;
            return;
        }

        // A breached door can only be breached again with a Door Blocker on it, which must not make it give things over and over.
        bool first = player.Raid.DoorStates.FirstBreach(door);
        player.Raid.Interacted(player.Member, player.Raid.Doors.Doors[door].Breach, [GameNames.Interactions.BreachDoor], first);
        if (first)
        {
            PlayerBreaches.GiveItems(player, player.Raid.GameData.Data.Names.DoorBreachItems, now);
        }
    }

    // Whether the breach or hold of this player is still under way. Somebody else may hold the same door by now, once it has
    // closed again.
    private bool Running(IPlayerChannelsContext player) =>
        _hold is { } hold && (hold.Opens ? player.Raid.DoorStates.HeldBy(hold.Door, player.Member.Id) : player.Raid.DoorStates.Breaching(hold.Door));

    /// <inheritdoc />
    public InterruptionOutcome Interrupt(IPlayerChannelsContext player, ReliableSender sender, Interruption cause, double now) => LetGo(player);

    /// <inheritdoc />
    public void Release(IPlayerChannelsContext player) => LetGo(player);

    // The player's breach or hold ends unsuccessfully, and the door can be breached or held again, unless it was through already.
    private InterruptionOutcome LetGo(IPlayerChannelsContext player)
    {
        if (_hold is not { } hold)
        {
            return InterruptionOutcome.Nothing;
        }

        DoorStates doors = player.Raid.DoorStates;
        bool unfinished = Running(player);
        switch (unfinished)
        {
            case true when hold.Opens:
                doors.CancelHold(hold.Door);
                break;
            case true:
                doors.CancelBreach(hold.Door);
                break;
            default:
                Succeed(player, hold.Door, hold.Opens, player.Raid.Clock());
                break;
        }

        _hold = null;
        player.ShownInteractionEvent(unfinished ? LastInteractionEvent.Failed : LastInteractionEvent.Succeeded);
        return unfinished ? InterruptionOutcome.Failed : InterruptionOutcome.Nothing;
    }

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        // Replicates the doors of the cells the client reports visible: exports each door's path, opens its
        // channel with usable buttons, sends state changes, and closes the channel when the cell unloads or the door is gone.
        RaidWorld raid = player.Raid;
        // A breach is loud: ARCs in earshot hear it from the breaching player.
        if (_hold is { Opens: false } && Running(player))
        {
            raid.Arcs.HearWorldNoise(ArcWorldNoise.DoorBreach, player.RelevancePosition, now);
        }

        Func<ReliableKey, bool> pending = sender.Pending;
        int inFlight = _doors.Values.Count(door => door.Keys.Any(pending));
        foreach (Door door in raid.Doors.Doors)
        {
            (DoorChannel state, ReliableKey[] keys) = _doors.GetValueOrDefault(door.Index, (DoorChannel.Closed, []));
            if (keys.Any(pending))
            {
                continue;
            }

            int channel = _channels.Channel(door.Index);
            (DoorState value, int revision, _) = raid.DoorStates.Get(door.Index);
            switch (state)
            {
                case DoorChannel.Exporting:
                    (state, keys) = (DoorChannel.Opening, [sender.Queue(raid.Doors.OpenBunch(door, channel, sender.NextSequence(channel), raid.DoorStates.Buttons(door.Index), value))]);
                    _revisions[door.Index] = revision;
                    break;
                case DoorChannel.Opening:
                    (state, keys) = (DoorChannel.Open, []);
                    break;
                case DoorChannel.Closing:
                    (state, keys) = (DoorChannel.Closed, []);
                    break;
            }

            // The client takes a door out of its level when the channel closes for good. It has the door again after the level
            // has loaded again, and is told again.
            bool visible = player.LevelVisible(door.Cell);
            if (!visible)
            {
                _removed.Remove(door.Index);
            }

            bool wanted = raid.DoorStates.Present(door.Index) && visible && !_failed.Contains(door.Index) && !_removed.Contains(door.Index);
            switch (state)
            {
                case DoorChannel.Open when wanted && raid.DoorStates.Removed(door.Index):
                    (state, keys) = (DoorChannel.Closing, [sender.Queue(Bunches.Close(channel, Bunches.Destroyed))]);
                    _updates.Remove(door.Index);
                    _removed.Add(door.Index);
                    break;
                case DoorChannel.Closed when wanted && inFlight < MaxDoorsInFlight:
                    (state, keys) = (DoorChannel.Exporting, [.. raid.Doors.ExportBunches(door, player.PlacedLevelNames).Select(sender.Queue)]);
                    inFlight++;
                    break;
                case DoorChannel.Open when !wanted:
                    (state, keys) = (DoorChannel.Closing, [sender.Queue(Bunches.Close(channel, Bunches.LevelUnloaded))]);
                    _updates.Remove(door.Index);
                    break;
                case DoorChannel.Open when revision != _revisions.GetValueOrDefault(door.Index)
                    && (!_updates.TryGetValue(door.Index, out ReliableKey update) || !sender.Pending(update)):
                    _updates[door.Index] = sender.Queue(raid.Doors.UpdateBunch(door, channel, value, raid.DoorStates.Buttons(door.Index)));
                    _revisions[door.Index] = revision;
                    break;
            }

            // A door without an entry is closed with nothing pending, which keeps the table (copied with the connection
            // state) to the doors the client has or is getting.
            if (state == DoorChannel.Closed && keys.Length == 0)
            {
                _doors.Remove(door.Index);
            }
            else
            {
                _doors[door.Index] = (state, keys);
            }
        }
    }

    // The door of a button the client may use: possessed, door replicated on this connection, cell visible,
    // and the door not barricaded, locked or without power.
    private Door? UsableDoor(IPlayerChannelsContext player, ulong button) =>
        player.Raid.Doors.ByButton(button) is { } door && door.Off != button && Replicated(player, door) && player.Raid.DoorStates.Usable(door.Index) ? door : null;

    // The door of a breach button the client may use: replicated as above and still barricaded.
    private Door? BreachableDoor(IPlayerChannelsContext player, ulong button) =>
        player.Raid.Doors.ByBreach(button) is { } door && Replicated(player, door) && player.Raid.DoorStates.Breachable(door.Index) ? door : null;

    // The door of an unlock button the client may use: replicated as above and still locked.
    private Door? UnlockableDoor(IPlayerChannelsContext player, ulong button) =>
        player.Raid.Doors.ByUnlock(button) is { } door && Replicated(player, door) && player.Raid.DoorStates.Unlockable(door.Index) ? door : null;

    // Unlocks a door when the player carries every unlock item, then takes those the door consumes: a refused unlock
    // takes nothing.
    private bool Unlock(IPlayerChannelsContext player, Door door, uint frame)
    {
        RaidInventory inventory = player.Member.Inventory;
        if (!UnlockKeys.Carried(inventory, door.Keys))
        {
            MissingKeys++;
            return false;
        }

        if (!player.Raid.DoorStates.Unlock(door.Index))
        {
            return false;
        }

        if (UnlockKeys.Consume(inventory, door.Keys))
        {
            player.InventoryChangedAt(frame);
        }

        if (door is not { Unlock: { } target, Class: { } cls }
            || !player.Raid.GameData.QuestTargets.Classes.TryGetValue(cls, out ImmutableArray<QuestInteraction> uses))
        {
            return true;
        }

        string[] interactions = [.. uses.Where(use => use is { Limited: false, Component: DoorClasses.UnlockInteractionComponent }).SelectMany(use => use.Quests).Distinct(StringComparer.Ordinal)];
        if (interactions.Length > 0)
        {
            player.Raid.Interacted(player.Member, target, interactions, first: true);
        }

        return true;
    }

    private bool Replicated(IPlayerChannelsContext player, Door door) =>
        player.Phase == DeliveryPhase.Possessed && !_failed.Contains(door.Index)
        && _doors.GetValueOrDefault(door.Index).State == DoorChannel.Open && player.LevelVisible(door.Cell);
}
