using Ares.Raid.Transport;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

/// <summary>
/// The character's pawn frames on a player's connection: the blackboard frames that give the client its character's
/// state (with the held items created and linked first), the character simulation they follow, the holds that keep
/// frames back while the client plays an interaction or a thrown Snap Hook, the server-run interaction they show, and
/// the character's movement as other players get it.
/// </summary>
internal sealed partial class PlayerPawnFrames
{
    // Most hits shown in one bunch, which keeps their calls well inside a packet.
    private const int HitsPerBunch = 4;

    // Least seconds between two frames that only show the character's temperature moving.
    private const double ColdFrameInterval = 2;

    private ReliableKey[] _blackboardKeys = [];
    private IReadOnlyDictionary<int, PendulumSlot> _blackboardState = new Dictionary<int, PendulumSlot>();
    private ulong _blackboardFocus;

    // The character of the player knocking this downed character out, as the newest frame named it (0 for none).
    private ulong _blackboardKnockout;

    // The first tick of the fatal heavy landing the client was last sent a frame of.
    private uint _fatalLandingShown;

    // The first tick of the knockback the client was last sent a frame of, and whether its movement still has to be told when
    // that frame arrives.
    private uint _knockbackShown;
    private bool _knockbackUnanswered;

    // How many of the shots that took power from the descender (RaidWeapons.DescenderHits) the client was sent a frame after.
    private int _descenderHitsShown;

    // Whether the newest frame showed the character exhausted.
    private bool _exhaustedShown;

    // Where the newest frame showed ARCs holding on to the character.
    private GrabSides _grabbedShown;

    // How cold the newest frame showed the character, and when (raid clock) it was sent.
    private (ColdLevels Levels, double At) _coldShown = (ColdLevels.Warm, double.NegativeInfinity);

    // Whether the character's frame waits because its slots clash with ended ones the client still has.
    private bool _slotsClash;
    private double _framesHeldUntil;
    private uint _weaponVersion;
    private bool _populatedInventorySent;
    private uint _inventoryFrame;
    private uint _inventoryVersion = 1;

    // The containers a player's calls reach, as the newest frame showed them.
    private IReadOnlyList<ItemContainerState> _containersSent = [];

    // The shield and attributes the client has: the equipped shield's item and vitals, the weight and the health.
    private (Guid? Item, ShieldVitals Vitals) _shield;
    private HealthAttributes _health;
    private ItemUseState? _itemUse;

    // The healing the client's health component shows: the heal over time target and the running shield repair; and the
    // latest repair it got, whose members it keeps once the repair ends.
    private (double HealOverTimeTarget, ShieldRepairShown? Repair) _healing;
    private ShieldRepairShown? _repairSent;

    // Completion effects of healing items waiting for the client (in order), the effect exports it has and the one under way.
    private HealingItemDefinition[] _finishEffects = [];
    private ulong[] _exportedEffects = [];
    private (ulong Effect, ReliableKey Key)? _effectExport;

    // Position in the character's hit log up to which the client was shown its hits; none before the first vitals.
    private long? _hitCursor;

    // The interaction the server runs for the character (a container search, a descend hold), times in raid world
    // seconds.
    private PawnInteraction? _interaction;
    private uint _interactionCount;
    private ReliableKey? _interactorExport;

    // The interaction other players see the character in (it stays after it ended, until the next one) and how many
    // such interactions there were.
    private ShownInteraction? _shown;

    // The interact node other players see the shown interaction in.
    private ObservedInteractNodes _observedNodes;
    private uint _shownCount;

    // The interaction whose press took a gun out of the hands, with the newest input frame of that press, until it starts; then
    // whether the gun still has to come back.
    private (ulong Target, uint Frame)? _gunPress;
    private bool _reequipsGun;

    // The latest movement this connection published for the other players.
    private PlayerMotion? _published;

    /// <summary>Pawn blackboard frames sent (the first frame and focus updates).</summary>
    public int BlackboardFrames { get; private set; }

    /// <summary>
    /// The character's time offset in its newest frame (see <see cref="PawnBlackboard.TimeOffsetField"/>), or null
    /// before its first frame.
    /// </summary>
    public long? TimeOffset { get; private set; }

    /// <summary>Times pawn frames started being withheld because a thrown Snap Hook was out.</summary>
    public int QuickItemHolds { get; private set; }

    /// <summary>The latest such hold: the first and the last withheld frame tick (none while it lasts).</summary>
    public (uint From, uint? To)? LastQuickItemHold { get; private set; }

    /// <summary>The input tick of the newest frame sent, or 0 before the first frame started the character simulation.</summary>
    public uint Frame { get; private set; }

    /// <summary>The character simulation, from the first frame on.</summary>
    public PlayerMovement? Movement { get; private set; }

    /// <summary>The weight and carrying limit the client was last shown.</summary>
    public WeightAttributes ShownWeight { get; private set; }

    /// <summary>Whether the client has the character's interactor named, so it takes the interaction calls on it.</summary>
    public bool InteractorExported { get; private set; }

    /// <summary>The containers the player's calls reach, as the last frame the client confirmed shows them.</summary>
    public IReadOnlyList<ItemContainerState> ContainersShown { get; private set; } = [];

    /// <summary>A copy for speculative packet processing.</summary>
    /// <returns>The copy.</returns>
    public PlayerPawnFrames Copy()
    {
        PlayerPawnFrames copy = (PlayerPawnFrames)MemberwiseClone();
        copy.Movement = Movement?.Copy();
        return copy;
    }

    /// <summary>Whether the newest frame waits for the client's acknowledgement.</summary>
    /// <param name="sender">The connection's sender.</param>
    /// <returns>True while it does.</returns>
    public bool Pending(ReliableSender sender) => _blackboardKeys.Any(sender.Pending);

    /// <summary>The client acknowledged packets: once it has the newest frame, it shows the containers of that frame.</summary>
    /// <param name="sender">The connection's sender.</param>
    public void Acknowledged(ReliableSender sender)
    {
        if (!ReferenceEquals(ContainersShown, _containersSent) && !Pending(sender))
        {
            ContainersShown = _containersSent;
        }
    }

