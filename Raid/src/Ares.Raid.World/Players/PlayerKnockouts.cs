using Ares.Raid.Transport;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Replication;

namespace Ares.Raid.World.Players;

/// <summary>
/// The other players' downed characters as one player finishes or revives them: a press on a downed character's knockout
/// interaction (usable by anyone outside that character's squad) starts a hold of
/// <see cref="PlayerDownedDefaults.KnockoutHoldDuration"/>, while a press on a downed squadmate's revive interaction
/// starts a hold of <see cref="PlayerVitals.ReviveSeconds"/>. The client runs the hold itself while the server times it.
/// Other players see the hold as the character's interaction and the downed character's knockout or revive as ongoing.
/// Moving, taking damage, going out of reach or going down stops the hold, as does the downed character dying or getting
/// up otherwise; once a knockout completes, the downed character dies (killed by this player) and its body can be
/// looted, and once a revive completes, the squadmate gets up with <see cref="PlayerDowning.ReviveHealth"/>.
/// </summary>
internal sealed class PlayerKnockouts : ITimedFamily
{
    // The player's press on a downed character's knockout or revive waiting for its start (the downed player, whether it
    // is a revive, and the input frame of the press), and the interaction this player holds: the downed player, their
    // interaction id, whether it is a revive, the input frame of the press and the end of this player's hit log when the hold
    // started.
    private (long Victim, bool Revive, uint Frame)? _press;
    private (long Victim, ulong Interaction, bool Revive, uint Press, long Hits)? _hold;

    /// <summary>Knockouts this player completed.</summary>
    public int Completed { get; private set; }

    /// <summary>Knockouts this player started that stopped before completing.</summary>
    public int Interrupted { get; private set; }

    /// <summary>Revives this player completed.</summary>
    public int RevivesCompleted { get; private set; }

    /// <summary>Revives this player started that stopped before completing.</summary>
    public int InterruptedRevives { get; private set; }

    /// <summary>Presses on downed characters' knockout or revive interactions refused (wrong squad, taken, out of reach).</summary>
    public int Refused { get; private set; }

