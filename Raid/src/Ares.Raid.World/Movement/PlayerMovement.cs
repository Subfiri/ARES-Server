using Ares.Common.GameData;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Inventory.Handling;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.World.Movement;

/// <summary>
/// A player's character simulation, run from the input frames the client sent, in frame order. It starts at the
/// frame of the pawn's reset frame. A frame the client has not delivered repeats the previous input with its buttons
/// held, so it starts no new press. When such a frame, or a reported position a tick depends on, arrives later, the
/// ticks from the earliest affected one are simulated again, so the state does not depend on how the frames were
/// delivered. With the level's collision the simulation moves the character's body itself and follows the client:
/// when the simulated position ends a tick further than the tolerance from the position the client reports for it,
/// the body continues from the reported one, and within the tolerance it closes a share of the horizontal distance. Without collision the position is the reported one and the reported
/// positions tell whether the character is off the ground (<see cref="AirMotion"/>).
/// </summary>
public sealed partial class PlayerMovement
{
    // Ticks kept, and revisable by late input, for as many frames as the client keeps the server's frames. A frame
    // that arrives after its tick has left this window is ignored.
    private const uint KeptTicks = PendulumFrames.History;

    // The client's movement options: steering above the maximum speed, and braking that would end below the maximum
    // speed while the input still pushes forward stops at the maximum speed.
    private const bool SteerAboveMaximum = true;
    private const bool FixBrakingOvershoot = true;

    // The client's reload-sprint option: whether a running reload blocks sprinting (unless the sprint started after the
    // reload press or is pressed again).
    private const bool ReloadBlocksSprint = false;

    // Buttons whose press is the button down without its previous-frame copy.
    private static readonly (MovementButtons Button, MovementButtons Previous)[] s_pressPairs =
    [
        (MovementButtons.Jump, MovementButtons.PreviousJump),
        (MovementButtons.Crouch, MovementButtons.PreviousCrouch),
        (MovementButtons.DodgeRoll, MovementButtons.PreviousDodgeRoll),
        (MovementButtons.UsingGamepad, MovementButtons.PreviousUsingGamepad),
    ];

    /// <summary>Distance between the simulated and the reported position above which the body follows the report.</summary>
    public const double PositionTolerance = 3;

    // One step of the reported positions' grid.
    private static readonly double s_reportStep = 2 * PawnBlackboard.PositionRange
        / (((PendulumScalarField)PendulumRegistry.Descriptors[PendulumInput.SlotDescriptors[PendulumInput.PositionSlot]].Fields[PendulumInput.PositionXField]).Maximum - 1.0);

    // Share of the remaining horizontal distance to the reported position the body closes each tick while it is within
    // the tolerance, so small differences in speed do not add up.
    private const double FollowShare = 0.1;

    // Ticks a phase followed from the reports (a vault, a ladder animation) may last at most; a client locked for longer
    // is busy with something else.
    private const int MostFollowedTicks = 60;

    // Most ticks a push sets the client's reports aside for, and the furthest the body may get from them meanwhile. The client
    // plays a push only once a frame shows it, so its reports until then leave it out; the simulation moves the body.
    private const uint MostTicksAside = 30;
    private const double FurthestAside = 2000;

    // Ticks after the client's input at which it is known to have a push until its reports are sure to show it.
    private const uint TicksToAnswer = 2;

    // Ticks the slow of an electric shock lasts at most.
    private static readonly int s_slowTicks = (int)Math.Round((ElectrifiedEffects.Slow.Duration ?? 0) / PawnBlackboard.TickSeconds);

    // Ticks into a climb at which the character is on the ladder's line, past getting onto it.
    private static readonly int s_attachedLadderTicks = (int)Math.Ceiling(LadderParameters.AlignmentSeconds / PawnBlackboard.TickSeconds) + 1;

    private uint _start;

    private uint _lastShoulderSwapRequest;
    private Dictionary<uint, LadderStart> _ladderStarts = [];
    private Dictionary<uint, ZiplineLine> _rideStarts = [];
    private FrameChanges<VitalInput> _vitals = new(VitalInput.Alive);
    private FrameChanges<CarriedMovement> _loads = new(CarriedMovement.None);
    private FrameChanges<ShieldSlowdown> _shields = new(ShieldSlowdown.None);
    private FrameChanges<StaminaProfile> _stamina = new(StaminaProfile.Default);
    private Dictionary<uint, float> _staminaGiven = [];
    private HashSet<uint> _hits = [];
    private Dictionary<uint, PushedTick> _pushes = [];
    private uint? _revisedFrom;
    private readonly GameDataSet _data;
    private readonly MapData _map;
    private readonly CollisionWorld? _collision;
    private readonly double _tolerance;
    private readonly MovementSkills _skills;
    private CharacterSimulation _simulation;
    private Dictionary<uint, Tick> _ticks = [];
    private MovementInput _movement;
    private CharacterInput _claims;
    private int _electrifiedTicks;
    private AirMotion _air;
    private double _yaw;

    /// <summary>Starts the simulation at rest.</summary>
    /// <param name="data">The game data the character moves by.</param>
    /// <param name="map">The map it moves on: its ladders and ziplines.</param>
    /// <param name="frame">Input frame of the reset frame; simulation starts with the next one.</param>
    /// <param name="position">Spawn position.</param>
    /// <param name="yaw">Spawn facing in radians.</param>
    /// <param name="collision">The level's collision, or null to keep the reported positions.</param>
    /// <param name="tolerance">See <see cref="PositionTolerance"/>; infinite never follows the reports.</param>
    /// <param name="stamina">The character's stamina profile, or null for that of a new character.</param>
    /// <param name="left">The stamina the character has left, or null for full stamina.</param>
    /// <param name="skills">The character's movement skills, or null for none.</param>
    public PlayerMovement(GameDataSet data, MapData map, uint frame, Vector3D position, double yaw, CollisionWorld? collision = null, double tolerance = PositionTolerance,
        StaminaProfile? stamina = null, StaminaState? left = null, MovementSkills? skills = null)
        : this(data, map, frame, new CharacterState(0, position, false) { Stamina = left ?? StaminaState.Full(stamina ?? StaminaProfile.Default) }, yaw, collision, tolerance, skills)
    {
        _stamina = new FrameChanges<StaminaProfile>(stamina ?? StaminaProfile.Default);
    }

