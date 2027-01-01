using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Players;

/// <summary>
/// The MultiProbe extraction points as one player sees them: each console and each capsule on its own channel, the
/// player's calls, and the player getting into a pod, out of it and leaving with it.
/// </summary>
internal sealed class PlayerMultiProbes : ITimedFamily
{
    private readonly ChannelRange _consoleChannels;
    private readonly ChannelRange _capsuleChannels;
    private Dictionary<int, (ActorChannel State, ReliableKey[] Keys)> _consoles = [];
    private Dictionary<int, MultiProbeConsoleState> _consoleStates = [];
    private Dictionary<int, (ActorChannel State, ReliableKey[] Keys)> _capsules = [];

    // The capsule on each capsule channel, as the client has it.
    private Dictionary<int, MultiProbeCapsule> _capsuleStates = [];
    private HashSet<int> _failed = [];
    private Ride? _ride;

    /// <summary>Creates the MultiProbe points of a connection that has none yet.</summary>
    /// <param name="consoles">The consoles' channels, one each.</param>
    /// <param name="capsules">The capsules' channels, <see cref="MultiProbeStates.CapsulesPerPoint"/> for each console.</param>
    public PlayerMultiProbes(ChannelRange consoles, ChannelRange capsules)
    {
        _consoleChannels = consoles;
        _capsuleChannels = capsules;
    }

    private enum ActorChannel
    {
        Closed,
        Exporting,
        Spawning,
        NamingComponents,
        SettingInteractions,
        Open,
        Closing,
    }

    private enum RideStage
    {
        // Getting into the pod.
        Entering,

        // In the pod.
        Seated,

        // Getting out of it.
        Exiting,
    }

    /// <summary>Consoles whose state this client has.</summary>
    public int Ready => _consoles.Values.Count(console => console.State == ActorChannel.Open);

    /// <summary>
    /// The MultiProbe points as this client has them, by console, as console:state@server world time it started, then each
    /// capsule as #number:state@its timestamp and the number of players in its pods.
    /// </summary>
    public string States => string.Join(' ', _consoleStates.OrderBy(entry => entry.Key)
        .Select(entry => $"{entry.Key}:{entry.Value.State}@{PlayerChannels.Seconds(entry.Value.ChangedAt)}")
        .Concat(_capsuleStates.OrderBy(entry => entry.Key)
            .Select(entry => $"#{entry.Value.Number}:{entry.Value.State}@{PlayerChannels.Seconds(entry.Value.Timestamp)}+{entry.Value.Engaged}")));

    /// <summary>Capsules this player called.</summary>
    public int Calls { get; private set; }

    /// <summary>Times this player started to get into a pod.</summary>
    public int Entries { get; private set; }

    /// <summary>Times this player stopped getting into a pod by moving.</summary>
    public int CancelledEntries { get; private set; }

    /// <summary>Times this player was in a pod.</summary>
    public int Boardings { get; private set; }

    /// <summary>Times this player got out of a pod again.</summary>
    public int Exits { get; private set; }

    /// <summary>Whether this player is in a pod, or gets in or out of one.</summary>
    public bool Riding => _ride is not null;