    /// <summary>The client got the equipped shield: it is sent again once it changes.</summary>
    /// <param name="vitals">The vitals the shield was sent from.</param>
    public void ShieldSent(PlayerVitals vitals) => _shield = Shield(vitals);

    /// <summary>The client got the character's attribute sets: the weight and the health are sent again once they change.</summary>
    /// <param name="weight">The weight the attribute sets were created from.</param>
    /// <param name="vitals">The vitals the attribute sets were created from.</param>
    public void AttributesSent(WeightAttributes weight, PlayerVitals vitals) => (ShownWeight, _health) = (weight, HealthAttributes.Of(vitals));

    /// <summary>A request of an input frame changed the inventory: no pawn frame before that frame goes out.</summary>
    /// <param name="frame">Input frame.</param>
    public void InventoryChangedAt(uint frame) => _inventoryFrame = Math.Max(_inventoryFrame, frame);

    /// <summary>Sends no pawn frame before a time (replaces an earlier hold).</summary>
    /// <param name="until">Raid clock.</param>
    public void HoldFrames(double until) => _framesHeldUntil = until;

    /// <summary>Sends no pawn frame before a time (keeps a later hold).</summary>
    /// <param name="until">Raid clock.</param>
    public void ExtendFrameHold(double until) => _framesHeldUntil = Math.Max(_framesHeldUntil, until);

    /// <summary>The frames show an interaction the server runs for the character (replaces an earlier one).</summary>
    /// <param name="interaction">The interaction, times in raid world seconds.</param>
    public void RunInteraction(PawnInteraction interaction) => _interaction = interaction;

    /// <summary>Whether the frames show an interaction the server runs for the character.</summary>
    public bool Interacting => _interaction is { Event: not (LastInteractionEvent.Succeeded or LastInteractionEvent.Failed) };

    /// <summary>The server-run interaction, if any, ended successfully: the frames show it succeeded.</summary>
    public void SucceedInteraction() =>
        _interaction = _interaction is { } ended ? ended with { Event = LastInteractionEvent.Succeeded } : null;

    /// <summary>The server-run interaction, if any, was cut short: the frames show it failed.</summary>
    public void FailInteraction() =>
        _interaction = _interaction is { } ended ? ended with { Event = LastInteractionEvent.Failed } : null;

    /// <summary>
    /// The client starts another interaction: the frames no longer show a server-run one that is over. The client would take it
    /// for the newest one and play its end again, its character reaching for what it used before. They go on telling how many
    /// there were: a client that counts from zero again takes the next container it opens for another interaction than the one
    /// it plays, and ends that one together with what it shows of the container.
    /// </summary>
    public void ForgetEndedInteraction()
    {
        if (_interaction is { Event: LastInteractionEvent.Succeeded or LastInteractionEvent.Failed })
        {
            _interaction = null;
        }
    }

    /// <summary>Numbers a new server-run interaction.</summary>
    /// <returns>Its sequence number.</returns>
    public uint NextInteractionSequence() => ++_interactionCount;

    /// <summary>
    /// Other players see the character start a new interaction (it gets the next number). It lines up until its start
    /// time, then runs; a press succeeds at its given time.
    /// </summary>
    /// <param name="interaction">The interaction at its first event, times in raid world seconds; its sequence is replaced.</param>
    /// <param name="succeedsAt">When a press succeeds, in raid world seconds; null when a later event ends it.</param>
    /// <param name="node">What the interaction plays in the interact node (a root-motion interaction), or null.</param>
    public void ShowInteraction(PawnInteraction interaction, double? succeedsAt, InteractNodeSource? node = null)
    {
        _shown = new ShownInteraction(interaction with { Sequence = ++_shownCount }, succeedsAt, node);
        _reequipsGun = _gunPress?.Target == interaction.Current;
        _gunPress = null;
    }

    /// <summary>
    /// The client pressed on an interaction: whether it took a gun out of the character's hands for the raider tool. The
    /// interaction can start later, once the tool is out, while the button is still held.
    /// </summary>
    /// <param name="request">The press.</param>
    public void Pressed(InteractionRequest request)
    {
        if ((request.Request & PendulumInput.SwitchedFromWeaponFlag) != 0)
        {
            _gunPress = (request.Target, request.Frame);
        }
        else if (_gunPress is { } press)
        {
            _gunPress = press.Target == request.Target && request.Frame == press.Frame + 1 ? press with { Frame = request.Frame } : null;
        }
    }

    /// <summary>
    /// Whether the interaction a gun was put away for has just ended, however it ended, so that the gun comes back into the
    /// hands. A root-motion interaction ends once its node lets the character go. True once per interaction.
    /// </summary>
    /// <param name="worldSeconds">Raid world time.</param>
    /// <returns>Whether the gun comes back now.</returns>
    public bool TakeReequip(double worldSeconds)
    {
        if (!_reequipsGun || _shown?.At(worldSeconds).Event is not (LastInteractionEvent.Succeeded or LastInteractionEvent.Failed)
            || _observedNodes.Layout is { InteractRunning: true })
        {
            return false;
        }

        _reequipsGun = false;
        return true;
    }

    /// <summary>The interaction other players see, if any, moves on to an event (restaged, succeeded or failed).</summary>
    /// <param name="event">The event.</param>
    public void ShownInteractionEvent(LastInteractionEvent @event)
    {
        if (_shown is { } shown)
        {
            _shown = shown with { Interaction = shown.Interaction with { Event = @event }, SucceedsAt = null };
        }
    }

    /// <summary>Names the character's interactor to the client once; it counts as named once acknowledged.</summary>
    /// <param name="player">The player's channels.</param>
    /// <param name="sender">The connection's sender.</param>
    public void ExportInteractor(IPlayerChannelsContext player, ReliableSender sender)
    {
        if (InteractorExported)
        {
            return;
        }

        if (_interactorExport is null)
        {
            _interactorExport = sender.Queue(Bunches.Exports(player.Raid.State.InteractorExports(player.Player), [player.Player.Interactor]));
        }
        else if (!sender.Pending(_interactorExport.Value))
        {
            InteractorExported = true;
        }
    }