    private PlayerMovement(GameDataSet data, MapData map, uint frame, CharacterState state, double yaw, CollisionWorld? collision, double tolerance, MovementSkills? skills)
    {
        _data = data ?? throw new ArgumentNullException(nameof(data));
        _map = map ?? throw new ArgumentNullException(nameof(map));
        _collision = collision;
        _tolerance = tolerance;
        _skills = skills ?? MovementSkills.None;
        _simulation = CharacterSimulation.From(data, state, collision, _skills);
        (_start, Frame, _yaw) = (frame, frame, yaw);
        _ticks[frame] = new Tick(_simulation.Copy(), default, default, default, yaw, false, false, false, Inputs.None);
    }

    /// <summary>
    /// Starts the simulation again at rest at a position, as the character's frames put it there (a teleport): the next
    /// frame places the body where the client then reports it, without counting it as a re-seed. The character keeps its
    /// stamina of that frame, and the counters their totals apart from the ticks after the frame, which run again.
    /// </summary>
    /// <param name="frame">Input frame the character is placed at; simulation goes on with the next one.</param>
    /// <param name="position">Where the character is placed.</param>
    /// <param name="yaw">Its facing in radians.</param>
    public void Restart(uint frame, Vector3D position, double yaw)
    {
        // Ticks after the restart frame run again from it; what they counted no longer holds.
        MissingFrames -= _ticks.Count(entry => entry.Key > frame && entry.Value.Guessed);
        ForgetReseeds(frame + 1);
        if (_ticks.TryGetValue(frame, out Tick kept))
        {
            (LastReseed, WorstReseed) = (kept.LastReseed, kept.WorstReseed);
        }

        _simulation = CharacterSimulation.From(_data, new CharacterState(0, position, _simulation.State.Flashlight)
        {
            Yaw = yaw,
            ShoulderSwapped = _simulation.State.ShoulderSwapped,
            Stamina = (State(frame) ?? _simulation.State).Stamina,
            GrapplingHook = _simulation.State.GrapplingHook.End(),
            Nodes = _simulation.State.Nodes.AtRest(),
        }, _collision, _skills);
        (_start, Frame, _yaw, _air, _revisedFrom) = (frame, frame, yaw, default, null);
        _ladderStarts.Clear();
        _rideStarts.Clear();
        _pushes.Clear();
        _ticks = new Dictionary<uint, Tick>
        {
            [frame] = new(_simulation.Copy(), default, default, default, yaw, false, false, false, Inputs.None)
            {
                LastReseed = LastReseed,
                WorstReseed = WorstReseed,
            },
        };
    }

    /// <summary>Starts the simulation in a given character state.</summary>
    /// <param name="data">The game data the character moves by.</param>
    /// <param name="map">The map it moves on: its ladders and ziplines.</param>
    /// <param name="frame">Input frame of the state; simulation starts with the next one.</param>
    /// <param name="state">The character's state at that frame.</param>
    /// <param name="yaw">Facing in radians.</param>
    /// <param name="collision">The level's collision, or null to keep the reported positions.</param>
    /// <param name="tolerance">See <see cref="PositionTolerance"/>; infinite never follows the reports.</param>
    /// <param name="skills">The character's movement skills, or null for none.</param>
    /// <returns>The simulation.</returns>
    public static PlayerMovement From(GameDataSet data, MapData map, uint frame, CharacterState state, double yaw, CollisionWorld? collision = null,
        double tolerance = PositionTolerance, MovementSkills? skills = null) =>
        new(data, map, frame, state, yaw, collision, tolerance, skills);

    /// <summary>The raid's wind storm, which pushes the character, or null for none.</summary>
    public StormWind? Wind { get; init; }

    /// <summary>Moving grapple targets (such as walking ARCs), or null for static level collision only.</summary>
    public GrappleTargets? GrappleTargets { get; init; }

    /// <summary>
    /// What the client adds to a frame's simulation time to get the raid's world time (<see cref="PawnBlackboard.TimeOffsetField"/>),
    /// by which it reads the wind.
    /// </summary>
    public long TimeOffset { get; set; }

    // Input frames a tick reads besides its own: the reported positions around it and the next frame's weapon controls.
    [Flags]
    private enum Inputs : byte
    {
        None = 0,
        Previous = 1 << 0,
        Own = 1 << 1,
        Next = 1 << 2,
    }

    /// <summary>Latest simulated frame.</summary>
    public uint Frame { get; private set; }

    /// <summary>Simulated frames whose input the client has not delivered.</summary>
    public int MissingFrames { get; private set; }

    /// <summary>Delivered input frames that asked for a shoulder swap, each counted once.</summary>
    public int ShoulderSwapRequests { get; private set; }

    /// <summary>Simulated frames after which the body continued from the reported position.</summary>
    public int Reseeds => ReseedCounts.Total;

    /// <summary>The same frames by what they were like.</summary>
    public PositionReseedCounts ReseedCounts { get; private set; }

    /// <summary>The latest such frame.</summary>
    public PositionReseed? LastReseed { get; private set; }

    /// <summary>Simulated minus reported position after the latest simulated frame, before any following.</summary>
    public Vector3D LastError { get; private set; }

    /// <summary>Largest distance the simulation was off when the body continued from a reported position.</summary>
    public double WorstReseed { get; private set; }

    /// <summary>Whether only the client's reports have the character stand on the latest simulated frame: the level's collision holds no ground there.</summary>
    public bool StandsByReportsOnly { get; private set; }

    /// <summary>State after the latest simulated frame.</summary>
    public CharacterState Latest => _simulation.State;

    /// <summary>
    /// Whether the latest simulated frame holds the movement's or a melee attack's equip block, which the next frame's equip
    /// request reads.
    /// </summary>
    public bool EquipBlocked => (Latest.GraphFlags(_data)
        & (_data.Names.GraphTags.AbilityBlockEquipItemPendulumMove.Mask | _data.Names.GraphTags.AbilityBlockEquipItemPendulumMelee.Mask)) != 0;

    /// <summary>
    /// Whether the latest simulated frame holds the movement's reload block (heavy landing, roll, vault, ladder, zipline), which the
    /// next frame's weapon update reads: it interrupts a running reload and ignores a reload press.
    /// </summary>
    public bool ReloadBlocked => (Latest.GraphFlags(_data) & _data.Names.GraphTags.AbilityBlockReloadPendulumMove.Mask) != 0;

