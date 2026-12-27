using Ares.Raid.World.Inventory;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.World.Movement;

/// <summary>A button press the client asked for in an input frame.</summary>
/// <param name="Frame">Input frame.</param>
/// <param name="Target">The pressed object (a button id), or zero when the request names none.</param>
/// <param name="Request">The request.</param>
public readonly record struct InteractionRequest(uint Frame, ulong Target, int Request);

/// <summary>An inventory request associated with the input frame that performed it.</summary>
/// <param name="Frame">Input frame.</param>
/// <param name="Command">The requested operation.</param>
public readonly record struct InventoryRequest(uint Frame, InventoryCommand Command);

/// <summary>
/// A connection's client input history. Each payload carries the newest frames coded against a frame the
/// server acknowledged; a malformed payload, or one coded against an unknown frame, changes nothing.
/// </summary>
public sealed class InputHistory
{
    /// <summary>
    /// Frames the client skipped that are still simulated, with its last input held. A client's frames follow the clock:
    /// after a stall or a lost connection it goes on with the frame of the present, so what lies further back is skipped
    /// (<see cref="PlayerMovement.SkipTo"/>) rather than refused, and no packet makes the raid simulate more than this.
    /// </summary>
    public const uint MostSkippedFrames = 150;

    private const uint KeptFrames = 64;

    // How long (frames) the movement keys a press found down may stay down before they count as movement. In recorded runs the
    // client let go of them 1 to 4 frames after a press.
    private const uint KeysDownFrames = 15;

    private static readonly IReadOnlyList<PendulumField> s_claimFields =
        PendulumRegistry.Descriptors[PendulumInput.SlotDescriptors[PendulumInput.InteractionSlot]].Fields;

    private static readonly IReadOnlyList<PendulumField> s_positionFields =
        PendulumRegistry.Descriptors[PendulumInput.SlotDescriptors[PendulumInput.PositionSlot]].Fields;

    private static readonly PendulumScalarField s_positionX = (PendulumScalarField)s_positionFields[PendulumInput.PositionXField];
    private static readonly PendulumScalarField s_positionY = (PendulumScalarField)s_positionFields[PendulumInput.PositionYField];
    private static readonly PendulumScalarField s_positionZ = (PendulumScalarField)s_positionFields[PendulumInput.PositionZField];

    private static readonly PendulumQuaternionField s_cameraRotationField = (PendulumQuaternionField)s_positionFields[PendulumInput.CameraRotationField];

    private static readonly PendulumQuaternionField s_rotationField = (PendulumQuaternionField)
        PendulumRegistry.Descriptors[PendulumInput.SlotDescriptors[PendulumInput.ControlRotationSlot]].Fields[PendulumInput.ControlRotationField];

    private static readonly PendulumQuaternionField s_actionRotationField = (PendulumQuaternionField)
        PendulumRegistry.Descriptors[PendulumInput.SlotDescriptors[PendulumInput.ControlRotationSlot]].Fields[PendulumInput.ActionRotationField];

    private static readonly PendulumField s_movementObjectField =
        PendulumRegistry.Descriptors[PendulumInput.SlotDescriptors[PendulumInput.MovementSlot]].Fields[PendulumInput.MovementObjectField];

    private Dictionary<uint, Dictionary<int, PendulumSlot>> _frames = new() { [0] = [] };

    /// <summary>The object the client focuses in its latest frame (its prompt shows), or 0.</summary>
    public ulong Focus { get; private set; }

    /// <summary>New weapon input frames from the last successfully decoded payload.</summary>
    public IReadOnlyList<WeaponInput> Weapons { get; private set; } = [];

    /// <summary>Latest frame received.</summary>
    private uint Latest { get; set; }

    /// <summary>A copy for speculative packet processing (frames are not changed after they are stored).</summary>
    /// <returns>The copy.</returns>
    public InputHistory Copy() => new() { _frames = new Dictionary<uint, Dictionary<int, PendulumSlot>>(_frames), Latest = Latest, Focus = Focus, Weapons = Weapons };

    /// <summary>Frames kept.</summary>
    public int Count => _frames.Count;