    /// <summary>
    /// The character's opening frame: the client's character simulation turns the character to the facing of the state
    /// it starts from, so the character opens with the spawn state. The first frame built from the client's input then
    /// follows as an ordinary update. The opening frame is without the character's skills, which every later one has.
    /// </summary>
    /// <param name="player">The player's channels.</param>
    /// <returns>The frame.</returns>
    public ActorContentBlock SpawnFrame(IPlayerChannelsContext player)
    {
        RaidWorld raid = player.Raid;
        RaidPlayer member = player.Member;
        WorldActor pawn = raid.State.Actor(player.Player.Pawn);
        IReadOnlyDictionary<int, PendulumSlot> state = PawnBlackboardFrames.State(raid.GameData.Data, PawnBlackboardFrames.FirstTick,
            new PawnMotion(pawn.Location, Yaw: pawn.Rotation.Yaw * Math.PI / 180), 0, member.Inventory.InitialBlackboard,
            member.Weapons.Variables(PawnBlackboardFrames.FirstTick), TimeOffsetAt(raid, PawnBlackboardFrames.FirstTick, raid.Clock()));
        uint delivery = checked((uint)BlackboardFrames);
        ActorContentBlock frame = raid.State.BlackboardFrame(delivery, delivery + 1, state, _blackboardState);
        _blackboardState = state;
        BlackboardFrames++;
        return frame;
    }

    /// <summary>
    /// Sends the character's frames. The first frame starts the client's character simulation at the spawn after the
    /// client confirmed its initial levels loaded and possession completed, with the slot-1 gun already in hand (a raid
    /// never starts unarmed; its item link follows once the item exists). The client applies each later frame as its
    /// full character state, so later frames carry the movement the client itself predicted (accepted as is): input
    /// frame N reports the position before tick N, so a frame describes the tick before the latest input. They are
    /// sent when the usable focused button changes: the client's interaction (and its animation) only starts once the
    /// server says it may use the button. They are also sent when the character becomes exhausted or recovers, which the
    /// server decides and the client's movement obeys. Between frames, changed health and shield vitals go out on their own.
    /// </summary>
    /// <param name="player">The player's channels.</param>
    /// <param name="input">The client's input frames.</param>
    /// <param name="sender">The connection's sender.</param>
    /// <param name="now">Raid clock.</param>
    public void Service(IPlayerChannelsContext player, InputHistory input, ReliableSender sender, double now)
    {
        if (!ServiceFrame(player, input, sender, now))
        {
            QueueVitals(player, sender, null);
        }
    }

