using Ares.Raid.World.Movement;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using static Ares.Raid.World.Inventory.SimulationUnits;

namespace Ares.Raid.World.Inventory;

/// <summary>
/// The camera in hand: every input frame moves it as the client moves its own, so its node says what the client expects.
/// What the client's controls do to it needs no frame, as with the aim of a gun. A camera keeps its settings while it is
/// put away, for as long as the raid lasts.
/// </summary>
public sealed partial class RaidWeapons
{
    private readonly Dictionary<Guid, HandCamera> _cameras = [];
    private readonly List<TakenPhoto> _photos = [];

    // The camera that runs, and whether it was up before the latest frame: the aim follows it one frame later.
    private ItemNode? _cameraNode;
    private bool _cameraWasUp;

    /// <summary>A camera's node in the character state: the camera after each of the latest input frames.</summary>
    private sealed class CameraNode(CameraItemDefinition item, HandCamera drawn)
    {
        private readonly Dictionary<uint, HandCamera> _byFrame = [];

        internal CameraItemDefinition Item { get; } = item;
        internal HandCamera Latest { get; private set; } = drawn;

        internal HandCamera At(uint frame) => _byFrame.GetValueOrDefault(frame, Latest);

        internal void Set(uint frame, HandCamera camera)
        {
            Latest = camera;
            _byFrame[frame] = camera;
            _byFrame.Remove(frame - 64);
        }
    }

    /// <summary>Photos taken in the raid.</summary>
    public int PhotosTaken { get; private set; }

    /// <summary>The photos taken since the last call, oldest first.</summary>
    /// <returns>The photos.</returns>
    public IReadOnlyList<TakenPhoto> TakePhotos()
    {
        if (_photos.Count == 0)
        {
            return [];
        }

        TakenPhoto[] taken = [.. _photos];
        _photos.Clear();
        return taken;
    }

    // Whether the camera in hand went down so recently that no other item can be taken yet.
    private bool CameraKeepsHands(uint frame) => State(frame).Current.Node is { Camera: { } camera } && camera.Latest.KeepsHands(camera.Item, frame);

    // The camera a new node of an item starts with; null for an item that is none.
    private CameraNode? DrawnCamera(Guid item, int asset) => _items.Traits.Of(asset).Camera is { } camera
        ? new CameraNode(camera, HandCamera.Drawn(camera, _cameras.TryGetValue(item, out HandCamera settings) ? settings : null))
        : null;

    /// <summary>Moves the camera in hand for one input frame, and puts down the one that left it.</summary>
    private void UpdateCamera(WeaponInput input, uint frame, HandState hand, MoodInput mood, double seconds)
    {
        if (_cameraNode is { Camera: { } before } && _cameraNode != hand.Current.Node)
        {
            before.Set(frame, before.Latest.PutAway(frame));
            _cameraNode = null;
        }

        _cameraWasUp = false;
        if (hand.Current.Node is not { Camera: { } held } node)
        {
            return;
        }

        _cameraNode = node;
        HandCamera camera = held.Latest;
        _cameraWasUp = camera.Up;
        if (ItemUpdates(frame, hand))
        {
            // Its times add up in the single precision the game's tick-to-time conversion uses, which decides the tick they end on.
            CameraTick tick = new(held.Item, input, (float)seconds)
            {
                Pressed = _buffer.Secondary,
                Works = NodeDurability(node) > 0,
                ItemUseBlocked = mood.ItemUseBlocked,
                AimBlocked = mood.AimBlocked,
                OnZipline = mood.OnZipline,
            };
            _buffer = _buffer with { Secondary = _buffer.Secondary && !HandCamera.TakesPress(tick) };
            HandCamera earlier = camera;
            camera = camera.Step(tick);
            _cameras[node.Item] = camera;
            if (camera.Photos > earlier.Photos)
            {
                // The shutter goes before the controls that turn the camera and move its lens.
                PhotosTaken++;
                _photos.Add(new TakenPhoto(frame, held.Item.HorizontalFieldOfView(earlier.FocalLength), earlier.Selfie));
            }
        }

        held.Set(frame, camera);
    }