    /// <summary>Whether a frame has arrived and is still kept; frame 0, the defaults a first payload is coded against, always is.</summary>
    /// <param name="frame">Input frame.</param>
    /// <returns>True when the frame is known.</returns>
    public bool Received(uint frame) => _frames.ContainsKey(frame);

    /// <summary>The character position the client predicted for a frame it sent.</summary>
    /// <param name="frame">Input frame.</param>
    /// <returns>The world position, or null when the frame is unknown or carries no position yet.</returns>
    public Vector3D? Position(uint frame)
    {
        if (PositionInput(frame) is not { } slot)
        {
            return null;
        }

        ulong x = PendulumCodec.Integer(s_positionX, slot.Value);
        ulong y = PendulumCodec.Integer(s_positionY, slot.Value);
        ulong z = PendulumCodec.Integer(s_positionZ, slot.Value);
        if (x == s_positionX.Default && y == s_positionY.Default && z == s_positionZ.Default)
        {
            return null;
        }

        return new Vector3D(WorldCoordinate(x, s_positionX), WorldCoordinate(y, s_positionY), WorldCoordinate(z, s_positionZ));
    }

    /// <summary>What a frame the client sent says of the object under its character.</summary>
    /// <param name="frame">Input frame.</param>
    /// <returns>What it says, or null when the frame is unknown or says nothing of an object.</returns>
    public ReportedGround? Ground(uint frame)
    {
        if (PositionInput(frame) is not { } position)
        {
            return null;
        }

        PendulumScalarField time = (PendulumScalarField)s_positionFields[PendulumInput.PlatformTimeField];
        PendulumScalarField yaw = (PendulumScalarField)s_positionFields[PendulumInput.PlatformYawField];
        ReportedGround ground = new(PendulumCodec.Kept(time, position.Value) * PendulumInput.PlatformTimeRange / (time.Maximum - 1.0),
            (PendulumCodec.Kept(yaw, position.Value) - (double)yaw.Default) * 360 / yaw.Maximum,
            RotationInput(frame) is { } movement ? PendulumCodec.Integer(s_movementObjectField, movement.Value) : 0);
        return ground == default ? null : ground;
    }

    // The lowest and highest representable integers map to the two world-range endpoints. A client's delta can lead past
    // them, where no character is and which no frame can carry to the other players.
    private static double WorldCoordinate(ulong value, PendulumScalarField field) =>
        Math.Min(value, field.Maximum - 1) * (2 * PawnBlackboard.PositionRange / (field.Maximum - 1.0)) - PawnBlackboard.PositionRange;

    /// <summary>
    /// Where the client's camera was for a frame it sent, relative to the character's feet in the control heading's
    /// frame: X forward, Y to the right, Z up.
    /// </summary>
    /// <param name="frame">Input frame.</param>
    /// <returns>The camera offset, or null when the frame is unknown.</returns>
    public Vector3D? CameraOffset(uint frame) => PositionInput(frame) is { } slot ? Offset(slot, PendulumInput.CameraPositionXField, PendulumInput.CameraPositionRange) : null;

    /// <summary>What the client looked at through its camera in a frame it sent.</summary>
    /// <param name="frame">Input frame.</param>
    /// <returns>The view, or null when the frame is unknown or carries no position yet.</returns>
    public CameraView? View(uint frame) =>
        CameraOffset(frame) is { } camera && Position(frame) is { } feet && Yaw(frame) is { } yaw && Pitch(frame) is { } pitch
            ? new CameraView(WeaponAim.CameraPlace(feet, camera, yaw), new Rotator(double.RadiansToDegrees(pitch), double.RadiansToDegrees(yaw), 0))
            : null;

    /// <summary>What a photo taken in a frame the client sent looks at, which need not be where the player aims: a selfie looks at them.</summary>
    /// <param name="frame">Input frame.</param>
    /// <returns>The view, or null when the frame is unknown or carries no position yet.</returns>
    public CameraView? PhotoView(uint frame) =>
        View(frame) is not { } view || PositionInput(frame) is not { } slot ? null
        : PendulumCodec.Quaternion(s_cameraRotationField, slot.Value) is { NamesThreeComponents: true } rotation
            ? view with
            {
                Aim = new Rotator(double.RadiansToDegrees(PendulumRotations.Pitch(rotation, s_cameraRotationField)),
                    double.RadiansToDegrees(PendulumRotations.Yaw(rotation, s_cameraRotationField)), double.RadiansToDegrees(PendulumRotations.Roll(rotation, s_cameraRotationField))),
            }
            : view;