    /// <inheritdoc />
    public IPlayerFamily Copy() => (PlayerKnockouts)MemberwiseClone();

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel) => false;

    /// <inheritdoc />
    public bool TryHandle(IPlayerChannelsContext player, InteractionRequest request, bool repeated, double now)
    {
        if (DownedOf(player, request.Target) is not { } downed)
        {
            return false;
        }

        if ((request.Request & PendulumInput.PressRequest) == 0)
        {
            if (!repeated && (request.Request & PendulumInput.LastInteractionSuccessfulFlag) == 0
                && (_hold?.Victim == downed.Victim.Id || _press?.Victim == downed.Victim.Id))
            {
                LetGo(player);
            }

            return true;
        }

        if (repeated || _hold?.Victim == downed.Victim.Id)
        {
            return true;
        }

        if (request.Target == downed.Interactions.Knockout && _hold is null && MayKnockOut(player, downed.Victim))
        {
            _press = (downed.Victim.Id, false, request.Frame);
            // The hold immobilizes the character, which blocks reloading from the press.
            player.Member.Weapons.InteractionBlocksReload(request.Frame);
        }
        else if (request.Target == downed.Interactions.Revive && _hold is null && MayRevive(player, downed.Victim))
        {
            _press = (downed.Victim.Id, true, request.Frame);
            player.Member.Weapons.InteractionBlocksReload(request.Frame);
        }
        else
        {
            Refused++;
        }

        return true;
    }

    /// <inheritdoc />
    public bool Usable(IPlayerChannelsContext player, ulong target)
    {
        if (DownedOf(player, target) is not { } downed)
        {
            return false;
        }

        if (target == downed.Interactions.Knockout)
        {
            return _hold is { Revive: false } held && held.Victim == downed.Victim.Id
                || (_hold is null && MayKnockOut(player, downed.Victim));
        }

        return target == downed.Interactions.Revive
            && (_hold is { Revive: true } reviveHeld && reviveHeld.Victim == downed.Victim.Id
                || (_hold is null && MayRevive(player, downed.Victim)));
    }

    /// <inheritdoc />
    public bool Knows(IPlayerChannelsContext player, ulong target) => DownedOf(player, target) is not null;

    /// <inheritdoc />
    public bool UsableWhileDowned(IPlayerChannelsContext player, ulong target) => false;

    /// <inheritdoc />
    public bool HoldsFrames(IPlayerChannelsContext player) => _hold is not null;

    /// <inheritdoc />
    /// <remarks>
    /// The client was given the knockout and revive interactions of its own character or of another player's character it
    /// has, once that character went down.
    /// </remarks>
    public bool ShowsOthersUsing(IPlayerChannelsContext player, ulong target)
    {
        RaidWorld raid = player.Raid;
        foreach (RaidPlayer other in raid.Players)
        {
            if (other.Vitals.Status == PlayerStateStatus.Alive || raid.State.FindPlayer(other.Id) is not { } actors
                || (other.Id != player.Member.Id && !player.Mapped(actors.Pawn)))
            {
                continue;
            }

            DownedInteractions interactions = raid.State.DownedInteractionsOf(actors);
            if (interactions.Knockout == target || interactions.Revive == target)
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        if (_press is null && _hold is null)
        {
            return;
        }

        player.ExportInteractor(sender);
        if (_press is { } press)
        {
            _press = null;
            Start(player, press.Victim, press.Revive, press.Frame, now);
        }

        if (_hold is not { } hold)
        {
            return;
        }

        RaidWorld raid = player.Raid;
        RaidPlayer? victim = raid.Player(hold.Victim);
        double? completesAt = hold.Revive
            ? victim?.Vitals.Reviving is { } revive && revive.Reviver == player.Member.Id ? revive.CompletesAt : null
            : victim?.Vitals.Knockout is { } knockout && knockout.Attacker == player.Member.Id ? knockout.CompletesAt : null;

        if (completesAt is null)
        {
            // The downed character died or got up otherwise, or left the raid.
            Stop(player, sender, victim, true);
        }
        else if (player.Member.Hits.End > hold.Hits || player.Member.Vitals.Status != PlayerStateStatus.Alive || !InReach(player, victim!))
        {
            Stop(player, sender, victim, true);
        }
        else if (player.MovedSince(hold.Press))
        {
            // Movement input stops the hold on the client's side already.
            Stop(player, sender, victim, false);
        }
        else if (raid.WorldSeconds(now) >= completesAt.Value && player.InteractorExported)
        {
            Complete(player, sender, victim!, hold.Interaction, hold.Revive, now);
        }
    }

    /// <inheritdoc />
    public InterruptionOutcome Interrupt(IPlayerChannelsContext player, ReliableSender sender, Interruption cause, double now) => LetGo(player);

    /// <inheritdoc />
    public void Release(IPlayerChannelsContext player) => LetGo(player);

    // The knockout or revive the player holds stops, and the downed character stays downed.
    private InterruptionOutcome LetGo(IPlayerChannelsContext player)
    {
        _press = null;
        if (_hold is not { } hold)
        {
            return InterruptionOutcome.Nothing;
        }

        _hold = null;
        if (hold.Revive)
        {
            InterruptedRevives++;
            player.Raid.Player(hold.Victim)?.Vitals.InterruptRevive(player.Member.Id);
        }
        else
        {
            Interrupted++;
            player.Raid.Player(hold.Victim)?.Vitals.InterruptKnockout(player.Member.Id);
        }

        player.ShownInteractionEvent(LastInteractionEvent.Failed);
        return InterruptionOutcome.Failed;
    }

    // Starts the knockout or revive pressed when the downed character may still be targeted by this player.
    private void Start(IPlayerChannelsContext player, long victimId, bool revive, uint frame, double now)
    {
        RaidWorld raid = player.Raid;
        if (raid.Player(victimId) is not { } victim || raid.State.FindPlayer(victimId) is not { } actors)
        {
            Refused++;
            return;
        }

        DownedInteractions interactions = raid.State.DownedInteractionsOf(actors);
        double started = raid.WorldSeconds(now);
        if (revive)
        {
            if (!MayRevive(player, victim) || victim.Vitals.ReviveSeconds is not { } duration
                || !victim.Vitals.StartRevive(player.Member.Id, duration))
            {
                Refused++;
                return;
            }

            _hold = (victimId, interactions.Revive, true, frame, player.Member.Hits.End);
            player.ShowInteraction(new PawnInteraction(interactions.Revive, LastInteractionEvent.AlignmentStarted, started, started, started, 0, Immobilizes: true), null);
            return;
        }

        if (!MayKnockOut(player, victim) || !victim.Vitals.StartKnockout(player.Member.Id))
        {
            Refused++;
            return;
        }

        _hold = (victimId, interactions.Knockout, false, frame, player.Member.Hits.End);
        PawnMotion? lying = victim.Motion?.Motion;
        InteractNodeSource? node = InteractNodeSource.Of(raid.GameData.Data, raid.GameData.Data.Names.KnockoutAnimation.Path, lying?.Position, lying?.Yaw ?? 0, 0,
            PlayerDownedDefaults.KnockoutHoldDuration, restages: false);
        player.ShowInteraction(new PawnInteraction(interactions.Knockout, LastInteractionEvent.AlignmentStarted, started, started, started, 0, Immobilizes: true), null, node);
    }

    // The hold stops before completing: the downed character stays downed and its interaction is idle again; when the server
    // stopped it, the client is told its interaction ended unsuccessfully.
    private void Stop(IPlayerChannelsContext player, ReliableSender sender, RaidPlayer? victim, bool tellClient)
    {
        (_, ulong interaction, bool revive, _, _) = _hold!.Value;
        _hold = null;
        if (revive)
        {
            InterruptedRevives++;
            victim?.Vitals.InterruptRevive(player.Member.Id);
        }
        else
        {
            Interrupted++;
            victim?.Vitals.InterruptKnockout(player.Member.Id);
        }

        player.ShownInteractionEvent(LastInteractionEvent.Failed);
        if (tellClient && player.InteractorExported)
        {
            sender.Queue(Bunches.Actor(ChannelLayout.Pawn, player.Raid.State.InteractorCall(player.Player,
                FunctionNames.ClientEndInteractionUnsuccessfullyImplementation, interaction, DownedProtocol.InteractionClass).Write));
        }
    }

    // The hold completed: a knockout kills the downed character, a revive gets the squadmate back up.
    private void Complete(IPlayerChannelsContext player, ReliableSender sender, RaidPlayer victim, ulong interaction, bool revive, double now)
    {
        _hold = null;
        bool ok = revive
            ? victim.Vitals.CompleteRevive(player.Member.Id)
            : victim.Vitals.CompleteKnockout(player.Member.Id);
        if (!ok)
        {
            if (revive)
            {
                InterruptedRevives++;
            }
            else
            {
                Interrupted++;
            }

            player.ShownInteractionEvent(LastInteractionEvent.Failed);
            return;
        }

        if (revive)
        {
            RevivesCompleted++;
            player.Raid.Revived(player.Member, victim);
            victim.RevivalCloud?.Trigger(victim.Vitals, player.Raid.WorldSeconds(now), victim.Motion?.Motion.Position);
        }
        else
        {
            Completed++;
        }

        player.ShownInteractionEvent(LastInteractionEvent.Succeeded);
        sender.Queue(Bunches.Actor(ChannelLayout.Pawn, player.Raid.State.InteractorCall(player.Player,
            FunctionNames.ClientEndInteractionSuccessfullyImplementation, interaction, DownedProtocol.InteractionClass).Write));
        player.ExtendFrameHold(now + PlayerChannels.BreachEndingSeconds);
    }

    // Whether this player may knock out a downed character now: it is downed with nobody else knocking it out or reviving
    // it, it is not in this player's squad (the knockout's access is for players outside the squad), this player is within
    // reach, it is not invulnerable and they may hurt it.
    private static bool MayKnockOut(IPlayerChannelsContext player, RaidPlayer victim) =>
        victim is { Invulnerable: false, Vitals: { IsDbno: true, Knockout: null, Reviving: null } } && player.Raid.State.FindPlayer(victim.Id) is { } actors
        && actors.Squad != player.Player.Squad && InReach(player, victim) && player.Raid.CanHurt(player.Member.Id, victim);

    // Whether this player may revive a downed character now: it is downed with nobody knocking it out or reviving it, it
    // is in this player's squad, it has a revive duration, and this player is within reach.
    private static bool MayRevive(IPlayerChannelsContext player, RaidPlayer victim) =>
        victim.Vitals is { IsDbno: true, Knockout: null, Reviving: null, ReviveSeconds: > 0 } && player.Raid.State.FindPlayer(victim.Id) is { } actors
        && actors.Squad == player.Player.Squad && InReach(player, victim);

    // Whether this player is within the prompt distance (with the server's leeway) of the downed character; a position not
    // known yet counts as within reach.
    private static bool InReach(IPlayerChannelsContext player, RaidPlayer victim)
    {
        if (player.InputPosition is not { } position || victim.Motion?.Motion.Position is not { } lying)
        {
            return true;
        }

        const double Reach = InteractionMovementParameters.StandardPromptDistance + InteractionMovementParameters.DistanceLeeway;
        return Distance(position, lying) <= Reach;
    }

    // The downed player whose knockout or revive interaction this is, with their interactions, when the client has their
    // character: another player's character that is downed, shown on this connection.
    private static (RaidPlayer Victim, DownedInteractions Interactions)? DownedOf(IPlayerChannelsContext player, ulong interaction)
    {
        RaidWorld raid = player.Raid;
        foreach (RaidPlayer other in raid.Players)
        {
            if (other.Id == player.Member.Id || !other.Vitals.IsDbno || raid.State.FindPlayer(other.Id) is not { } actors || !player.Mapped(actors.Pawn))
            {
                continue;
            }

            DownedInteractions interactions = raid.State.DownedInteractionsOf(actors);
            if (interactions.Knockout == interaction || interactions.Revive == interaction)
            {
                return (other, interactions);
            }
        }

        return null;
    }

    private static double Distance(Vector3D a, Vector3D b) =>
        Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)) + ((a.Z - b.Z) * (a.Z - b.Z)));
}
