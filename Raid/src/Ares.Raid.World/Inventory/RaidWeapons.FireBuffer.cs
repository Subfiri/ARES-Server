using Ares.Raid.World.Movement;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using static Ares.Raid.World.Inventory.SimulationUnits;

namespace Ares.Raid.World.Inventory;

/// <summary>
/// The inventory state's primary fire buffer (<c>bBufferedPrimaryFire</c>, <c>BufferedFireStartTick</c>). A press of the
/// primary control buffers it, and every frame the control stays held keeps it with that frame as its start; released,
/// it lasts until <see cref="InventoryStateFields.MaxFireBufferTime"/> after its start. Every held item buffers its
/// presses. The item in hand takes the buffer when its primary use starts: a quick-use or hand item on a frame after the
/// hand settled (the draw's last frame does not run the item) with the use allowed and possible, the firearm when it is
/// idle and ready with its fire allowed. A buffered press is how a press made during a draw, a reload or a bolt cycle
/// starts the use once that is over. One made between two shots is lost, unless the next shot is due right after it.
/// </summary>
public sealed partial class RaidWeapons
{
    private readonly Dictionary<uint, FireBuffer> _bufferByFrame = [];
    private FireBuffer _buffer;

    /// <summary>The fire buffer after a frame's item update.</summary>
    /// <param name="Buffered">Whether a press waits for the item in hand.</param>
    /// <param name="Start">The latest frame that buffered the control, or null before any.</param>
    /// <param name="Secondary">Whether a press of the secondary control is held; a camera or a throwable takes it but no gun does, and its release ends it.</param>
    /// <param name="SecondaryStart">The latest frame that held such a press, or null before any.</param>
    private readonly record struct FireBuffer(bool Buffered, uint? Start, bool Secondary = false, uint? SecondaryStart = null);

    /// <summary>Buffers a press, keeps a held one, or lets a released one run out (the inventory state's update, before the item's).</summary>
    private void BufferFire(WeaponInput input, uint frame)
    {
        if (input.FirePressed || (_buffer.Buffered && input.FireDown))
        {
            _buffer = _buffer with { Buffered = true, Start = frame };
        }
        else if (_buffer is { Buffered: true, Start: { } start } && (ulong)(frame - start) * PawnBlackboard.TimePerTick > InventoryStateFields.MaxFireBufferTime)
        {
            _buffer = _buffer with { Buffered = false };
        }

        // Only the secondary presses of guns, cameras, throwables and items with a secondary use are kept, and those made while the
        // hand switches, when no item takes them: what the other items do with theirs is not simulated.
        HandState hand = State(frame);
        bool aimHeld = input.AnySecondaryDown && (input.AnySecondaryPressed || _buffer.Secondary)
            && (hand.Phase != WeaponProtocol.EquipPhaseIdle || hand.Current.Node is { Camera: not null }
                || UseInHand(hand) is { Throwable: not null } or { HasSecondary: true }
                || Active(Equipped(), _selected) is not null);
        _buffer = _buffer with { Secondary = aimHeld, SecondaryStart = aimHeld ? frame : _buffer.SecondaryStart };
    }

    /// <summary>The item in hand starts its primary use from the buffered press.</summary>
    private void TakeBufferedFire() => _buffer = _buffer with { Buffered = false };

    /// <summary>
    /// Whether the item in hand runs its update this frame: the hand is settled, and was already on the frame before (the
    /// frame a draw ends on still counts its time down).
    /// </summary>
    private bool ItemUpdates(uint frame, HandState hand) => hand.Phase == WeaponProtocol.EquipPhaseIdle && State(frame - 1).Left == 0;

    /// <summary>
    /// A buffered press empty hands or a quick-use item other than a healing item or a mine take: such items start their primary use
    /// whenever it is allowed (their own rules are the client's). The Raider Tool attacks on the press itself and never
    /// takes the buffer, which runs out, and a camera has no primary use.
    /// </summary>
    private void TakeBufferedFireForHandItem(WeaponInput input, uint frame, HandState hand)
    {
        bool plainItem = hand.Current.Node is { } node ? UseOf(node) is null && node.Camera is null
            : !ToolInHand(hand) && Active(Equipped(), hand.Current.Item) is null;
        if (!_buffer.Buffered || !plainItem || !ItemUpdates(frame, hand) || input is not { AllowPrimary: true, FireBlocked: false })
        {
            return;
        }

        StartGrapplingHookUse(frame, hand);
        TakeBufferedFire();
    }

    /// <summary>
    /// Whether the firearm in hand, whose timer has run out, takes a press: this frame's, or one buffered during its
    /// draw, its reload or its bolt cycle. It takes one while idle, not broken and allowed to fire.
    /// </summary>
    private bool TakeBufferedFireForGun(HeldFirearm gun, WeaponInput input, uint frame, HandState hand)
    {
        if (!_buffer.Buffered || gun.State != WeaponProtocol.IdleState || Loaded(gun).Durability <= 0 || !ItemUpdates(frame, hand)
            || input is not { AllowPrimary: true, FireBlocked: false })
        {
            return false;
        }

        TakeBufferedFire();
        return true;
    }

    /// <summary>
    /// Drops the buffered press while the time between two shots runs, up to <paramref name="wait"/> seconds before its
    /// end: such a press fires nothing, however long it is held.
    /// </summary>
    private void DropEarlyPress(HeldFirearm gun, uint frame, double wait)
    {
        if (gun.State == WeaponProtocol.FiringState && gun.Remaining(frame) > Units(wait))
        {
            TakeBufferedFire();
        }
    }

    /// <summary>
    /// Keeps the buffer of a frame for its inventory state. A press that starts or stops waiting gets a frame. One that stays
    /// held does not, nor does a held aim: their times move on every tick, which the client counts itself.
    /// </summary>
    private void RecordFireBuffer(uint frame, FireBuffer before)
    {
        _bufferByFrame[frame] = _buffer;
        _bufferByFrame.Remove(frame - 64);
        bool waits = _buffer.Buffered && before.Buffered;
        if (_buffer.Buffered != before.Buffered || (!waits && _buffer.Start != before.Start))
        {
            Version++;
        }
    }

    /// <summary>
    /// The inventory state's buffer fields at a frame: its flag in the flags field (whose other flags keep
    /// <paramref name="flags"/>) and its start, the end time of the frame that last buffered the control (the default
    /// before any).
    /// </summary>
    private List<PendulumIntegerValue> FireBufferValues(uint frame, ulong flags)
    {
        FireBuffer buffer = _bufferByFrame.GetValueOrDefault(frame, _buffer);
        List<PendulumIntegerValue> values =
        [
            new(InventoryStateFields.FlagsField, (flags & ~(InventoryStateFields.BufferedPrimaryFireFlag | InventoryStateFields.BufferedSecondaryFireFlag))
                | (buffer.Buffered ? InventoryStateFields.BufferedPrimaryFireFlag : 0) | (buffer.Secondary ? InventoryStateFields.BufferedSecondaryFireFlag : 0)),
        ];
        Add(InventoryStateFields.BufferedFireStartTickField, buffer.Start);
        Add(InventoryStateFields.BufferedSecondaryFireStartTickField, buffer.SecondaryStart);
        return values;

        void Add(int field, uint? start)
        {
            if (start is { } latest)
            {
                values.Add(new PendulumIntegerValue(field, PawnSlideState.TimeBias + (ulong)SnapHookUse.Time(latest + 1)));
            }
        }
    }
}