    /// <summary>Where the item in hand shoots from and what it points at in a frame the client sent.</summary>
    /// <param name="frame">Input frame.</param>
    /// <returns>The aim, or null when the frame is unknown or carries no position yet.</returns>
    public WeaponAim? Aim(uint frame)
    {
        if (PositionInput(frame) is not { } slot || Position(frame) is not { } feet || Yaw(frame) is not { } yaw || Pitch(frame) is not { } pitch)
        {
            return null;
        }

        double distance = PendulumCodec.Kept(s_positionFields[AimProtocol.TargetDistanceField], slot.Value) * AimProtocol.MostTargetDistance
            / (((PendulumScalarField)s_positionFields[AimProtocol.TargetDistanceField]).Maximum - 1.0);
        return WeaponAim.Of(feet, Offset(slot, AimProtocol.BarrelXField, AimProtocol.BarrelRange),
            Offset(slot, PendulumInput.CameraPositionXField, PendulumInput.CameraPositionRange), yaw, pitch, distance,
            (Sway(AimProtocol.SwayYawField), Sway(AimProtocol.SwayPitchField)));

        double Sway(int field)
        {
            double steps = (long)PendulumCodec.Integer(s_positionFields[field], slot.Value) - ((PendulumScalarField)s_positionFields[field]).Default;
            return double.DegreesToRadians(AimProtocol.MostSwayDegrees * steps / sbyte.MaxValue);
        }
    }

    /// <summary>Which way a bash with the gun in hand goes in a frame the client sent (<c>GetBashAimDirection</c>).</summary>
    /// <param name="frame">Input frame.</param>
    /// <param name="originHeight">Height above the character's feet where the bash starts, in centimetres.</param>
    /// <returns>A unit vector, or null when the frame is unknown.</returns>
    public Vector3D? BashAim(uint frame, double originHeight) =>
        CameraOffset(frame) is { } camera && Yaw(frame) is { } yaw && Pitch(frame) is { } pitch ? WeaponAim.Bash(camera, originHeight, yaw, pitch) : null;

    // A client's rotation that names a component twice is none.
    private PendulumQuaternion? ControlRotation(uint frame) =>
        RotationInput(frame) is { } slot && PendulumCodec.Quaternion(s_rotationField, slot.Value) is { NamesThreeComponents: true } rotation ? rotation : null;

    private PendulumSlot? RotationInput(uint frame) =>
        _frames.TryGetValue(frame, out Dictionary<int, PendulumSlot>? slots)
        && slots.TryGetValue(PendulumInput.ControlRotationSlot, out PendulumSlot? slot)
        && slot.DescriptorId == PendulumInput.SlotDescriptors[PendulumInput.ControlRotationSlot]
            ? slot
            : null;

    private PendulumSlot? PositionInput(uint frame) =>
        _frames.TryGetValue(frame, out Dictionary<int, PendulumSlot>? slots)
        && slots.TryGetValue(PendulumInput.PositionSlot, out PendulumSlot? slot)
        && slot.DescriptorId == PendulumInput.SlotDescriptors[PendulumInput.PositionSlot]
            ? slot
            : null;

    // A location relative to the character's feet in three fields: the lowest and highest representable integers map to
    // the two ends of the range.
    private static Vector3D Offset(PendulumSlot slot, int firstField, double range)
    {
        return new Vector3D(Axis(firstField), Axis(firstField + 1), Axis(firstField + 2));

        double Axis(int index)
        {
            PendulumScalarField field = (PendulumScalarField)s_positionFields[index];
            return (PendulumCodec.Kept(field, slot.Value) * (2 * range / (field.Maximum - 1.0))) - range;
        }
    }

    /// <summary>The heading of the client's control rotation in a frame it sent (the character faces it).</summary>
    /// <param name="frame">Input frame.</param>
    /// <returns>The heading in radians, or null when the frame is unknown or carries no rotation.</returns>
    public double? Yaw(uint frame) => ControlRotation(frame) is { } rotation ? PendulumRotations.Yaw(rotation, s_rotationField) : null;