    // Sends the character's next frame when one is due; returns whether it did.
    private bool ServiceFrame(IPlayerChannelsContext player, InputHistory input, ReliableSender sender, double now)
    {
        if (player.InputFrame is not { } latest || latest is < PawnBlackboardFrames.FirstTick or > PawnBlackboardFrames.LastTick || _blackboardKeys.Any(sender.Pending))
        {
            return false;
        }

        RaidWorld raid = player.Raid;
        RaidPlayer member = player.Member;
        WorldPlayer actors = player.Player;

        // The client has every frame sent so far: from its next input on it moves with the push the newest one showed.
        if (_knockbackUnanswered)
        {
            _knockbackUnanswered = false;
            Movement?.AnswerPush(_knockbackShown, latest);
        }

        // The same goes for the wind.
        if (Movement is { } blown && blown.Sheltered != _shelteredShown)
        {
            blown.Shelter(_shelteredShown);
        }

        if (ItemObjectsHoldFrames(player, sender))
        {
            return false;
        }

        IReadOnlyDictionary<Guid, ulong>? weaponObjects = ItemObjects;
        IReadOnlyDictionary<int, PendulumSlot> state;
        uint frame = latest;
        ulong focus = 0;
        ulong knockout = 0;
        uint fatalLandingShown = _fatalLandingShown;
        uint knockbackShown = _knockbackShown;
        bool exhaustedShown = _exhaustedShown;
        GrabSides grabbed = member.Grabs.Sides;
        ColdLevels? cold = member.Cold?.Levels;
        bool sheltered = OutOfWind(raid, member);
        bool initializingContainers = Frame == 0;
        if (Frame == 0)
        {
            WorldActor pawn = raid.State.Actor(actors.Pawn);
            double yaw = pawn.Rotation.Yaw * Math.PI / 180;
            long timeOffset = TimeOffsetAt(raid, frame, now);
            PawnMotion spawned = InWind(new PawnMotion(pawn.Location, Yaw: yaw) { Cold = cold, Grabbed = grabbed }, raid, sheltered, raid.WorldSeconds(now));
            state = PawnBlackboardFrames.State(raid.GameData.Data, frame, spawned, focus, member.Inventory.InitialBlackboard, member.Weapons.Variables(frame, weaponObjects),
                timeOffset, emptySlots: member.Weapons.EmptyItemSlots(frame), skills: member.Skills.InFrames);
            Movement = new PlayerMovement(raid.GameData.Data, raid.GameData.Map, frame, pawn.Location, yaw, raid.Collision, stamina: member.Stamina, left: member.StaminaLeft,
                skills: SkilledCharacter.Movement(member.Skills))
            {
                Wind = raid.Hazards.Wind,
                Frigate = raid.Frigate,
                GrappleTargets = raid.Arcs.GrappleTargets,
                RamTargets = sweep => raid.MeleeHits.Rammed(member, sweep),
                TimeOffset = timeOffset,
            };
        }
        else
        {
            // The client does not know of a push before a frame shows it, which ends the interaction its frames wait for.
            bool pushed = Movement?.State(latest - 1) is { Knockback: { Running: true } unseen } && unseen.StartFrame != _knockbackShown;
            if (!pushed && InteractionFramesHeld(player, now))
            {
                return false;
            }

            FinishSnapHook(member, input, latest - 1);
            if (QuickItemHeld(member, latest - 1))
            {
                return false;
            }

            focus = player.FocusUsable(input.Focus) ? input.Focus : 0;
            knockout = KnockoutNodeValues.Attacker(raid, member);
            frame = latest - 1;
            bool inventoryChanged = _inventoryVersion != member.Inventory.Version;
            bool weaponsChanged = _weaponVersion != member.Weapons.Version;
            // The client predicts its landing with the health it had: a fatal one reaches it only in a frame, which must
            // come before the client learns the character is down, or its downed state cuts the landing short.
            bool fatalLanding = Movement?.State(frame) is { Landing: { Fatal: true } fatal } && fatal.StartFrame != _fatalLandingShown;
            // The client has had the push from its frame; another one before its reports show it would only move the client
            // to where the simulation has it.
            if (!pushed && !fatalLanding && Movement?.WithoutReports(frame) == true)
            {
                return false;
            }

            // The client knows nothing of shots at its descender: it would glide on without power, or use it again with too much.
            // So once the use is over, one frame goes out in the air. It carries the fall's speed but not its fall node, so
            // the client is expected to start falling anew from there.
            bool shotDown = member.Weapons is { DescenderInUse: false } && member.Weapons.DescenderHits != _descenderHitsShown;

            // A frame lacks the client's ladder and zipline nodes too, so the exhausted state, the ARCs that hold on and the
            // cold wait until the character is off them. While the client has ARCs on its character it uses nothing else.
            bool stateChanged = Movement?.State(frame) is { OnLadder: false, Zipline: null } free && (free.Exhausted != _exhaustedShown || grabbed != _grabbedShown || sheltered != _shelteredShown || ColdDue(cold, now));
            if ((!inventoryChanged && !weaponsChanged && focus == _blackboardFocus && knockout == _blackboardKnockout && !fatalLanding && !pushed && !stateChanged) || frame <= Frame
                || frame < _inventoryFrame || input.Position(latest) is not { } position || input.Position(frame) is not { } before || input.Yaw(frame) is not { } yaw
                || Movement?.State(frame) is not { } character || character.Stance == CharacterStance.Slide || character.SlideExitTicks > 0
                || character.Roll is not null || character.Ram is not null || character.Vaulting || character is { Downed: null, Knockback: not { Running: true }, Nodes: not { VaultJump: null, WallRun: null } }
                || (character is { Unsettled: true, Landing: not { Fatal: true }, Knockback: not { Running: true } } && !(shotDown && character is { Landing: null, Body.Airborne: true })) || character.SnapHook.Busy
                || (character.GrapplingHook.Busy && !fatalLanding) || (OnZipline(character, before, position) && !fatalLanding) || character.OnLadder)
            {
                // A frame lacks the state of the client's own slide, roll, ram, vault, wall run, landing, zipline, ladder, Snap Hook and
                // Grappling Hook nodes: it would end a slide, a roll, a ram, a vault, a wall run, a landing recovery, a ride, a climb, a
                // hook's flight and pull, an aim or a swing, and drop a jumping or falling character to the ground. Wait until the character
                // is back in ordinary ground movement. The item in hand does not wait: a use that ends on a zipline would go on until its end.
                QueueItemUse(raid, actors, member.Weapons, sender, null);
                return false;
            }

            fatalLandingShown = character.Landing is { Fatal: true } shown ? shown.StartFrame : _fatalLandingShown;
            knockbackShown = character.Knockback is { Running: true } knockback ? knockback.StartFrame : _knockbackShown;
            exhaustedShown = character.Exhausted;

            // The character's interactor shows the server-run interaction (an open container is still its search).
            double world = raid.WorldSeconds(now);
            PawnMotion motion = Motion(InSeat(member, character, frame, world), position, before, yaw, input.ActionRotation(frame)) with
            {
                Cold = cold,
                Grabbed = grabbed,
                Held = raid.MultiProbeStates.Seat(member.Id, world),
            };
            motion = sheltered || _shelteredShown ? InWind(motion, raid, sheltered, world) : motion;
            state = PawnBlackboardFrames.State(raid.GameData.Data, frame, motion, focus, member.Inventory.Blackboard,
                member.Weapons.Variables(frame, weaponObjects), TimeOffsetAt(raid, frame, now),
                _interaction is { } interaction ? OnCharacterClock(interaction) with { ReequipsGun = _reequipsGun || member.Weapons.GunReturnsAfter(frame) } : null, member.Weapons.EmptyItemSlots(frame),
                member.Weapons.EquipTargetSet(frame - 1), member.Weapons.Mood(frame), member.Skills.InFrames, _interactionCount);
            state = KnockoutNodeValues.With(state, knockout);
        }

        if (WithEndedSlots(player, state) is not { } sent)
        {
            return false;
        }

        // Delivery numbers address the client's snapshot ring; the graph inside carries the input tick.
        uint delivery = checked((uint)BlackboardFrames);
        List<ReliableKey> keys = [sender.Queue(Bunches.Actor(ChannelLayout.Pawn, raid.State.BlackboardFrame(delivery, delivery + 1, sent, _blackboardState)))];
        QueueVitals(player, sender, keys);
        QueueItemUse(raid, actors, member.Weapons, sender, keys);

        _blackboardKeys = [.. keys];
        (_fatalLandingShown, _exhaustedShown, _grabbedShown) = (fatalLandingShown, exhaustedShown, grabbed);
        (_knockbackShown, _knockbackUnanswered) = (knockbackShown, knockbackShown != _knockbackShown);
        _coldShown = (cold ?? ColdLevels.Warm, now);
        _shelteredShown = sheltered;
        _descenderHitsShown = member.Weapons.DescenderHits;
        (Frame, _blackboardState, _blackboardFocus, _blackboardKnockout) = (frame, sent, focus, knockout);
        if (!initializingContainers && _inventoryVersion != member.Inventory.Version)
        {
            _containersSent = [.. member.Inventory.Reachable];
        }

        _inventoryVersion = initializingContainers ? 1 : member.Inventory.Version;
        _weaponVersion = member.Weapons.Version;
        _populatedInventorySent = !initializingContainers;
        BlackboardFrames++;
        return true;
    }