    /// <summary>The held item with what a camera in hand does to its holder's movement: while it is up, they aim.</summary>
    private HeldItemInput WithCamera(HeldItemInput held, HandState hand) => hand.Current.Node is { Camera: { } camera }
        ? held with
        {
            Item = held.Item with { BlockSprintDuringPrimaryUse = camera.Item.BlockSprintDuringUse, WalkOnSecondaryUse = camera.Item.WalkOnSecondaryUse },
            EnablesZoom = true,
            ZoomAllowed = _cameraWasUp,
            ForcingZoom = _cameraWasUp,
            SecondaryBeingUsed = camera.Latest.SecondaryUse,
        }
        : held;

    /// <summary>The fields of a camera's node that other item nodes do not have, and those of its use.</summary>
    private static PendulumIntegerValue[] CameraValues(ItemNode node, uint frame)
    {
        if (node.Camera is null)
        {
            return [];
        }

        HandCamera camera = node.Camera.At(frame);
        ulong bits = Bit(CameraNodeFields.SecondaryUseBit, camera.SecondaryUse) | Bit(CameraNodeFields.SelfieBit, camera.Selfie) | Bit(CameraNodeFields.CameraUpBit, camera.Up)
            | Bit(CameraNodeFields.LoweringBit, camera.Lowering) | Bit(CameraNodeFields.ApertureChangedBit, camera.ApertureChanged)
            | Bit(CameraNodeFields.AutoFocusBit, camera.AutoFocus) | Bit(CameraNodeFields.FlashBit, camera.Flash) | Bit(CameraNodeFields.SelfiePendingBit, camera.SelfiePending);
        return
        [
            new PendulumIntegerValue(CameraNodeFields.SelfieAngleField, CameraNodeFields.Number(camera.SelfieAngle)),
            new PendulumIntegerValue(CameraNodeFields.ApertureHoldField, CameraNodeFields.Number(camera.ApertureHeld)),
            new PendulumIntegerValue(CameraNodeFields.CameraUpTimeField, CameraNodeFields.Number(camera.SecondsUp)),
            new PendulumIntegerValue(CameraNodeFields.SelfieExitField, CameraNodeFields.Number(camera.SelfieExit)),
            new PendulumIntegerValue(CameraNodeFields.FocalLengthField, (ulong)Math.Round(camera.FocalLength * CameraNodeFields.FocalLengthSteps)),
            new PendulumIntegerValue(CameraNodeFields.FocusDistanceField, (ulong)Math.Round(camera.FocusDistance * CameraNodeFields.FocusDistanceSteps)),
            new PendulumIntegerValue(CameraNodeFields.PhotoCountField, Signed(camera.Photos)),
            new PendulumIntegerValue(CameraNodeFields.FlashCountField, Signed(camera.Flashes)),
            new PendulumIntegerValue(CameraNodeFields.FlashPressTimeField, Pressed(camera.FlashPressed)),
            new PendulumIntegerValue(CameraNodeFields.NextLensPressTimeField, Pressed(camera.NextLensPressed)),
            new PendulumIntegerValue(CameraNodeFields.BitsField, bits),
            new PendulumIntegerValue(CameraNodeFields.ApertureField, (ulong)camera.Aperture),
            new PendulumIntegerValue(CameraNodeFields.FilterField, (ulong)camera.Filter),
            new PendulumIntegerValue(CameraNodeFields.LensControlField, (ulong)camera.Lens),
            .. camera.Used ? [new PendulumIntegerValue(CameraNodeFields.LastUseStateField, (ulong)LastItemUseState.SecondaryUse)] : Array.Empty<PendulumIntegerValue>(),
            .. camera.UseEnded is { } ended
                ?
                [
                    new PendulumIntegerValue(CameraNodeFields.LastUseTimeField, PawnSlideState.TimeBias + (ulong)SnapHookUse.Time(ended)),
                    new PendulumIntegerValue(CameraNodeFields.LastEndUseReasonField, (ulong)camera.EndReason),
                ]
                : Array.Empty<PendulumIntegerValue>(),
        ];

        static ulong Bit(int bit, bool set) => set ? 1UL << bit : 0;

        // A press counts from the end of its frame.
        static ulong Pressed(uint? at) => at is { } frame ? PawnSlideState.TimeBias + (ulong)SnapHookUse.Time(frame + 1) : Signed(-1);
    }
}