    /// <summary>The coarse control rotation of a frame the client sent, which the character's action state takes over.</summary>
    /// <param name="frame">Input frame.</param>
    /// <returns>The stored rotation, or null when the frame is unknown or its rotation cannot be sent on.</returns>
    public PendulumQuaternion? ActionRotation(uint frame) =>
        RotationInput(frame) is { } slot && PendulumCodec.Quaternion(s_actionRotationField, slot.Value) is { } rotation
        && PendulumCodec.CanSend(s_actionRotationField, rotation)
            ? rotation
            : null;

    /// <summary>The pitch of the client's control rotation in a frame it sent: where it aims, positive up.</summary>
    /// <param name="frame">Input frame.</param>
    /// <returns>The pitch in radians, or null when the frame is unknown or carries no rotation.</returns>
    public double? Pitch(uint frame) => ControlRotation(frame) is { } rotation ? PendulumRotations.Pitch(rotation, s_rotationField) : null;

    /// <summary>
    /// Whether the client gave movement input after the press that started a use, in the frames still kept. The movement keys
    /// the player had down at the press only count once they stay down: the client lets go of them by itself when the use
    /// holds its character in place, a few frames after the press.
    /// </summary>
    /// <param name="press">Input frame of the press.</param>
    /// <returns>True when a later frame moves the character.</returns>
    public bool MovedSince(uint press) => _frames.Keys.Any(later => later > press && Moves(later) && !DownSince(press, later));

    /// <summary>The movement axes and buttons of a frame the client sent.</summary>
    /// <param name="frame">Input frame.</param>
    /// <returns>The movement input, or null when the frame is unknown.</returns>
    public MovementInput? Movement(uint frame) =>
        _frames.TryGetValue(frame, out Dictionary<int, PendulumSlot>? slots)
        && slots.TryGetValue(PendulumInput.MovementSlot, out PendulumSlot? slot)
        && slot.DescriptorId == PendulumInput.SlotDescriptors[PendulumInput.MovementSlot]
            ? MovementInput.Read(frame, slot)
            : null;

    /// <summary>The character button claims of a frame the client sent.</summary>
    /// <param name="frame">Input frame.</param>
    /// <returns>The claims, or null when the frame is unknown.</returns>
    public CharacterInput? Claims(uint frame) =>
        _frames.TryGetValue(frame, out Dictionary<int, PendulumSlot>? slots)
        && slots.TryGetValue(PendulumInput.CharacterClaimsSlot, out PendulumSlot? slot)
        && slot.DescriptorId == PendulumInput.SlotDescriptors[PendulumInput.CharacterClaimsSlot]
            ? CharacterInput.Read(frame, slot)
            : null;

    /// <summary>The weapon controls of a frame the client sent.</summary>
    /// <param name="frame">Input frame.</param>
    /// <returns>The weapon input, or null when the frame is unknown.</returns>
    public WeaponInput? Weapon(uint frame) =>
        _frames.TryGetValue(frame, out Dictionary<int, PendulumSlot>? slots)
        && slots.TryGetValue(WeaponProtocol.InputSlot, out PendulumSlot? slot)
        && slot.DescriptorId == WeaponProtocol.InputDescriptor
            ? WeaponInput.Read(frame, slot)
            : null;

    /// <summary>What the client says the shot of its energy shotgun hit, in a frame it sent.</summary>
    /// <param name="frame">Input frame.</param>
    /// <returns>The hits, or null when the frame is unknown or says nothing of a shot.</returns>
    public PelletHits? Pellets(uint frame) =>
        _frames.TryGetValue(frame, out Dictionary<int, PendulumSlot>? slots)
        && slots.Values.FirstOrDefault(slot => slot.DescriptorId == PelletHits.InputDescriptor) is { } hits
            ? PelletHits.Read(hits)
            : null;