    // A frame's state with the slots the client has from the frame before and the state does not name, laid out without
    // a variable: the variable of a weapon that left its hand slot ends, and no later frame lays its slot out anew while
    // the client still holds the weapon there. Null when such a slot shares pages with the frame's own: the frame waits
    // until its slots lie elsewhere, which the log tells once.
    private IReadOnlyDictionary<int, PendulumSlot>? WithEndedSlots(IPlayerChannelsContext player, IReadOnlyDictionary<int, PendulumSlot> state)
    {
        IReadOnlyDictionary<int, PendulumSlot>? kept = PawnBlackboardFrames.WithEndedSlots(state, _blackboardState);
        if (kept is null && !_slotsClash)
        {
            RaidWorld raid = player.Raid;
            raid.LifeLog.Add(player.Member.Id, PlayerLifeLog.CharacterFrameHeld, raid.WorldSeconds(raid.Clock()));
        }

        _slotsClash = kept is null;
        return kept;
    }

    private static (Guid? Item, ShieldVitals Vitals) Shield(PlayerVitals vitals) => (vitals.ShieldItem?.Id, vitals.Shield);

    /// <summary>
    /// Queues what the client lacks of the character's vitals, in the order the game shows a hit: the hits the character
    /// took since the previous call, each its hit reaction and damage record on the health component (reliable, a few hits
    /// per block), and the same for each heal of a heal over time; then the changed character attributes the HUD reads
    /// (weight and health in one update); then the hits' gameplay cues on the ability system (unreliable, as many per
    /// block); then the completion effects of healing item uses (<see cref="QueueFinishEffects"/>); then the changed shield
    /// on the health component with the changed healing fields, followed by its break when
    /// a hit broke it (healing fields without a shield change go in their own block). With a frame (its keys given; they
    /// wait for the reliable ones too) everything goes out; between frames only what damage and healing change: the
    /// health, the healing fields and the shield the client already has. The weight and an equipped or removed shield
    /// follow the inventory, which only frames carry. Only the changed health values and shield members go; a newly
    /// equipped or removed shield goes whole. Last, the shield item's own object follows (<see cref="QueueArmorItem"/>).
    /// </summary>
    private void QueueVitals(IPlayerChannelsContext player, ReliableSender sender, List<ReliableKey>? keys)
    {
        RaidWorld raid = player.Raid;
        WorldPlayer actors = player.Player;
        RaidPlayer member = player.Member;
        bool frame = keys is not null;
        PlayerHitLog log = member.Hits;
        List<NamedHit> hits = [.. log.Since(_hitCursor ?? log.End).Select(hit => new NamedHit(hit, player.HitNames(sender, hit.Source)))];
        _hitCursor = log.End;
        foreach (NamedHit[] batch in hits.Chunk(HitsPerBunch))
        {
            Queue(sender, keys, new StableSubobjectContent(actors.Health, HealthComponentCalls.Block([.. batch.SelectMany(hit => (ActorFieldPayload[])
            [
                PlayerHitMessages.HitReact(hit.Hit, hit.Names.Causer).ToPayload(),
                PlayerHitMessages.DamageTaken(hit.Hit, hit.Names.Instigator, hit.Names.Causer).ToPayload(),
            ])])).Write);
        }

        foreach (HealTick[] batch in member.Healing.TakeHealTicks().Chunk(HitsPerBunch))
        {
            Queue(sender, keys, new StableSubobjectContent(actors.Health, HealthComponentCalls.Block([.. batch.SelectMany(heal => (ActorFieldPayload[])
            [
                PlayerHitMessages.HealReact(heal, Healer(heal), raid.GameData.Data.Names.PoisonDamageTag).ToPayload(),
                PlayerHitMessages.HealTaken(heal, Healer(heal)).ToPayload(),
            ])])).Write);
        }

        WeightAttributes weight = WeightAttributes.Of(member.Inventory, member.Skills);
        HealthAttributes health = HealthAttributes.Of(member.Vitals);
        bool weightChanged = frame && weight != ShownWeight;
        bool healthChanged = health != _health;
        if (weightChanged || healthChanged)
        {
            StableSubobjectContent attributes = raid.State.CharacterAttributesContent(actors, weightChanged ? weight : null, healthChanged ? health : null, _health);
            if (!weightChanged && member.Vitals.IsDbno && (health with { DbnoHealth = _health.DbnoHealth }) == _health)
            {
                // A downed character's bleed changes only its downed health: the update goes unreliable, the next one follows anyway.
                sender.QueueUnreliable(Bunches.Actor(ChannelLayout.Pawn, attributes.Write), UnreliableContent.HealthAttributes);
            }
            else
            {
                Queue(sender, keys, attributes.Write);
            }

            ShownWeight = weightChanged ? weight : ShownWeight;
            _health = health;
        }

        foreach (NamedHit[] batch in hits.Chunk(HitsPerBunch))
        {
            ActorContentBlock cues = PlayerHitMessages.CueBlock(batch.Select(hit => PlayerHitMessages.Cue(hit.Hit, hit.Names.Instigator, member.Vitals.MaxHealth)));
            sender.QueueUnreliable(Bunches.Actor(ChannelLayout.Pawn, new StableSubobjectContent(actors.AbilitySystem, cues).Write), UnreliableContent.HitCues);
        }

        QueueFinishEffects(raid, actors, member.Healing, sender, keys);
        (Guid? Item, ShieldVitals Vitals) shield = Shield(member.Vitals);
        HealingChange? healing = TakeHealingChange(member.Healing);
        ActorContentBlock? shieldBlock = null;
        if (shield != _shield && (frame || shield.Item == _shield.Item))
        {
            if (shield.Item == _shield.Item)
            {
                // The healing fields share the block of the shield change (a repair ends with the charge that filled the shield).
                shieldBlock = raid.State.ShieldChangeContent(actors, _shield.Vitals, shield.Vitals, healing?.Values)?.Content;
                healing = null;
            }
            else
            {
                shieldBlock = raid.State.ShieldContent(actors, member.Vitals).Content;
            }

            _shield = shield;
        }

        if (hits.FindLast(hit => hit.Hit.Outcome.ShieldBroke) is { } broke)
        {
            ActorContentBlock armorBreak = HealthComponentCalls.Block([new ArmorBreakCall(broke.Names.Instigator).ToPayload()]);
            shieldBlock = shieldBlock is null ? armorBreak : WorldState.Merge(shieldBlock, armorBreak);
        }

        if (shieldBlock is not null)
        {
            Queue(sender, keys, new StableSubobjectContent(actors.Health, shieldBlock).Write);
        }

        if (healing is { } separate)
        {
            Queue(sender, keys, raid.State.HealingHealthContent(actors, separate.HealOverTimeTarget, separate.Repair, separate.Before, separate.RepairEnded).Write);
        }

        QueueArmorItem(actors, member.Vitals, sender, keys);
        return;

        // The character of who used the item, while the client has it.
        NetObjectReference Healer(HealTick heal) => heal.By == member.Id ? new NetObjectReference(actors.Pawn)
            : raid.State.FindPlayer(heal.By) is { } healer && player.Mapped(healer.Pawn) ? new NetObjectReference(healer.Pawn)
            : NetObjectReference.None;
    }