    /// <summary>
    /// What the next frame's mood and melee attack read from the latest simulated frame: aiming, sprinting, a gadget's use,
    /// what blocks a primary use, exhaustion.
    /// </summary>
    public MoodInput MoodInput => new(Latest.HeldItem?.Zoom ?? false, Latest.Locomotion == LocoMode.Sprinting, Latest.HeldItem?.PrimaryUseTag ?? false)
    {
        SecondsSinceAim = Latest.SimulationSeconds + PawnBlackboard.TickSeconds - Latest.HeldItem?.ZoomEndedAt,
        AimBlocked = AimBlocked,
        Carriage = WeaponSpread.Carriage(Latest.Stance, Latest.Locomotion),
        Speed = Math.Sqrt((Latest.Velocity.X * Latest.Velocity.X) + (Latest.Velocity.Y * Latest.Velocity.Y) + (Latest.Velocity.Z * Latest.Velocity.Z)),
        FireBlocked = Latest is { Zipline: not null } or { Downed.Exited: false }
            || (Latest.GraphFlags(_data) & _data.Names.GraphTags.AbilityBlockFirePrimaryPendulumMove.Mask) != 0,
        Exhausted = Latest.Exhausted,
        OnZipline = Latest.Zipline is not null,
    };

    /// <summary>
    /// Whether the latest simulated frame holds the movement's block of the secondary use, which the next frame's aim reads.
    /// </summary>
    public bool AimBlocked => (Latest.GraphFlags(_data) & _data.Names.GraphTags.AbilityBlockFireSecondaryPendulumMove.Mask) != 0;

    /// <summary>An independent copy for speculative packet processing.</summary>
    /// <returns>The copy.</returns>
    public PlayerMovement Copy()
    {
        PlayerMovement copy = (PlayerMovement)MemberwiseClone();
        copy._simulation = _simulation.Copy();
        copy._ticks = new Dictionary<uint, Tick>(_ticks);
        copy._ladderStarts = new Dictionary<uint, LadderStart>(_ladderStarts);
        copy._rideStarts = new Dictionary<uint, ZiplineLine>(_rideStarts);
        copy._vitals = _vitals.Copy();
        copy._loads = _loads.Copy();
        copy._shields = _shields.Copy();
        copy._stamina = _stamina.Copy();
        copy._stoppedWinds = _stoppedWinds.Copy();
        copy._sheltered = _sheltered.Copy();
        copy._staminaGiven = new Dictionary<uint, float>(_staminaGiven);
        copy._hits = [.. _hits];
        copy._pushes = new Dictionary<uint, PushedTick>(_pushes);
        return copy;
    }

    /// <summary>
    /// The character's vitals change with an input frame: from that tick on the movement reads them, until the next
    /// change. A downed or dead status runs the death and downed nodes (<see cref="CharacterSimulation.StepDowned"/>);
    /// back to alive, a downed character stands up and returns to ground movement. A change for a tick already simulated
    /// runs that tick again on the next revision. A climb asked for from that tick on is dropped: it was asked for in the
    /// life state that just ended, and neither a downed or dead character nor one standing up starts a climb.
    /// </summary>
    /// <param name="frame">Input frame from which the vitals hold.</param>
    /// <param name="vitals">The vitals.</param>
    public void SetVitals(uint frame, VitalInput vitals)
    {
        _vitals.Set(frame, vitals);
        foreach (uint climb in _ladderStarts.Keys.Where(climb => climb >= frame).ToList())
        {
            _ladderStarts.Remove(climb);
        }

        RunAgainFrom(frame);
    }

    /// <summary>The vitals the movement reads on a tick: the latest change at or before it, alive without one.</summary>
    /// <param name="frame">Input frame of the tick.</param>
    /// <returns>The vitals.</returns>
    public VitalInput VitalsAt(uint frame) => _vitals.At(frame);

    /// <summary>
    /// The character's carried load from a frame on. It holds until the next change; ticks from that frame that have run
    /// already run again on the next revision.
    /// </summary>
    /// <param name="frame">Input frame.</param>
    /// <param name="load">What the load does to the movement.</param>
    public void SetLoad(uint frame, CarriedMovement load)
    {
        _loads.Set(frame, load);
        RunAgainFrom(frame);
    }

    /// <summary>The character's carried load on a frame.</summary>
    /// <param name="frame">Input frame.</param>
    /// <returns>What the load does to the movement; <see cref="CarriedMovement.None"/> before the first change.</returns>
    public CarriedMovement LoadAt(uint frame) => _loads.At(frame);

    /// <summary>
    /// The slowdown of the character's shield from a frame on. It holds until the next change; ticks from that frame that
    /// have run already run again on the next revision.
    /// </summary>
    /// <param name="frame">Input frame.</param>
    /// <param name="shield">What the shield does to the speed.</param>
    public void SetShield(uint frame, ShieldSlowdown shield)
    {
        _shields.Set(frame, shield);
        RunAgainFrom(frame);
    }

    /// <summary>The slowdown of the character's shield on a frame.</summary>
    /// <param name="frame">Input frame.</param>
    /// <returns>What the shield does to the speed; <see cref="ShieldSlowdown.None"/> before the first change.</returns>
    public ShieldSlowdown ShieldAt(uint frame) => _shields.At(frame);

    /// <summary>
    /// The character's stamina profile from a frame on. It holds until the next change; ticks from that frame that have run
    /// already run again on the next revision.
    /// </summary>
    /// <param name="frame">Input frame.</param>
    /// <param name="profile">The profile.</param>
    public void SetStamina(uint frame, StaminaProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _stamina.Set(frame, profile);
        RunAgainFrom(frame);
    }

    /// <summary>The character's stamina profile on a frame.</summary>
    /// <param name="frame">Input frame.</param>
    /// <returns>The profile; the one the simulation started with before the first change.</returns>
    public StaminaProfile StaminaAt(uint frame) => _stamina.At(frame);

    /// <summary>
    /// Something other than its movement gives the character stamina on a frame. A tick that has run already runs again on
    /// the next revision.
    /// </summary>
    /// <param name="frame">Input frame.</param>
    /// <param name="amount">The stamina; what would pass the maximum is lost.</param>
    public void GiveStamina(uint frame, float amount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        ChangeStamina(frame, amount);
    }

    /// <summary>
    /// Something other than its movement takes stamina from the character on a frame. A tick that has run already runs again
    /// on the next revision.
    /// </summary>
    /// <param name="frame">Input frame.</param>
    /// <param name="amount">The stamina; the character loses no more than it has.</param>
    public void TakeStamina(uint frame, float amount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        ChangeStamina(frame, -amount);
    }