    /// <summary>Reads a payload.</summary>
    /// <param name="payload">The payload.</param>
    /// <param name="needed">Whether input not read yet is coded against a frame, which then stays known however old it is.</param>
    /// <returns>Its latest frame (null when it carries none), new interaction requests and new inventory requests.</returns>
    public (uint? Latest, IReadOnlyList<InteractionRequest> Requests, IReadOnlyList<InventoryRequest> Inventory) Read(byte[] payload, Func<uint, bool>? needed = null)
    {
        ArgumentNullException.ThrowIfNull(payload);
        BitReader reader = new(payload);
        if (PendulumInputHeader.Read(reader) is not { } header)
        {
            Weapons = [];
            return (null, [], []);
        }

        // No raid lasts until the last tick a character's frames can name.
        if (header.Baseline >= header.Latest || header.Latest > PawnBlackboardFrames.LastTick)
        {
            throw new InvalidPacketException("Invalid input frame range");
        }

        IReadOnlyDictionary<int, PendulumSlot> previous = _frames.TryGetValue(header.Baseline, out Dictionary<int, PendulumSlot>? baseline)
            ? baseline
            : throw new InvalidPacketException("Input coded against an unknown frame");
        Dictionary<uint, Dictionary<int, PendulumSlot>> updates = [];
        List<InteractionRequest> requests = [];
        List<InventoryRequest> inventory = [];
        List<WeaponInput> weapons = [];
        uint first = Math.Max(header.Baseline + 1, header.Latest >= PendulumFrames.FramesPerPacket - 1 ? header.Latest - (PendulumFrames.FramesPerPacket - 1) : 0);
        for (uint number = first; number <= header.Latest; number++)
        {
            Dictionary<int, PendulumSlot> frame = PendulumCodec.Input.ReadFrame(reader, previous);
            updates[number] = frame;
            previous = frame;
            if (number > Latest && frame.TryGetValue(WeaponProtocol.InputSlot, out PendulumSlot? weapon))
            {
                weapons.Add(WeaponInput.Read(number, weapon));
            }
            if (number > Latest && Request(number, frame) is { } request)
            {
                requests.Add(request);
            }

            if (number > Latest && frame.TryGetValue(InventoryInput.Slot, out PendulumSlot? input)
                && InventoryCommand.Read(input) is { } command)
            {
                inventory.Add(new InventoryRequest(number, command));
            }
        }

        // The payload is byte-aligned; only zero padding may follow.
        if (reader.Remaining > 7 || (reader.Remaining > 0 && reader.ReadBits((int)reader.Remaining) != 0))
        {
            throw new InvalidPacketException("Unexpected input trailing data");
        }

        if (header.Latest > Latest)
        {
            Focus = Claim(updates[header.Latest], PendulumInput.InteractionFocusField);
        }

        Latest = Math.Max(Latest, header.Latest);
        Weapons = weapons.AsReadOnly();
        foreach ((uint number, Dictionary<int, PendulumSlot> frame) in updates)
        {
            _frames[number] = frame;
        }

        _frames = _frames.Where(entry => entry.Key == 0 || entry.Key + KeptFrames >= Latest || needed?.Invoke(entry.Key) == true).ToDictionary();
        return (header.Latest, requests, inventory);
    }

    // Whether a frame has a movement key down.
    private bool Moves(uint frame) => Movement(frame) is { Forward: not 0 } or { Right: not 0 };

    // Whether a movement key is still down from a press shortly before.
    private bool DownSince(uint press, uint frame) =>
        frame - press <= KeysDownFrames && _frames.Keys.Where(between => between >= press && between < frame).All(Moves);

    private static InteractionRequest? Request(uint number, Dictionary<int, PendulumSlot> frame)
    {
        int request = (int)Claim(frame, PendulumInput.InteractionRequestField);
        ulong target = Claim(frame, PendulumInput.InteractionTargetField);
        return request != 0 ? new InteractionRequest(number, target, request) : null;
    }

    // A field of the frame's interaction claim (0 when the frame has none).
    private static ulong Claim(Dictionary<int, PendulumSlot> frame, int field) =>
        frame.TryGetValue(PendulumInput.InteractionSlot, out PendulumSlot? claim)
        && claim.DescriptorId == PendulumInput.SlotDescriptors[PendulumInput.InteractionSlot]
            ? PendulumCodec.Integer(s_claimFields[field], claim.Value)
            : 0;
}