    // Queues a pawn actor bunch and records its key when the keys of a frame are kept.
    private static void Queue(ReliableSender sender, List<ReliableKey>? keys, Action<BitWriter> write)
    {
        ReliableKey key = sender.Queue(Bunches.Actor(ChannelLayout.Pawn, write));
        keys?.Add(key);
    }

    /// <summary>The health component's healing fields that differ from what the client has (see <see cref="WorldState.HealingHealthValues"/>).</summary>
    /// <param name="HealOverTimeTarget">The changed heal over time target, or null.</param>
    /// <param name="Repair">The started shield repair, or null.</param>
    /// <param name="Before">The repair the client had before, or null.</param>
    /// <param name="RepairEnded">Whether the shield repair ended.</param>
    private readonly record struct HealingChange(double? HealOverTimeTarget, ShieldRepairShown? Repair, ShieldRepairShown? Before, bool RepairEnded)
    {
        /// <summary>The changed fields by member path.</summary>
        public Dictionary<string, object?> Values => WorldState.HealingHealthValues(HealOverTimeTarget, Repair, Before, RepairEnded);
    }

    /// <summary>
    /// The health component's healing fields when they differ from what the client has: the heal over time target (0 once
    /// none runs) and a started or ended shield repair. The client is taken to have them from then on.
    /// </summary>
    private HealingChange? TakeHealingChange(PlayerHealing healing)
    {
        (double HealOverTimeTarget, ShieldRepairShown? Repair) shown = (healing.HealOverTimeTarget, healing.ShieldRepair?.Shown);
        if (shown == _healing)
        {
            return null;
        }

        bool repairChanged = shown.Repair != _healing.Repair;
        HealingChange change = new(shown.HealOverTimeTarget.Equals(_healing.HealOverTimeTarget) ? null : shown.HealOverTimeTarget,
            repairChanged ? shown.Repair : null, _repairSent, repairChanged && shown.Repair is null);
        _healing = shown;
        _repairSent = shown.Repair ?? _repairSent;
        return change;
    }

    /// <summary>
    /// Queues the completion effects of the healing items whose uses completed, in order, each on the character's
    /// inventory. An effect asset the client does not have yet is exported first; the effects wait (between frames too)
    /// until the client has it.
    /// </summary>
    private void QueueFinishEffects(RaidWorld raid, WorldPlayer actors, PlayerHealing healing, ReliableSender sender, List<ReliableKey>? keys)
    {
        IReadOnlyList<HealingItemDefinition> finished = healing.TakeFinishEffects();
        if (finished.Count > 0)
        {
            _finishEffects = [.. _finishEffects, .. finished];
        }

        if (_effectExport is { } export && !sender.Pending(export.Key))
        {
            _exportedEffects = [.. _exportedEffects, export.Effect];
            _effectExport = null;
        }

        int sent = 0;
        foreach (HealingItemDefinition item in _finishEffects)
        {
            ulong effect = raid.Imports.ItemEffects[item.FinishUseEffect!];
            if (!_exportedEffects.Contains(effect))
            {
                _effectExport ??= (effect, sender.Queue(Bunches.Exports(raid.Imports.Exports, [effect])));
                break;
            }

            ReliableKey key = sender.Queue(Bunches.Actor(ChannelLayout.Pawn, raid.State.ItemEffectCall(actors, effect, item.FinishUseEffectSource).Write));
            keys?.Add(key);
            sent++;
        }

        _finishEffects = sent == 0 ? _finishEffects : _finishEffects[sent..];
    }

    /// <summary>
    /// Whether the character rides a zipline: a ride always moves once it got going. A raider who stands still beside a line
    /// they rode, or whose client did not take the line, is off it.
    /// </summary>
    private static bool OnZipline(CharacterState character, Vector3D before, Vector3D after) =>
        character.Zipline is { } ride && (ride.Ticks < ZiplineRide.StartTicks || !ride.LetGo || after != before);

    /// <summary>
    /// Queues the used item's use state when it differs from what the client has, with a frame or on its own while frames
    /// wait: the item's object starts and ends the client's use progress. Only items whose objects the client has get it.
    /// </summary>
    private void QueueItemUse(RaidWorld raid, WorldPlayer actors, RaidWeapons weapons, ReliableSender sender, List<ReliableKey>? keys)
    {
        if (!ItemsLinked || weapons.UseState is not { } use || use == _itemUse || !_itemObjects.TryGetValue(use.Item, out ulong itemObject))
        {
            return;
        }

        ReliableKey key = sender.Queue(Bunches.Actor(ChannelLayout.Controller, raid.State.ItemBeingUsedContent(actors, itemObject, _itemObjectClasses[itemObject], use).Write));
        keys?.Add(key);
        _itemUse = use;
    }