    private void ChangeStamina(uint frame, float change)
    {
        _staminaGiven[frame] = _staminaGiven.GetValueOrDefault(frame) + change;
        RunAgainFrom(frame);
    }

    /// <summary>
    /// The character took damage before a frame, which ends what only an unhurt character keeps up
    /// (<see cref="CharacterSimulation.TakeHit"/>). A tick that has run already runs again on the next revision.
    /// </summary>
    /// <param name="frame">Input frame.</param>
    public void TakeHit(uint frame)
    {
        _hits.Add(frame);
        RunAgainFrom(frame);
    }

    /// <summary>
    /// Something pushes the character on a frame, which knocks it back (<see cref="CharacterSimulation.StepKnockback"/>) unless
    /// it is down, being pushed already or landing heavily. Of several pushes on a frame the hardest counts. The client learns
    /// of it from a frame: until its reports show the push they are set aside (<see cref="AnswerPush"/>). A tick that has run
    /// already runs again on the next revision.
    /// </summary>
    /// <param name="frame">Input frame.</param>
    /// <param name="push">The push.</param>
    public void KnockBack(uint frame, Push push)
    {
        if (!push.Counts)
        {
            return;
        }

        _pushes[frame] = _pushes.TryGetValue(frame, out PushedTick known) ? known with { Push = known.Push.Or(push) } : new PushedTick(push, frame + MostTicksAside);
        RunAgainFrom(frame);
    }

    /// <summary>
    /// The client has a frame that shows a knockback: its reports count again from shortly after its latest input, or from
    /// where they would have anyway if that is earlier.
    /// </summary>
    /// <param name="start">The knockback's first tick (<see cref="KnockbackState.StartFrame"/>).</param>
    /// <param name="latest">The client's latest input frame.</param>
    public void AnswerPush(uint start, uint latest)
    {
        if (!_pushes.TryGetValue(start, out PushedTick pushed) || latest + TicksToAnswer >= pushed.BelievedFrom)
        {
            return;
        }

        _pushes[start] = pushed with { BelievedFrom = latest + TicksToAnswer };
        RunAgainFrom(latest + TicksToAnswer);
    }