    /// <summary>Whether the character is in a pod: from when it got in until it is out.</summary>
    public bool InPod => _ride is { Stage: RideStage.Seated or RideStage.Exiting };

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerMultiProbes copy = (PlayerMultiProbes)MemberwiseClone();
        copy._consoles = new Dictionary<int, (ActorChannel, ReliableKey[])>(_consoles);
        copy._consoleStates = new Dictionary<int, MultiProbeConsoleState>(_consoleStates);
        copy._capsules = new Dictionary<int, (ActorChannel, ReliableKey[])>(_capsules);
        copy._capsuleStates = new Dictionary<int, MultiProbeCapsule>(_capsuleStates);
        copy._failed = [.. _failed];
        return copy;
    }

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel)
    {
        if (!_consoleChannels.Contains(channel) && !_capsuleChannels.Contains(channel))
        {
            return false;
        }

        _failed.Add(channel);
        return true;
    }

    /// <inheritdoc />
    /// <remarks>
    /// A frame would end the client's own climb into the pod or its climb out. A player who may get out and whose client focuses
    /// that interaction gets one, since the client only starts an interaction a frame said it may use; the frame carries the
    /// pose in the seat, or the client would stand up and walk out.
    /// Guess 13 (docs/content-files/extraction-capsules.md).
    /// </remarks>
    public bool HoldsFrames(IPlayerChannelsContext player) => _ride is { } ride && !(ride is { Stage: RideStage.Seated, MayLeave: true } && player.InputFocus == ride.AbortInteraction);

    /// <inheritdoc />
    public bool TryHandle(IPlayerChannelsContext player, InteractionRequest request, bool repeated, double now)
    {
        RaidWorld raid = player.Raid;
        if (raid.MultiProbes.Find(request.Target, raid.MultiProbeStates) is not { } target)
        {
            return false;
        }

        // The client runs the presses itself; the server decides what they do.
        if (repeated || (request.Request & PendulumInput.PressRequest) == 0 || !Usable(player, request.Target))
        {
            return true;
        }

        double at = raid.WorldSeconds(now);
        MultiProbeInteraction interaction = raid.MultiProbes.Shared(target.Role);
        switch (target.Role)
        {
            case MultiProbeRole.Summon when raid.MultiProbeStates.Call(target.Index, at):
                Calls++;
                Show(player, request.Target, interaction, at);
                player.ExtendFrameHold(now + interaction.EndsAt(0) + PlayerChannels.BreachEndingSeconds);
                break;
            case MultiProbeRole.Enter or MultiProbeRole.Reenter when raid.MultiProbeStates.Enter(target.Index, target.Pod, player.Member.Id, at):
                Entries++;
                _ride = new Ride(target, RideStage.Entering, request.Frame, at, MayLeave: false);
                Show(player, request.Target, interaction, at);
                player.Member.Weapons.InteractionBlocksReload(request.Frame);
                break;
            case MultiProbeRole.Abort when _ride is { } ride && raid.MultiProbeStates.Abort(player.Member.Id, at):
                _ride = ride with { Stage = RideStage.Exiting, Frame = request.Frame, PressedAt = at };
                Show(player, request.Target, interaction, at);
                break;
        }

        return true;
    }

    /// <inheritdoc />
    public bool Usable(IPlayerChannelsContext player, ulong target)
    {
        RaidWorld raid = player.Raid;
        if (player.Phase != DeliveryPhase.Possessed || raid.MultiProbes.Find(target, raid.MultiProbeStates) is not { } found)
        {
            return false;
        }

        if (found.Role == MultiProbeRole.Summon)
        {
            return _ride is null && Has(_consoles, found.Index) && !_failed.Contains(_consoleChannels.Channel(found.Index))
                && raid.MultiProbeStates.Get(found.Index).Summon == CurrentInteractionState.Idle;
        }

        if (raid.MultiProbeStates.Find(found.Index) is not { } capsule || !HasCapsule(capsule))
        {
            return false;
        }

        return found.Role switch
        {
            MultiProbeRole.Enter => _ride is null && capsule.Enter(found.Pod) == CurrentInteractionState.Idle,
            MultiProbeRole.Reenter => _ride is null && capsule.Reenter(found.Pod) == CurrentInteractionState.Idle,
            _ => _ride is { Stage: RideStage.Seated, MayLeave: true } ride && ride.AbortInteraction == target && capsule.Abort(found.Pod) == CurrentInteractionState.Idle,
        };
    }

    /// <inheritdoc />
    public bool Knows(IPlayerChannelsContext player, ulong target) => player.Raid.MultiProbes.Find(target, player.Raid.MultiProbeStates) is not null;

    /// <inheritdoc />
    public bool UsableWhileDowned(IPlayerChannelsContext player, ulong target) =>
        player.Raid.MultiProbes.Find(target, player.Raid.MultiProbeStates) is { } found
        && DownedInteractable.Allows(found.Role == MultiProbeRole.Summon ? MultiProbeClasses.PointClass : MultiProbeClasses.CapsuleClass,
            MultiProbeCatalog.Component(found.Role, found.Pod));

    /// <inheritdoc />
    public bool ShowsOthersUsing(IPlayerChannelsContext player, ulong target) => false;

    /// <inheritdoc />
    /// <remarks>Watches the player's movement axes after the press frame of getting into a closed pod, which is a hold.</remarks>
    public void FollowInput(IPlayerChannelsContext player, double now)
    {
        if (_ride is not { Stage: RideStage.Entering, Target.Role: MultiProbeRole.Enter } ride || !player.MovedSince(ride.Frame)
            || !player.Raid.MultiProbeStates.StopEntering(player.Member.Id, player.Raid.WorldSeconds(now)))
        {
            return;
        }

        CancelledEntries++;
        _ride = null;
        player.ShownInteractionEvent(LastInteractionEvent.Failed);
    }

    /// <inheritdoc />
    /// <remarks>
    /// A stunned or pushed character no longer gets into a pod, but stays in one it is in. A downed one keeps its pod, which
    /// the game lets it use while downed. A dead one leaves it to the others.
    /// </remarks>
    public InterruptionOutcome Interrupt(IPlayerChannelsContext player, ReliableSender sender, Interruption cause, double now)
    {
        switch (cause)
        {
            case Interruption.Downed when _ride is not null:
                return InterruptionOutcome.GoesOn;
            case Interruption.Died:
                Leave(player, now);
                break;
            case Interruption.Stunned or Interruption.Pushed when _ride is { Stage: RideStage.Entering } && player.Raid.MultiProbeStates.StopEntering(player.Member.Id, player.Raid.WorldSeconds(now)):
                _ride = null;
                player.ShownInteractionEvent(LastInteractionEvent.Failed);
                break;
        }

        return InterruptionOutcome.Nothing;
    }

    /// <summary>The character died, or the player left the raid or its connection closed: their pod is free for the others.</summary>
    /// <param name="player">The player's channels.</param>
    /// <param name="now">Raid clock.</param>
    public void Leave(IPlayerChannelsContext player, double now)
    {
        if (_ride is null)
        {
            return;
        }

        player.Raid.MultiProbeStates.Vacate(player.Member.Id, player.Raid.WorldSeconds(now));
        Seat(player, false);
        _ride = null;
    }

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        RaidWorld raid = player.Raid;
        if (raid.MultiProbeStates.Count == 0)
        {
            return;
        }

        Sound(raid, now);
        ServiceRide(player, sender, now);
        foreach (MultiProbeConsole console in raid.MultiProbes.Consoles)
        {
            ServiceConsole(player, sender, console);
            for (int place = 0; place < MultiProbeStates.CapsulesPerPoint; place++)
            {
                ServiceCapsule(player, sender, console.Index, place);
            }
        }
    }

    // ARCs in earshot of a loud capsule's landing spot hear it.
    private static void Sound(RaidWorld raid, double now)
    {
        for (int point = 0; point < raid.MultiProbeStates.Count; point++)
        {
            for (int place = 0; place < MultiProbeStates.CapsulesPerPoint; place++)
            {
                if (raid.MultiProbeStates.Capsule(point, place) is { } capsule
                    && capsule.Noise(raid.GameData.ExtractionCapsules, raid.GameData.Map.MultiProbeModel!, raid.WorldSeconds(now)) is { } noise)
                {
                    raid.Arcs.HearWorldNoise(noise, capsule.Spot.Location, now);
                }
            }
        }
    }

    // Other players see the character run an interaction from its press; a press of theirs succeeds at its time.
    private static void Show(IPlayerChannelsContext player, ulong target, MultiProbeInteraction interaction, double at)
    {
        double started = interaction.HoldStartsAt(at);
        string? container = MultiProbeCatalog.Container(interaction, player.Member.Vitals.IsDbno);
        player.ShowInteraction(new PawnInteraction(target, LastInteractionEvent.AlignmentStarted, at, at, started, 0, Immobilizes: interaction.HoldSeconds > 0),
            interaction.Type == StandardInteractionType.Press ? interaction.EndsAt(at) : null,
            InteractNodeSource.Of(player.Raid.GameData.Data, container, null, 0, interaction.AlignmentSeconds, interaction.HoldSeconds, restages: false));
    }

    // Follows this player's way into and out of a pod: the client is told how each interaction ended, and which one it may
    // use to get out while it may. Once the player is out of the raid with the capsule, the end of their round follows.
    private void ServiceRide(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        RaidWorld raid = player.Raid;
        if (_capsuleStates.Count != 0)
        {
            player.ExportInteractor(sender);
        }

        if (_ride is not { } ride || !player.InteractorExported || raid.MultiProbeStates.Departure(player.Member.Id) is not null)
        {
            return;
        }

        MultiProbeCapsule? capsule = raid.MultiProbeStates.Find(ride.Target.Index);
        MultiProbePod? pod = capsule?.Pods[ride.Target.Pod] is { } used && used.Player == player.Member.Id ? used : null;
        switch (ride.Stage)
        {
            case RideStage.Entering when pod is { Occupied: true }:
                Boardings++;
                Seat(player, true);
                ride = ride with { Stage = RideStage.Seated };
                Succeed(player, sender, now, ride.Target.Role, ride);
                break;
            case RideStage.Entering when pod is null:
                Fail(player, sender, now, ride.Target.Role, ride);
                _ride = null;
                return;
            case RideStage.Exiting when pod is null:
                Exits++;
                Seat(player, false);
                Succeed(player, sender, now, MultiProbeRole.Abort, ride);
                Allow(player, sender, null);
                _ride = null;
                return;
            case RideStage.Exiting when pod is { Phase: MultiProbePodPhase.Inside }:
                // The capsule left first.
                ride = ride with { Stage = RideStage.Seated };
                Fail(player, sender, now, MultiProbeRole.Abort, ride);
                break;
        }

        bool mayLeave = capsule is { Usable: true } && pod is { Phase: MultiProbePodPhase.Inside or MultiProbePodPhase.Exiting };
        if (mayLeave != ride.MayLeave)
        {
            Allow(player, sender, mayLeave ? ride.AbortInteraction : null);
            ride = ride with { MayLeave = mayLeave };
        }

        _ride = ride;
    }

    // The character sits down in its pod or is out of it, which the game does in PreparePlayerForExtract and AbortPrepareForExtract:
    // the seat holds it (PlayerChannels.ServiceSeated), stops its bleeding and hides it from ARCs, and nothing hurts it there.
    private static void Seat(IPlayerChannelsContext player, bool seated)
    {
        player.Member.Seated = seated;
        player.Member.Sheltered = seated && player.Raid.GameData.ExtractionCapsules.PodProtection;
        player.Member.Vitals.HoldBleed(BleedHolds.Seat, seated);
    }

    // The interaction ended successfully: the character's interactor gets it with its animation set and its end, and no pawn
    // frame is sent until its ending has played.
    private static void Succeed(IPlayerChannelsContext player, ReliableSender sender, double now, MultiProbeRole role, Ride ride)
    {
        RaidWorld raid = player.Raid;
        MultiProbeInteraction interaction = raid.MultiProbes.Shared(role);
        ulong target = MultiProbeCatalog.Interaction(ride.Target.Index, role, ride.Target.Pod);
        player.RunInteraction(new PawnInteraction(target, LastInteractionEvent.Succeeded, ride.PressedAt, ride.PressedAt, interaction.HoldStartsAt(ride.PressedAt),
            player.NextInteractionSequence(), Animation: raid.MultiProbes.Animation(interaction, player.Member.Vitals.IsDbno)));
        End(player, sender, now, FunctionNames.ClientEndInteractionSuccessfullyImplementation, target);
        player.ShownInteractionEvent(LastInteractionEvent.Succeeded);
    }

    private static void Fail(IPlayerChannelsContext player, ReliableSender sender, double now, MultiProbeRole role, Ride ride)
    {
        End(player, sender, now, FunctionNames.ClientEndInteractionUnsuccessfullyImplementation, MultiProbeCatalog.Interaction(ride.Target.Index, role, ride.Target.Pod));
        player.ShownInteractionEvent(LastInteractionEvent.Failed);
    }

    private static void End(IPlayerChannelsContext player, ReliableSender sender, double now, string function, ulong target)
    {
        sender.Queue(Bunches.Actor(ChannelLayout.Pawn, player.Raid.State.InteractorCall(player.Player, function, target, MultiProbeClasses.InteractionClass).Write));
        player.ExtendFrameHold(now + PlayerChannels.BreachEndingSeconds);
    }

    // Lets the client use the interaction that gets it out of its pod, as the only one it may focus, or none again. Guess 7
    // (docs/content-files/extraction-capsules.md): the server offers the way out like this.
    private static void Allow(IPlayerChannelsContext player, ReliableSender sender, ulong? interaction) =>
        player.ShowAccess(sender, player.Access with { WayOut = interaction });

    // Gives the client a console of a level it has: exports its interaction by path, then opens its channel with its state.
    // The channel gets every later change, and closes when the level unloads.
    private void ServiceConsole(IPlayerChannelsContext player, ReliableSender sender, MultiProbeConsole console)
    {
        (ActorChannel state, ReliableKey[] keys) = _consoles.GetValueOrDefault(console.Index, (ActorChannel.Closed, []));
        if (Array.Exists(keys, sender.Pending))
        {
            return;
        }

        int channel = _consoleChannels.Channel(console.Index);
        MultiProbeCatalog catalog = player.Raid.MultiProbes;
        MultiProbeConsoleState value = player.Raid.MultiProbeStates.Get(console.Index);
        bool present = player.LevelVisible(console.Placement.Cell);
        switch (state)
        {
            case ActorChannel.Closed when present && !_failed.Contains(channel):
                (state, keys) = (ActorChannel.Exporting, [.. catalog.ExportBunches(console).Select(sender.Queue)]);
                break;
            case ActorChannel.Exporting:
                (state, keys) = (ActorChannel.Spawning, [sender.Queue(catalog.OpenBunch(console, channel, sender.NextSequence(channel), value))]);
                _consoleStates[console.Index] = value;
                break;
            case ActorChannel.Spawning:
                (state, keys) = (ActorChannel.Open, []);
                break;
            case ActorChannel.Open when !present:
                (state, keys) = (ActorChannel.Closing, [sender.Queue(Bunches.Close(channel, Bunches.LevelUnloaded))]);
                _consoleStates.Remove(console.Index);
                break;
            case ActorChannel.Open when value != _consoleStates[console.Index] && !_failed.Contains(channel):
                keys = catalog.UpdateBunch(console, channel, _consoleStates[console.Index], value) is { } update ? [sender.Queue(update)] : [];
                _consoleStates[console.Index] = value;
                break;
            case ActorChannel.Closing:
                (state, keys) = (ActorChannel.Closed, []);
                break;
        }

        _consoles[console.Index] = (state, keys);
    }

    // Gives the client a capsule once it has the console that owns it: exports what it names, spawns it, names its
    // interactions, then sends their state. The channel gets every later change, and closes once the capsule is gone.
    private void ServiceCapsule(IPlayerChannelsContext player, ReliableSender sender, int console, int place)
    {
        int index = (console * MultiProbeStates.CapsulesPerPoint) + place;
        (ActorChannel state, ReliableKey[] keys) = _capsules.GetValueOrDefault(index, (ActorChannel.Closed, []));
        if (Array.Exists(keys, sender.Pending))
        {
            return;
        }

        int channel = _capsuleChannels.Channel(index);
        MultiProbeCatalog catalog = player.Raid.MultiProbes;
        MultiProbeCapsule? current = player.Raid.MultiProbeStates.Capsule(console, place);
        MultiProbeCapsule? shown = _capsuleStates.GetValueOrDefault(index);
        switch (state)
        {
            case ActorChannel.Closed when current is not null && Has(_consoles, console) && !_failed.Contains(channel):
                (state, keys) = (ActorChannel.Exporting, [.. catalog.CapsuleExportBunches().Select(sender.Queue)]);
                break;
            case ActorChannel.Closed:
                return;
            case ActorChannel.Exporting when current is null || !Has(_consoles, console):
                (state, keys) = (ActorChannel.Closed, []);
                break;
            case ActorChannel.Exporting:
                (state, keys) = (ActorChannel.Spawning, [sender.Queue(catalog.OpenBunch(current, channel, sender.NextSequence(channel)))]);
                _capsuleStates[index] = current;
                break;
            case ActorChannel.Spawning:
                (state, keys) = (ActorChannel.NamingComponents, [sender.Queue(MultiProbeCatalog.ComponentExportBunch(shown!))]);
                break;
            case ActorChannel.NamingComponents:
                // The interactions of the state the capsule was spawned with; a later one follows as an update.
                (state, keys) = (ActorChannel.SettingInteractions, [sender.Queue(catalog.InteractionBunch(shown!, channel))]);
                break;
            case ActorChannel.SettingInteractions:
                (state, keys) = (ActorChannel.Open, []);
                break;
            case ActorChannel.Open when current?.Number != shown!.Number:
                (state, keys) = (ActorChannel.Closing, [sender.Queue(Bunches.Close(channel, Bunches.Destroyed))]);
                _capsuleStates.Remove(index);
                break;
            case ActorChannel.Open when !ReferenceEquals(current, shown) && !_failed.Contains(channel):
                keys = catalog.UpdateBunch(channel, shown, current) is { } update ? [sender.Queue(update)] : [];
                _capsuleStates[index] = current;
                break;
            case ActorChannel.Closing:
                (state, keys) = (ActorChannel.Closed, []);
                break;
        }

        _capsules[index] = (state, keys);
    }

    private static bool Has(Dictionary<int, (ActorChannel State, ReliableKey[] Keys)> channels, int index) => channels.GetValueOrDefault(index).State == ActorChannel.Open;

    /// <summary>Whether the client has a capsule with its interactions.</summary>
    /// <param name="capsule">The capsule.</param>
    /// <returns>True until its channel closes.</returns>
    public bool HasCapsule(MultiProbeCapsule capsule)
    {
        for (int place = 0; place < MultiProbeStates.CapsulesPerPoint; place++)
        {
            int index = (capsule.Point * MultiProbeStates.CapsulesPerPoint) + place;
            if (Has(_capsules, index) && _capsuleStates.GetValueOrDefault(index)?.Number == capsule.Number && !_failed.Contains(_capsuleChannels.Channel(index)))
            {
                return true;
            }
        }

        return false;
    }

    // This player's way into a pod and out of it: the interaction that got them in, where they are, the input frame and
    // server world time of the latest press, and whether the client may use the interaction that gets them out.
    private readonly record struct Ride(MultiProbeTarget Target, RideStage Stage, uint Frame, double PressedAt, bool MayLeave)
    {
        public ulong AbortInteraction => MultiProbeCatalog.Interaction(Target.Index, MultiProbeRole.Abort, Target.Pod);
    }
}