    /// <summary>Sends a frame that puts the character at rest at a place (an operator teleport).</summary>
    /// <param name="player">The player's channels.</param>
    /// <param name="sender">The connection's sender.</param>
    /// <param name="latest">The client's latest input frame: the frame's tick.</param>
    /// <param name="position">Destination at the character's feet.</param>
    /// <param name="yaw">Heading in radians.</param>
    /// <param name="now">Raid clock.</param>
    /// <returns>False when the frame has to wait; try again on a later tick.</returns>
    public bool SendRest(IPlayerChannelsContext player, ReliableSender sender, uint latest, Vector3D position, double yaw, double now)
    {
        RaidWorld raid = player.Raid;
        RaidPlayer member = player.Member;
        CharacterState rest = new(latest, position, Movement?.Latest.Flashlight ?? false)
        {
            Yaw = yaw,
            ShoulderSwapped = Movement?.Latest.ShoulderSwapped ?? false,
            Stamina = Movement?.Latest.Stamina ?? StaminaState.Full(member.Stamina),
            Wind = OutOfWind(raid, member) ? null : raid.Hazards.WindOn(position, raid.WorldSeconds(now)),
            Nodes = (Movement?.Latest.Nodes ?? NodeLayout.Initial).AtRest(),
        };
        ColdLevels? cold = member.Cold?.Levels;
        GrabSides grabbed = member.Grabs.Sides;
        IReadOnlyDictionary<int, PendulumSlot> resting = PawnBlackboardFrames.State(raid.GameData.Data, latest, new PawnMotion(position, default, yaw, rest) { Cold = cold, Grabbed = grabbed }, 0,
            member.Inventory.Blackboard, member.Weapons.Variables(latest, ItemObjects), TimeOffsetAt(raid, latest, now),
            emptySlots: member.Weapons.EmptyItemSlots(latest), equipPending: member.Weapons.EquipTargetSet(latest - 1), mood: member.Weapons.Mood(latest),
            skills: member.Skills.InFrames, interactionCount: _interactionCount);
        if (WithEndedSlots(player, resting) is not { } state)
        {
            return false;
        }

        uint delivery = checked((uint)BlackboardFrames);
        List<ReliableKey> keys = [sender.Queue(Bunches.Actor(ChannelLayout.Pawn, raid.State.BlackboardFrame(delivery, delivery + 1, state, _blackboardState)))];
        QueueVitals(player, sender, keys);
        QueueItemUse(raid, player.Player, member.Weapons, sender, keys);

        _blackboardKeys = [.. keys];
        (Frame, _blackboardState, _blackboardFocus, _blackboardKnockout, _exhaustedShown, _grabbedShown) = (latest, state, 0, 0, rest.Exhausted, grabbed);
        _containersSent = [.. member.Inventory.Reachable];
        _coldShown = (cold ?? ColdLevels.Warm, now);
        _shelteredShown = OutOfWind(raid, member);
        _inventoryVersion = member.Inventory.Version;
        _weaponVersion = member.Weapons.Version;
        _populatedInventorySent = true;
        BlackboardFrames++;
        return true;
    }

    /// <summary>
    /// Pawn frames carry no interaction the client runs itself, so its own one (requested, holding, succeeded) is reset by each
    /// frame; none are sent while this player breaches and just after it succeeds.
    /// </summary>
    /// <param name="player">The player's channels.</param>
    /// <param name="now">Raid clock.</param>
    /// <returns>True while frames are held.</returns>
    public bool InteractionFramesHeld(IPlayerChannelsContext player, double now) => player.InteractionRunning || now < _framesHeldUntil;

    /// <summary>
    /// Gives other players this character's movement: the input tick before the newest input, at the position the
    /// client reported, with the simulated velocity, stance and locomotion (as the character's own frames carry it),
    /// the held weapons and the aim pitch. Other clients have no item objects of this player, so the weapons go
    /// without item links: the client draws an equipped gun or gadget from its item type. Other clients only show the
    /// character, so its movement goes out through a Snap Hook's throw and pull too, while this player's own frames are
    /// held: the Snap Hook's node carries the hook (other clients draw it and its cable from it), and the move target
    /// and pull node the pulled pose. The character's interaction goes with it (see <see cref="ShowInteraction"/>): other
    /// clients play its animation from the interactor state.
    /// </summary>
    /// <param name="player">The player's channels.</param>
    /// <param name="input">The client's input frames.</param>
    /// <param name="now">Raid clock.</param>
    public void PublishMotion(IPlayerChannelsContext player, InputHistory input, double now)
    {
        if (player.Phase != DeliveryPhase.Possessed || Frame == 0 || player.InputFrame is not { } latest || latest <= PawnBlackboardFrames.FirstTick)
        {
            return;
        }

        RaidPlayer member = player.Member;
        uint tick = latest - 1;
        if ((member.Motion is { } published && published.Client == member.Client && published.Tick >= tick) || !member.Weapons.Describable(tick) || input.Position(latest) is not { } position
            || input.Position(tick) is not { } before || input.Yaw(tick) is not { } yaw || Movement?.State(tick) is not { } character
            || input.Pitch(tick) is not { } pitch)
        {
            return;
        }

        IReadOnlyList<PendulumVariable> weapons = member.Weapons.ObservedVariables(tick, character.SnapHook, character.GrapplingHook);
        long timeOffset = TimeOffsetAt(player.Raid, tick, now);
        double world = player.Raid.WorldSeconds(now);
        member.Grabs.Moves(EscapesOf(character), world);
        PawnInteraction? shown = _shown is { } interaction ? OnCharacterClock(interaction.At(world)) : null;
        (_observedNodes, character) = _observedNodes.Apply(character, tick, shown, _shown?.Node, _shown is { } lining && world >= lining.Interaction.AlignedAt);
        PawnMotion motion = Motion(character, position, before, yaw, input.ActionRotation(tick)) with
        {
            Cold = member.Cold?.Levels,
            Grabbed = member.Grabs.Sides,
            Held = player.Raid.MultiProbeStates.Seat(member.Id, world),
        };
        _published = new PlayerMotion(tick, motion,
            [.. weapons, .. character.SnapHook.ObservedNodes(tick, weapons)], pitch, timeOffset, shown)
        {
            Client = member.Client,
            OnMovingObject = input.Ground(latest) is { PoseTime: > 0 },
        };
        member.Publish(_published);
    }