    /// <summary>
    /// The client pressed a ladder's climb interaction with the input frame: from that tick the character climbs the
    /// ladder (<see cref="CharacterSimulation.StepOnLadder"/>) until it leaves it.
    /// </summary>
    /// <param name="frame">Input frame of the climb request.</param>
    /// <param name="ladder">Index of the ladder in the map's ladders (<see cref="MapData.Ladders"/>).</param>
    /// <param name="topEntry">Whether the press was on the ladder's top entry.</param>
    /// <param name="attached">Whether the character is already on the ladder's line, past getting onto it.</param>
    public void Climb(uint frame, int ladder, bool topEntry, bool attached = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ladder);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(ladder, _map.Ladders.Length);
        if (_ladderStarts.TryAdd(frame, new LadderStart(ladder, topEntry, attached)))
        {
            RunAgainFrom(frame);
        }
    }

    /// <summary>
    /// The client pressed a zipline's attach interaction with the input frame: from that tick the character rides the line
    /// (<see cref="ZiplineRide"/>) while its reported hands stay on it. The body keeps following the reports.
    /// </summary>
    /// <param name="frame">Input frame of the attach press.</param>
    /// <param name="line">The line: one the map places, or that of a launcher.</param>
    public void Ride(uint frame, ZiplineLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (_rideStarts.TryAdd(frame, line))
        {
            RunAgainFrom(frame);
        }
    }

    /// <summary>
    /// Leaves out the frames up to one the client jumped far past: the character is on that frame as it was after its
    /// latest simulated one, and simulation goes on with the next. The frames left out count as missing.
    /// </summary>
    /// <param name="frame">Input frame to go on from; nothing changes when it is simulated already.</param>
    public void SkipTo(uint frame)
    {
        if (frame <= Frame)
        {
            return;
        }

        // What a hit or gas did on a frame left out happens on the next one instead.
        float given = _staminaGiven.Where(entry => entry.Key > Frame && entry.Key <= frame).Sum(entry => entry.Value);
        if (given != 0)
        {
            _staminaGiven[frame + 1] = _staminaGiven.GetValueOrDefault(frame + 1) + given;
        }

        if (_hits.Any(hit => hit > Frame && hit <= frame))
        {
            _hits.Add(frame + 1);
        }

        foreach ((_, PushedTick missed) in _pushes.Where(entry => entry.Key > Frame && entry.Key <= frame).ToList())
        {
            KnockBack(frame + 1, missed.Push);
        }

        MissingFrames += checked((int)(frame - Frame));
        Tick kept = _ticks[Frame] with { Guessed = false, Reseeded = false, Missing = Inputs.None };
        _ticks = new Dictionary<uint, Tick> { [frame] = kept };
        (_start, Frame, _revisedFrom) = (frame, frame, null);
    }

    /// <summary>Simulates the next frame, after revising the ticks late input frames have reached.</summary>
    /// <param name="input">The client's input history.</param>
    /// <param name="armed">Whether a weapon is in the character's hands; a revision keeps each tick's value.</param>
    /// <param name="heldItem">
    /// The held item and its weapon state after the frame's weapon input, or null to leave the held item out; a revision
    /// keeps each tick's value. The frame's weapon controls are read from the input history.
    /// </param>
    /// <returns>The frame's state.</returns>
    public CharacterState Advance(InputHistory input, bool armed, HeldItemInput? heldItem = null)
    {
        Revise(input);
        return Simulate(input, armed, heldItem);
    }

    /// <summary>
    /// Simulates again, in order, the kept ticks that ran before one of the input frames they read had arrived,
    /// from the earliest such tick up to <see cref="Frame"/>, each with the weapon state it first ran with.
    /// </summary>
    /// <param name="input">The client's input history.</param>
    /// <returns>The earliest tick simulated again, or null when no late frame reached a kept tick.</returns>
    public uint? Revise(InputHistory input)
    {
        ArgumentNullException.ThrowIfNull(input);
        uint? earliest = _ticks
            .Where(entry => entry.Value.Missing != Inputs.None && _ticks.ContainsKey(entry.Key - 1) && Arrived(input, entry.Key, entry.Value.Missing))
            .Select(entry => (uint?)entry.Key)
            .Append(_revisedFrom is { } climbed && _ticks.ContainsKey(climbed - 1) ? climbed : null)
            .Min();
        _revisedFrom = null;
        if (earliest is not { } first)
        {
            return null;
        }

        uint last = Frame;
        Tick before = _ticks[first - 1];
        MissingFrames -= _ticks.Count(entry => entry.Key >= first && entry.Value.Guessed);
        ForgetReseeds(first);
        (LastReseed, WorstReseed) = (before.LastReseed, before.WorstReseed);
        (_simulation, _movement, _claims, _air, _yaw) = (before.Simulation.Copy(), before.Movement, before.Claims, before.Air, before.Yaw);
        _electrifiedTicks = before.ElectrifiedTicks;
        Frame = first - 1;
        while (Frame < last)
        {
            Tick kept = _ticks[Frame + 1];
            Simulate(input, kept.Armed, kept.HeldItem);
        }

        return first;
    }

    /// <summary>The state after a simulated frame.</summary>
    /// <param name="frame">Input frame.</param>
    /// <returns>The state, or null when the frame was not simulated or is too old.</returns>
    public CharacterState? State(uint frame) => frame != _start && _ticks.TryGetValue(frame, out Tick tick) ? tick.Simulation.State : null;

    // What a tick reads changed: when it has run already, it runs again on the next revision, and those after it.
    private void RunAgainFrom(uint frame)
    {
        if (frame <= Frame && frame > _start)
        {
            _revisedFrom = Math.Min(_revisedFrom ?? frame, frame);
        }
    }

    private static bool Arrived(InputHistory input, uint frame, Inputs missing) =>
        (missing.HasFlag(Inputs.Previous) && input.Received(frame - 1))
        || (missing.HasFlag(Inputs.Own) && input.Received(frame))
        || (missing.HasFlag(Inputs.Next) && input.Received(frame + 1));

    private static MovementInput Held(MovementInput input)
    {
        MovementButtons buttons = input.Buttons;
        foreach ((MovementButtons button, MovementButtons previous) in s_pressPairs)
        {
            buttons = buttons.HasFlag(button) ? buttons | previous : buttons & ~previous;
        }

        return input with { Buttons = buttons };
    }

    // The held item with the weapon controls of its frame.
    private static HeldItemInput? HeldControls(HeldItemInput? heldItem, WeaponInput? weapon, bool aimBlocked) =>
        heldItem is { } item
            ? item.With(weapon) with { ReloadBlocksSprint = ReloadBlocksSprint, ZoomAllowed = item.ZoomAllowed && !aimBlocked }
            : null;

    // A repeated input holds the flashlight button rather than pressing it, and does not repeat a shoulder swap request.
    private static CharacterInput Held(CharacterInput input) =>
        input with
        {
            Flags = ((input.Flags & (1UL << PendulumInput.FlashlightDownBit)) != 0
                ? input.Flags | (1UL << PendulumInput.FlashlightPreviousDownBit)
                : input.Flags & ~(1UL << PendulumInput.FlashlightPreviousDownBit))
                & ~(1UL << PendulumInput.ShoulderSwapRequestedBit),
        };

    private CharacterState Simulate(InputHistory input, bool armed, HeldItemInput? heldItem)
    {
        ArgumentNullException.ThrowIfNull(input);
        uint frame = Frame + 1;
        bool guessed = false;
        StandsByReportsOnly = false;
        if (input.Movement(frame) is { } movement && input.Claims(frame) is { } claims)
        {
            (_movement, _claims) = (movement, claims);
            _yaw = input.Yaw(frame) ?? _yaw;
            if (claims.ShoulderSwapRequested && frame > _lastShoulderSwapRequest)
            {
                (ShoulderSwapRequests, _lastShoulderSwapRequest) = (ShoulderSwapRequests + 1, frame);
            }
        }
        else
        {
            (_movement, _claims) = (Held(_movement) with { Frame = frame }, Held(_claims) with { Frame = frame });
            guessed = true;
            MissingFrames++;
        }

        _air = _air.Next(_movement.JumpPressed, input.Weapon(frame + 1)?.FireBlocked ?? false, input.Position(frame - 1), input.Position(frame), input.Position(frame + 1));

        if (_rideStarts.TryGetValue(frame, out ZiplineLine? ridden))
        {
            _simulation.AttachZipline(ridden);
        }

        if (_hits.Contains(frame))
        {
            _simulation.TakeHit();
        }

        // A ladder climb starts with the client's press on the ladder's interaction; after its animated phases and a
        // followed vault the body follows the reports while the client is in the air or locked in the action.
        bool aimBlocked = AimBlocked;
        if (aimBlocked)
        {
            _simulation.EndAim();
        }

        CharacterState previous = _simulation.State;
        if (Wind is not null || Frigate is not null)
        {
            Vector3D feet = previous.Body?.Position ?? previous.Position;
            double time = (((double)frame * PawnBlackboard.TimePerTick) + TimeOffset) / PawnBlackboard.TimePerSecond;
            bool sheltered = _sheltered.At(frame);
            _simulation.Blow(sheltered ? null : Wind?.On(feet, previous.OnCrouchedCapsule, time),
                sheltered ? null : Frigate?.WindOn(IndoorSpaces.BodyOf(feet, previous.OnCrouchedCapsule), time, _collision, StoppedWindsAt(frame)));
        }

        // The Snap Hook item ticks before the movement node; its move target may start a pull this tick. The Grappling Hook's
        // rope may start a swing the same way.
        _simulation.StepSnapHookItem(SnapHookControls.From(heldItem?.SnapHookReady ?? false, input.Weapon(frame), _yaw, input.Pitch(frame) ?? 0,
            input.CameraOffset(frame)), frame);
        bool fireDown = input.Weapon(frame)?.FireDown ?? false;
        _simulation.StepGrapplingHookItem(GrapplingHookControls.From(heldItem?.GrapplingHook, input.Weapon(frame), FlatGroundMovement.Direction(_movement, _yaw), _yaw,
            input.Pitch(frame) ?? 0), frame, GrappleTargets);
        bool locked = _air.Unsettled || (input.Weapon(frame + 1)?.FireBlocked ?? false);
        VitalInput vitals = VitalsAt(frame);
        bool down = vitals.Status != VitalStatus.Alive || previous.Downed is { Exited: false };
        KnockbackState? knockback = down ? null : _simulation.KnockbackOn(frame, _yaw, _pushes.TryGetValue(frame, out PushedTick pushed) ? pushed.Push : Push.None);
        bool leavesKnockback = knockback is null && _simulation.LeaveKnockback(frame);
        // A character that is down, standing up or being pushed starts no climb.
        LadderState? start = !down && knockback is null && _ladderStarts.TryGetValue(frame, out LadderStart begun)
            ? LadderMovement.Begin(LadderLine.From(_map.Ladders[begun.Ladder]), begun.TopEntry) with { Ticks = begun.Attached ? s_attachedLadderTicks : 0 }
            : null;
        bool followingLadder = start is null && previous.Ladder is null && previous.LadderFollowedTicks is > 0 and < MostFollowedTicks && locked;
        bool followingVault = start is null && previous.Ladder is null && !followingLadder && previous.VaultFollowedTicks is > 0 and < MostFollowedTicks
            && (VaultDetection.Requested(_claims) || (input.Weapon(frame + 1)?.FireBlocked ?? false));
        // A fall that downed the character plays out its heavy landing, which may start on this very tick, with the character
        // down; the downed node takes over once it is over. Without a landing the character goes down as from any hit.
        bool landingFatally = down && vitals.KilledByFall && previous is { Downed: null, LandingFinished: false, LandingBlend.Total: 0 };
        CharacterSimulation? unlanded = landingFatally ? _simulation.Copy() : null;
        // The client says on which ticks its character is electrified: it moves at the slow's speeds on those, for as long as a slow lasts.
        bool electrified = _claims.Electrified;
        _electrifiedTicks = electrified ? _electrifiedTicks + 1 : 0;
        MovementModifierInput carried = LoadAt(frame).Input(electrified && _electrifiedTicks <= s_slowTicks);
        StaminaProfile stamina = StaminaAt(frame);
        MovementModifierInput load = carried with
        {
            Attributes = ShieldAt(frame).Slow(carried.Attributes),
            Exhausted = previous.Exhausted,
            DisableExhaustedVault = stamina.ExhaustedVaultsDisabled,
            EncumberedSprinting = _skills.EncumberedSprinting,
            EncumberedMoveSpeedMultiplier = _skills.EncumberedMoveSpeedMultiplier,
            CrouchSpeedMultiplier = _skills.CrouchSpeedMultiplier,
        };
        MovementModifiers modifiers = MovementModifiers.From(load);
        SlideMovementParameters slide = SlideMovementParameters.ForSurface(_simulation.State.Body?.Ground.Surface ?? default);
        _simulation.Carry(modifiers.GraphTags(_data.Names.GraphTags));
        CharacterState state = landingFatally switch
        {
            _ when knockback is { } knocked => _simulation.StepKnockback(_claims, _yaw, PawnBlackboard.TickSeconds, knocked, input.Position(frame), electrified),
            // A character that is down, or stands up, is held by the death and downed nodes.
            false when down => _simulation.StepDowned(_claims, _movement, _yaw, PawnBlackboard.TickSeconds, vitals, SteerAboveMaximum, FixBrakingOvershoot,
                input.Position(frame)),
            // A fatal fall that ended on a hook's rope lands in the hook's own tick, as it did before it was known to be fatal.
            _ when start is null && (previous.SnapHook.Pull is not null || (!landingFatally && _simulation.PullStarts(frame))) => _simulation.StepPulled(_claims, _movement,
                _yaw, PawnBlackboard.TickSeconds, input.Weapon(frame)?.SecondaryPressed ?? false, input.Position(frame + 1), input.Position(frame),
                _air.Unsettled, modifiers.RunScale),
            _ when start is null && (!landingFatally || previous.GrapplingHook.Swing is not null) && _simulation.Swings(fireDown) => _simulation.StepSwinging(_claims, _movement, _yaw, PawnBlackboard.TickSeconds, fireDown,
                input.Position(frame + 1), input.Position(frame), _air.Unsettled, modifiers.RunScale),
            false when start is not null || previous.Ladder is not null || (followingLadder && input.Position(frame + 1) is not null) => _simulation.StepOnLadder(
                _claims, _movement, _yaw, PawnBlackboard.TickSeconds, input.Position(frame + 1), input.Position(frame), start, _air.Unsettled, electrified,
                modifiers.RunScale),
            false when followingVault && input.Position(frame + 1) is { } vaulting => _simulation.StepFollowingVault(_claims, _movement, PawnBlackboard.TickSeconds,
                vaulting, input.Position(frame), _yaw, _air.Unsettled, electrified, modifiers.RunScale),
            _ => _simulation.StepOnGround(_claims, _movement, _yaw, PawnBlackboard.TickSeconds,
                modifiers.Run(armed), SteerAboveMaximum, FixBrakingOvershoot,
                input.Position(frame), electrified, modifiers.Sprint(armed) with { DurationBonus = _skills.SprintBurstSeconds },
                slide: slide with { FrictionMultiplier = slide.FrictionMultiplier * _skills.SlideFrictionMultiplier },
                crouched: GroundMovementParameters.Crouched with { MaximumSpeed = modifiers.CrouchSpeed }, unsettled: _air.Unsettled,
                vaults: leavesKnockback || modifiers.VaultsBlocked ? null : _data.Movement.Vaults(armed, exhausted: modifiers.ExhaustedVaults),
                pitch: input.Pitch(frame) ?? 0,
                heldItem: HeldControls(heldItem, input.Weapon(frame), aimBlocked), fatalFall: landingFatally, aimingSpeed: modifiers.AimingSpeed,
                loaded: modifiers, ram: RamOn(input, frame, armed)),
        };

        VaultState? vaulted = state.Vault;
        bool reseeded = false;
        if (_collision is not null && state.Body is { } body && input.Position(frame + 1) is { } reported && !SetAside(frame, body.Position, reported))
        {
            double distance = Math.Sqrt(Square(body.Position.X - reported.X) + Square(body.Position.Y - reported.Y) + Square(body.Position.Z - reported.Z));
            LastError = new Vector3D(body.Position.X - reported.X, body.Position.Y - reported.Y, body.Position.Z - reported.Z);
            bool first = frame == _start + 1;
            double vertical = input.Position(frame) is { } before ? ReportedVertical(previous, (reported.Z - before.Z) / PawnBlackboard.TickSeconds) : body.Velocity.Z;
            bool crouched = _movement.Buttons.HasFlag(MovementButtons.Crouch);
            if (first && distance > s_reportStep)
            {
                // The client starts from the reset frame's position; within one step of its coarser reports the body keeps its own.
                BodyState placed = BodyMotion.Start(_collision, reported, body.Velocity with { Z = 0 });
                state = _simulation.Reseat(placed with { Jumping = placed.Airborne && (body.Jumping || placed.Jumping), JumpRequestedAt = body.JumpRequestedAt },
                    airUnsettled: _air.Unsettled, crouched: crouched);
            }
            else if (start is { TopEntry: true } || (state.LadderFollowedTicks == 1 && previous.LadderFollowedTicks == 0))
            {
                // A ladder phase the game animates starts: it follows the reports, which counts once.
                reseeded = Count(frame, body, input.Position(frame), reported);
            }
            else if (state.VaultMissed || (state.Vault is not null && distance > _tolerance))
            {
                // The client vaults where the simulation found no vault, or off the simulated path: the body follows its
                // reports for the rest of that vault, which counts once.
                state = _simulation.FollowVault(PawnBlackboard.TickSeconds, reported, input.Position(frame), _air.Unsettled);
                reseeded = previous.VaultFollowedTicks == 0 && Count(frame, body, input.Position(frame), reported);
            }
            else if ((state.Ladder is not null && distance > _tolerance) || (state.Landing is not null && (state.LandingFollowed || distance > _tolerance))
                || (state.Knockback is { Running: true, Followed: var strays } && (strays || distance > _tolerance))
                || (state is { Ramming: true, Ram.Followed: var strayed } && (strayed || distance > _tolerance)))
            {
                // A climb, a heavy landing, a knockback or a ram whose path left the client's continues from the reports; that
                // counts once.
                bool counted = state.Ladder is not null
                    ? state.LadderDiverged
                    : state.LandingFollowed || state is { Knockback: { Running: true, Followed: true } } or { Ramming: true, Ram.Followed: true };
                state = _simulation.FollowReport(BodyMotion.Start(_collision, reported, body.Velocity with { Z = vertical }) with { Jumping = false },
                    Stands(input.Position(frame), reported, state.Velocity));
                reseeded = !counted && Count(frame, body, input.Position(frame), reported);
            }
            else
            {
                switch (state)
                {
                    case { Vault: null, Ladder: null, LadderFollowedTicks: 0 } when distance > _tolerance:
                        // In the air the vertical speed the reports show; on the ground the body's own, which follows the ground.
                        // The horizontal speed follows the reports too, as far as the character's movement reaches it.
                        Vector3D moving = state.ReachableSpeed is { } reach
                            ? ReportedSpeed.Follow(body.Velocity, input.Position(frame - 1), input.Position(frame), reported, s_reportStep, reach)
                            : body.Velocity;
                        BodyState placed = BodyMotion.Start(_collision, reported, moving with { Z = vertical });
                        placed = placed.Airborne ? placed : placed with { Velocity = moving, AgainstWall = body.AgainstWall };
                        state = _simulation.Reseat(placed with { Jumping = placed.Airborne && (body.Jumping || placed.Jumping), JumpRequestedAt = body.JumpRequestedAt },
                            airUnsettled: _air.Unsettled, crouched: crouched);
                        reseeded = Count(frame, body, input.Position(frame), reported);
                        break;
                    case { Vault: null, Ladder: null } when double.IsFinite(_tolerance):
                        // Paths of their own (a vault, a climb) keep to them; ordinary movement closes a share of the distance.
                        state = _simulation.Reseat(body with
                        {
                            Position = body.Position with
                            {
                                X = body.Position.X + ((reported.X - body.Position.X) * FollowShare),
                                Y = body.Position.Y + ((reported.Y - body.Position.Y) * FollowShare),
                            },
                        }, airUnsettled: _air.Unsettled, crouched: crouched);
                        break;
                }
            }

            // The client stands on something the level's collision does not hold (an actor the raid spawns, such as a raider
            // hatch): a body left falling there would keep the character's frames back for as long as it stands on it.
            // A run up a wall climbs almost as evenly, but holds itself, and a Powered Descender makes a fall as even.
            if (state is
                {
                    Body: { } unsupported, Vault: null, VaultFollowedTicks: 0, Ladder: null, LadderFollowedTicks: 0, WallRun: null, WallRunExitTicks: 0,
                    Landing: null, Zipline: null, SnapHook.Busy: false, GrapplingHook.Hook.Attached: false, Pushed: false,
                }
                && !BodyMotion.Supported(unsupported) && heldItem?.Descender?.Works(frame) != true && StandsByReports(input, frame))
            {
                state = _simulation.Reseat(BodyMotion.StandAt(unsupported, reported), allowLanding: false, airUnsettled: false, crouched: crouched);
                StandsByReportsOnly = true;
            }
        }

        // A landing the re-seed started is the fatal one too; a tick that started none goes down as from any hit.
        if (unlanded is not null && _simulation.LandFatally() is { } landed)
        {
            state = landed;
        }
        else if (unlanded is not null)
        {
            _simulation = unlanded;
            state = _simulation.StepDowned(_claims, _movement, _yaw, PawnBlackboard.TickSeconds, vitals, SteerAboveMaximum, FixBrakingOvershoot,
                input.Position(frame));
        }

        if (state.Zipline is not null && input.Position(frame + 1) is { } riding)
        {
            _simulation.FollowZipline(input.Position(frame), riding, _movement.JumpPressed);
        }

        // A dead character's stamina is assumed to stay as it was.
        state = vitals.Status == VitalStatus.Dead ? _simulation.State : _simulation.StepStamina(previous, _movement, vaulted, stamina, _staminaGiven.GetValueOrDefault(frame),
            heldItem?.Melee, heldItem?.Bash, heldItem?.Descender);
        Frame = frame;
        Inputs missing = (input.Received(frame - 1) ? Inputs.None : Inputs.Previous)
            | (input.Received(frame) ? Inputs.None : Inputs.Own)
            | (input.Received(frame + 1) ? Inputs.None : Inputs.Next);
        _ticks[frame] = new Tick(_simulation.Copy(), _movement, _claims, _air, _yaw, armed, guessed, reseeded, missing)
        {
            HeldItem = heldItem,
            ElectrifiedTicks = _electrifiedTicks,
            LastReseed = LastReseed,
            WorstReseed = WorstReseed,
        };
        _ticks.Remove(frame - KeptTicks);
        _ladderStarts.Remove(frame - KeptTicks);
        _rideStarts.Remove(frame - KeptTicks);
        _staminaGiven.Remove(frame - KeptTicks);
        _hits.Remove(frame - KeptTicks);
        _pushes.Remove(frame - KeptTicks);
        uint oldest = frame > KeptTicks ? frame - KeptTicks : 0;
        _vitals.ForgetBefore(oldest);
        _loads.ForgetBefore(oldest);
        _shields.ForgetBefore(oldest);
        _stamina.ForgetBefore(oldest);
        _stoppedWinds.ForgetBefore(oldest);
        _sheltered.ForgetBefore(oldest);
        return state;
    }

    /// <summary>
    /// Whether a simulated tick moved a pushed character without the client's reports, which do not show the push yet: a frame
    /// of that tick would put the client where only the simulation has it.
    /// </summary>
    /// <param name="frame">The tick's input frame.</param>
    /// <returns>True until the reports count again.</returns>
    public bool WithoutReports(uint frame) => double.IsFinite(_tolerance) && State(frame) is { Knockback: { Strayed: false } knockback }
        && _pushes.TryGetValue(knockback.StartFrame, out PushedTick pushed) && frame < pushed.BelievedFrom;

    // Whether the client's report after a tick leaves out a push the client does not know of yet. A body that gets too far from
    // the reports goes back to them for good.
    private bool SetAside(uint frame, Vector3D body, Vector3D reported)
    {
        if (!double.IsFinite(_tolerance) || _simulation.State.Knockback is not { Strayed: false } knockback
            || !_pushes.TryGetValue(knockback.StartFrame, out PushedTick pushed) || frame >= pushed.BelievedFrom)
        {
            return false;
        }

        if (Square(body.X - reported.X) + Square(body.Y - reported.Y) + Square(body.Z - reported.Z) <= Square(FurthestAside))
        {
            return true;
        }

        _simulation.Stray();
        return false;
    }

    // Whether the reports around a tick show the character standing on something the level's collision lacks: either the
    // client explicitly reports a ground object (a moving platform, elevator or spawned prop), or over two equal spans the
    // reported height changes alike, where a jump or a fall would have changed it by the fall acceleration.
    private bool StandsByReports(InputHistory input, uint frame)
    {
        if (!double.IsFinite(_tolerance))
        {
            return false;
        }

        if (!_movement.JumpPressed && input.Ground(frame + 1) is { } ground && (ground.PoseTime > 0 || (ground.Object != 0 && !_air.Unsettled)))
        {
            return true;
        }

        const uint Span = 3;
        const double Fallen = AirMovementParameters.FallAcceleration * Span * Span * PawnBlackboard.TickSeconds * PawnBlackboard.TickSeconds;
        return !_air.Unsettled && frame + 1 >= 2 * Span
            && !Enumerable.Range(1, 2 * (int)Span).Any(ticks => State(frame - (uint)ticks) is { DescenderWorks: true })
            && input.Position(frame + 1) is { } last && input.Position(frame + 1 - Span) is { } middle && input.Position(frame + 1 - (2 * Span)) is { } first
            && Math.Abs(last.Z - middle.Z - (middle.Z - first.Z)) < Fallen / 2;
    }

    private static double Square(double value) => value * value;

    // The vertical speed a re-seed takes from a reported step: no faster change from the speed the character had before the
    // tick than one tick can make (the fall acceleration down, a jump's take-off up), with a tick of the fall acceleration
    // to spare for a client a tick ahead; the body catches up with a client further ahead over the next re-seeds. A step
    // further from the character's speed than a pawn's velocity can range is no motion but a jump in place (a teleport):
    // the speed stays the character's own.
    private static double ReportedVertical(CharacterState before, double reported)
    {
        double speed = before.Velocity.Z;
        const double Change = AirMovementParameters.FallAcceleration * PawnBlackboard.TickSeconds;
        return Math.Abs(reported - speed) > PawnBlackboard.VelocityRange
            ? speed
            : Math.Clamp(reported, speed - (2 * Change), Math.Max(speed, AirMovementParameters.JumpSpeed) + Change);
    }

    // Counts a tick after which the body continued from the reported position.
    private bool Count(uint frame, BodyState body, Vector3D? before, Vector3D reported)
    {
        double speed = Math.Sqrt(Square(body.Velocity.X) + Square(body.Velocity.Y));
        double? reportedSpeed = before is { } from ? Math.Sqrt(Square(reported.X - from.X) + Square(reported.Y - from.Y)) / PawnBlackboard.TickSeconds : null;
        PositionReseed reseed = new(frame, LastError, body.Airborne, _movement, _yaw, speed, reportedSpeed, body.Ground.Supported ? body.Ground.Normal : default);
        ReseedCounts = ReseedCounts.Add(reseed.Kind, 1);
        LastReseed = reseed;
        WorstReseed = Math.Max(WorstReseed, reseed.Distance);
        return true;
    }

    // Takes back what the ticks from a frame on counted, before they run again.
    private void ForgetReseeds(uint from)
    {
        foreach ((uint frame, Tick tick) in _ticks)
        {
            if (frame >= from && tick is { Reseeded: true, LastReseed: { } reseed })
            {
                ReseedCounts = ReseedCounts.Add(reseed.Kind, -1);
            }
        }
    }

    // A simulated tick: the simulation after it, the input and motion the next tick continues from, the weapon state
    // it ran with, whether its own input was guessed, whether its body continued from the reported position, which
    // input frames it read had not arrived, and the re-seed records as they stood after it.
    private readonly record struct Tick(CharacterSimulation Simulation, MovementInput Movement, CharacterInput Claims, AirMotion Air,
        double Yaw, bool Armed, bool Guessed, bool Reseeded, Inputs Missing)
    {
        public HeldItemInput? HeldItem { get; init; }

        // How many ticks in a row up to it the character was electrified on.
        public int ElectrifiedTicks { get; init; }

        public PositionReseed? LastReseed { get; init; }

        public double WorstReseed { get; init; }
    }

    // A push on a tick, and the first tick from which the client's reports count again.
    private readonly record struct PushedTick(Push Push, uint BelievedFrom);

    // A climb the client asked for: the ladder, whether from its top, and whether already on its line.
    private readonly record struct LadderStart(int Ladder, bool TopEntry, bool Attached);
}