    /// <summary>
    /// The player's connection closed, so no input publishes their character any more: the interaction the others still see it
    /// in ends, with its interact node, and the character stands where it was.
    /// </summary>
    /// <param name="member">The player.</param>
    public void EndShownInteraction(RaidPlayer member)
    {
        ArgumentNullException.ThrowIfNull(member);
        // A client that connected again publishes the character itself.
        if (_published is not { } last || !ReferenceEquals(member.Motion, last)
            || (_observedNodes.Layout is null && last.Interaction is not { Event: not (LastInteractionEvent.None or LastInteractionEvent.Succeeded or LastInteractionEvent.Failed) }))
        {
            return;
        }

        // A press ends by itself; a hold ends without its player.
        LastInteractionEvent end = _shown switch
        {
            { Interaction.Event: LastInteractionEvent.Succeeded } or { SucceedsAt: not null } => LastInteractionEvent.Succeeded,
            _ => LastInteractionEvent.Failed,
        };
        CharacterState? character = last.Motion.Character is { } seen && Movement?.State(last.Tick) is { } simulated ? seen with { Nodes = simulated.Nodes } : last.Motion.Character;
        _published = last with
        {
            Tick = last.Tick + 1,
            Motion = last.Motion with { Character = character },
            Interaction = last.Interaction is { } interaction ? interaction with { Event = end } : null,
        };
        member.Publish(_published);
    }

    // Whether the character's cold is worth a frame: it went in or out, or its temperature moved and the last frame is a
    // while ago (each frame makes the client take over the server's character state).
    private bool ColdDue(ColdLevels? cold, double now) =>
        cold is { } levels && (levels.Crossed(_coldShown.Levels) || (now >= _coldShown.At + ColdFrameInterval && levels.Moved(_coldShown.Levels)));

    // While a thrown Snap Hook is out (its flight and pull, until the client may use it again or it is finished) the client keeps
    // its own character state: a frame would end them. Raid keeps following its movement reports.
    // Inventory and focus changes go out with the first frame after the hold.
    private bool QuickItemHeld(RaidPlayer member, uint frame)
    {
        bool held = member.Weapons.HoldsFrames(frame);
        switch (held)
        {
            case true when LastQuickItemHold is not { To: null }:
                QuickItemHolds++;
                LastQuickItemHold = (frame, null);
                break;
            case false when LastQuickItemHold is { To: null } hold:
                LastQuickItemHold = (hold.From, frame - 1);
                break;
        }

        return held;
    }

    // A character in the seat of a capsule with the interact node that holds it there, as other players see it: a frame
    // without the node puts the client's character back on its feet.
    private CharacterState InSeat(RaidPlayer member, CharacterState character, uint tick, double world)
    {
        if (!member.Seated || _shown is not { } shown)
        {
            return character;
        }

        return tick <= _observedNodes.Tick
            ? _observedNodes.Layout is { } layout ? character with { Nodes = layout } : character
            : _observedNodes.Apply(character, tick, OnCharacterClock(shown.At(world)), shown.Node, world >= shown.Interaction.AlignedAt).Character;
    }

    // A server-run interaction with its times moved from world time to the character's clock.
    private PawnInteraction OnCharacterClock(PawnInteraction interaction)
    {
        double offset = (double)(TimeOffset ?? 0) / PawnBlackboard.TimePerSecond;
        return interaction with
        {
            RequestedAt = interaction.RequestedAt - offset,
            AlignedAt = interaction.AlignedAt - offset,
            StartedAt = interaction.StartedAt - offset,
            ReequipsGun = _reequipsGun,
        };
    }

    // A tick's movement for a frame: the simulated body when the simulation moves it, otherwise the position the
    // client reported after the tick with the height change it shows.
    private static PawnMotion Motion(CharacterState character, Vector3D reported, Vector3D before, double yaw, PendulumQuaternion? actionRotation) =>
        character.Body is null
            ? new PawnMotion(reported, character.Velocity with { Z = (reported.Z - before.Z) / PawnBlackboard.TickSeconds }, yaw, character, actionRotation)
            : new PawnMotion(character.Position, character.Velocity, yaw, character, actionRotation);

    // What the character does that shakes ARCs off as it starts.
    private static GrabEscapes EscapesOf(CharacterState character) =>
        (character.Rolling ? GrabEscapes.DodgeRoll : GrabEscapes.None)
        | (character.Zipline is not null ? GrabEscapes.Zipline : GrabEscapes.None)
        | (character.OnLadder ? GrabEscapes.Ladder : GrabEscapes.None)
        | (character.SnapHook.Hook.Attached ? GrabEscapes.SnapHook : GrabEscapes.None)
        | (character.Exhausted ? GrabEscapes.Exhaustion : GrabEscapes.None);

    // The character's time offset: a tick's simulation time plus the offset is the raid's world time, which is
    // also the server time on this raid's packets. The client's ticks drift against the raid's clock; like the
    // game, the offset follows in whole steps, so it stays put while the drift is under one step.
    private long TimeOffsetAt(RaidWorld raid, uint tick, double now)
    {
        long ideal = (long)Math.Round(raid.WorldSeconds(now) * PawnBlackboard.TimePerSecond) - ((long)tick * PawnBlackboard.TimePerTick);
        long offset = TimeOffset is { } current
            ? current + (PawnBlackboard.TimeOffsetStep * ((ideal - current) / PawnBlackboard.TimeOffsetStep))
            : ideal - (ideal % PawnBlackboard.TimePerTick);
        TimeOffset = offset;
        if (Movement is { } movement)
        {
            movement.TimeOffset = offset;
        }

        return offset;
    }

    // A hit with the names the client has for its instigator and causer.
    private sealed record NamedHit(PlayerHitReport Hit, (NetObjectReference Instigator, NetObjectReference Causer) Names);

    // An interaction other players see (times in raid world seconds), for a press when it succeeds, and what it plays in the
    // interact node.
    private readonly record struct ShownInteraction(PawnInteraction Interaction, double? SucceedsAt, InteractNodeSource? Node)
    {
        // Its state at a time: a lining-up interaction has started once its start time came, a due press has succeeded.
        public PawnInteraction At(double worldSeconds)
        {
            if (Interaction.Event != LastInteractionEvent.AlignmentStarted)
            {
                return Interaction;
            }

            if (SucceedsAt is { } succeeds && worldSeconds >= succeeds)
            {
                return Interaction with { Event = LastInteractionEvent.Succeeded };
            }

            return worldSeconds >= Interaction.StartedAt ? Interaction with { Event = LastInteractionEvent.Started } : Interaction;
        }
    }
}
