using Ares.Raid.World.Inventory;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.Tests.World;

/// <summary>What the controls do to a camera in hand, frame by frame.</summary>
public sealed class HandCameraTests
{
    private const ulong Allowed = 1UL << FirearmProtocol.AllowSecondaryBit;
    private const ulong AimDown = 1UL << WeaponProtocol.SecondaryDownBit;
    private const ulong AimBefore = 1UL << WeaponProtocol.SecondaryOldBit;
    private const ulong Shutter = 1UL << (CameraInput.ShutterOldBit + 1);
    private const ulong Selfie = 1UL << CameraInput.SelfieDownBit;
    private const ulong Gamepad = 1UL << CameraInput.GamepadBit;
    private const ulong LensIn = 1UL << CameraInput.LensInDownBit;
    private const ulong NextLens = 1UL << (CameraInput.NextLensOldBit + 1);
    private const ulong NextLensBefore = 1UL << CameraInput.NextLensOldBit;
    private const ulong PreviousLens = 1UL << (CameraInput.PreviousLensOldBit + 1);
    private const ulong AutoFocus = 1UL << (CameraInput.AutoFocusOldBit + 1);
    private const ulong Flash = 1UL << (CameraInput.FlashOldBit + 1);
    private const ulong FlashBefore = 1UL << CameraInput.FlashOldBit;
    private const ulong Menu = 1UL << CameraInput.MenuOpenedBit;

    private static readonly CameraItemDefinition s_basic = new("DA_Basic", "BP_Basic_C", new CameraLensRange(24, 200, 1.22, 24), 40, 36, new CameraLensRange(30, 10000, 3.35, 32),
        [0.7, 1.4, 8, 16], 8, 0.4, ManualFocus: false, ApertureControl: false, 2, BlockSprintDuringUse: false, WalkOnSecondaryUse: false, 1);

    private static readonly CameraItemDefinition s_advanced = s_basic with { DefaultAperture = 1.5, ManualFocus = true, ApertureControl = true };

    [Fact]
    public void A_press_raises_it_and_the_release_of_the_next_one_lowers_it()
    {
        Hand hand = new(s_basic);
        Assert.False(hand.Camera.Up);
        hand.Aim();
        Assert.Equal((true, true, 0.0), (hand.Camera.Up, hand.Camera.SecondaryUse, hand.Camera.SecondsUp));
        hand.Release();
        hand.Run(10);
        Assert.True(hand.Camera is { Up: true, SecondaryUse: true, Lowering: false });
        Assert.Equal(11 * PawnBlackboard.TickSeconds, hand.Camera.SecondsUp, 1e-6);

        hand.Aim();
        Assert.True(hand.Camera is { Up: true, Lowering: true });
        hand.Release();
        Assert.True(hand.Camera is { Up: false, Lowering: false, SecondaryUse: true });

        // The use ends a frame later, and for a second no other item can be taken.
        Assert.False(hand.Camera.KeepsHands(s_basic, hand.Frame));
        hand.Run(1);
        uint ended = hand.Frame;
        Assert.Equal((false, ended, ItemEndUseReason.Finished), (hand.Camera.SecondaryUse, hand.Camera.UseEnded, hand.Camera.EndReason));
        Assert.True(hand.Camera.KeepsHands(s_basic, ended + 30));
        Assert.False(hand.Camera.KeepsHands(s_basic, ended + 31));
    }

    [Fact]
    public void A_press_held_since_before_it_could_be_used_raises_it()
    {
        Hand hand = new(s_basic);
        hand.Step(Allowed | AimDown | AimBefore, pressed: true);
        Assert.True(hand.Camera.Up);
    }

    [Fact]
    public void Nothing_raises_it_while_items_cannot_be_used_and_a_block_or_a_menu_lowers_it()
    {
        Hand hand = new(s_basic) { ItemUseBlocked = true };
        hand.Aim();
        Assert.False(hand.Camera.Up);

        hand = new Hand(s_basic, up: true) { ItemUseBlocked = true };
        hand.Run(1);
        Assert.Equal((false, false, ItemEndUseReason.Cancelled), (hand.Camera.Up, hand.Camera.SecondaryUse, hand.Camera.EndReason));

        hand = new Hand(s_basic, up: true) { AimBlocked = true };
        hand.Run(1);
        Assert.False(hand.Camera.Up);

        hand = new Hand(s_basic, up: true);
        hand.Step(Allowed | Menu | Shutter);
        Assert.Equal((false, 0), (hand.Camera.Up, hand.Camera.Photos));

        hand = new Hand(s_basic, up: true);
        Assert.False(hand.Camera.PutAway(hand.Frame).Up);
    }

    [Fact]
    public void Each_press_of_the_shutter_is_a_photo_while_it_is_up()
    {
        Hand hand = new(s_basic, up: true);
        hand.Step(Allowed | Shutter);
        hand.Step(Allowed | Shutter | (Shutter >> 1));
        hand.Run(1);
        hand.Step(Allowed | Shutter);
        Assert.Equal((2, 0), (hand.Camera.Photos, hand.Camera.Flashes));

        // Down, it takes none and stays down.
        hand = new Hand(s_basic);
        hand.Step(Allowed | Shutter);
        Assert.Equal((false, 0), (hand.Camera.Up, hand.Camera.Photos));

        // The frame that lowers it takes none.
        hand = new Hand(s_basic, up: true);
        hand.Aim();
        hand.Step(Allowed | AimBefore | Shutter);
        Assert.Equal((false, 0), (hand.Camera.Up, hand.Camera.Photos));

        hand = new Hand(s_basic) { ItemUseBlocked = true };
        hand.Step(Allowed | Shutter);
        Assert.Equal((false, 0), (hand.Camera.Up, hand.Camera.Photos));
    }

    [Fact]
    public void It_turns_around_once_it_is_all_the_way_up_and_takes_a_moment_to_turn_back()
    {
        Hand hand = new(s_basic, up: true);
        hand.Step(Allowed | Selfie);
        Assert.True(hand.Camera is { Selfie: false, SelfiePending: true });
        while (hand.Camera.SecondsUp < 1.5 - 1e-9)
        {
            Assert.False(hand.Camera.Selfie);
            hand.Run(1);
        }

        hand.Run(1);
        Assert.True(hand.Camera is { Selfie: true, SelfiePending: false });
        hand.Step(Allowed | Selfie);
        Assert.True(hand.Camera.Selfie);
        hand.Run(10);
        Assert.True(hand.Camera.Selfie);
        hand.Run(1);
        Assert.False(hand.Camera.Selfie);

        hand = new Hand(s_basic, up: true) { OnZipline = true };
        hand.Run(60);
        hand.Step(Allowed | Selfie);
        Assert.False(hand.Camera.Selfie);
    }

    [Fact]
    public void The_controls_of_the_lens_go_through_what_the_camera_lets_the_player_set()
    {
        Hand basic = new(s_basic, up: true);
        basic.Step(Allowed | NextLens);
        basic.Step(Allowed | PreviousLens);
        basic.Step(Allowed | AutoFocus);
        Assert.Equal((CameraLensControl.FocalLength, true), (basic.Camera.Lens, basic.Camera.AutoFocus));

        Hand hand = new(s_advanced, up: true);
        hand.Step(Allowed | PreviousLens);
        Assert.Equal(CameraLensControl.Aperture, hand.Camera.Lens);
        hand.Step(Allowed | PreviousLens);
        Assert.Equal(CameraLensControl.FocusDistance, hand.Camera.Lens);
        hand.Step(Allowed | AutoFocus);
        Assert.False(hand.Camera.AutoFocus);

        // A gamepad's control does it on release, and turns the automatic focus on and off when held.
        hand.Step(Allowed | Gamepad | NextLens);
        Assert.Equal(CameraLensControl.FocusDistance, hand.Camera.Lens);
        hand.Step(Allowed | Gamepad | NextLensBefore);
        Assert.Equal(CameraLensControl.Aperture, hand.Camera.Lens);
        hand.Step(Allowed | PreviousLens);
        hand.Step(Allowed | Gamepad | NextLens);
        hand.Run(7, Allowed | Gamepad | NextLens | NextLensBefore);
        Assert.False(hand.Camera.AutoFocus);
        hand.Run(1, Allowed | Gamepad | NextLens | NextLensBefore);
        Assert.True(hand.Camera.AutoFocus);
        hand.Step(Allowed | Gamepad | NextLensBefore);
        Assert.Equal(CameraLensControl.FocusDistance, hand.Camera.Lens);
    }

    [Fact]
    public void The_lens_zooms_by_gamepad_and_mouse_wheel_within_its_range()
    {
        Hand hand = new(s_basic, up: true);
        Assert.Equal(40, hand.Camera.FocalLength);
        hand.Step(Allowed | Gamepad | LensIn);
        Assert.Equal(CameraNodeFields.Kept(40 * Math.Pow(2, 1.22 / 30), CameraNodeFields.FocalLengthSteps), hand.Camera.FocalLength);
        hand.Run(200, Allowed | Gamepad | LensIn | (LensIn << 1));
        Assert.Equal(200, hand.Camera.FocalLength);

        // The whole scale is so many notches of the mouse wheel.
        hand.Step(Allowed, camera: static camera => camera with { SmoothScroll = -8 });
        hand.Step(Allowed, camera: static camera => camera with { SmoothScroll = -8 });
        hand.Step(Allowed, camera: static camera => camera with { SmoothScroll = -4 });
        Assert.InRange(hand.Camera.FocalLength, 34, 34.4);
        hand.Step(Allowed, camera: static camera => camera with { SmoothScroll = -8 });
        Assert.Equal(24, hand.Camera.FocalLength);
        Assert.Equal(73.74, s_basic.HorizontalFieldOfView(hand.Camera.FocalLength), 0.01);
    }

    [Fact]
    public void The_focus_follows_the_client_until_the_player_sets_it_and_the_aperture_moves_in_steps()
    {
        Hand hand = new(s_advanced, up: true);
        Assert.Equal((500.0, 1), (hand.Camera.FocusDistance, hand.Camera.Aperture));
        hand.Step(Allowed | NextLens, camera: static camera => camera with { AutoFocusDistance = 250.1 });
        Assert.Equal(250, hand.Camera.FocusDistance);
        hand.Step(Allowed | AutoFocus);
        hand.Step(Allowed, camera: static camera => camera with { AutoFocusDistance = 900 });
        Assert.Equal(250, hand.Camera.FocusDistance);
        hand.Run(200, Allowed | Gamepad | LensIn | (LensIn << 1));
        Assert.Equal(10001, hand.Camera.FocusDistance);

        hand.Step(Allowed | NextLens);
        hand.Step(Allowed, camera: static camera => camera with { Scroll = 1 });
        Assert.Equal((2, true), (hand.Camera.Aperture, hand.Camera.ApertureChanged));
        hand.Step(Allowed | Gamepad | LensIn);
        Assert.Equal(3, hand.Camera.Aperture);
        hand.Step(Allowed | Gamepad | LensIn);
        Assert.Equal((3, false), (hand.Camera.Aperture, hand.Camera.ApertureChanged));
    }

    [Fact]
    public void A_held_gamepad_control_moves_the_aperture_every_so_often()
    {
        Hand hand = new(s_advanced with { Apertures = [1, 2, 3, 4, 5, 6], DefaultAperture = 1 }, up: true);
        hand.Step(Allowed | PreviousLens);
        hand.Step(Allowed | Gamepad | LensIn);
        Assert.Equal(1, hand.Camera.Aperture);
        const ulong Held = Allowed | Gamepad | LensIn | (LensIn << 1);
        hand.Run(11, Held);
        Assert.Equal(1, hand.Camera.Aperture);
        hand.Run(1, Held);
        Assert.Equal(2, hand.Camera.Aperture);
        hand.Run(12, Held);
        Assert.Equal(3, hand.Camera.Aperture);
    }

    [Fact]
    public void The_controls_are_read_from_the_weapon_input()
    {
        IReadOnlyList<PendulumField> fields = PendulumRegistry.Descriptors[WeaponProtocol.InputDescriptor].Fields;
        WeaponInput still = Read();
        Assert.Equal((0.0, 0, 0.0), (still.Camera.SmoothScroll, still.Camera.Scroll, still.Camera.SelfieAngle));

        WeaponInput moved = Read(
            new PendulumIntegerValue(WeaponProtocol.InputFlagsField, Shutter),
            new PendulumIntegerValue(13, Most(13)),
            new PendulumIntegerValue(14, Most(14) / 2),
            new PendulumIntegerValue(15, 0),
            new PendulumIntegerValue(22, ((PendulumScalarField)fields[22]).Default - 2));
        Assert.True(moved.Camera.ShutterPressed);
        Assert.Equal((8.0, -2, -90.0), (moved.Camera.SmoothScroll, moved.Camera.Scroll, moved.Camera.SelfieAngle));
        Assert.Equal(50000, moved.Camera.AutoFocusDistance, 2.0);
        return;

        ulong Most(int field) => (ulong)((PendulumScalarField)fields[field]).Maximum - 1;

        static WeaponInput Read(params PendulumValue[] values) =>
            WeaponInput.Read(1, new PendulumSlot(WeaponProtocol.InputSlot, 0, 1, WeaponProtocol.InputDescriptor, PendulumCodec.Default.Value(WeaponProtocol.InputDescriptor, values)));
    }

    [Fact]
    public void The_flash_is_held_the_filters_are_pressed_and_both_stay_when_it_is_put_away()
    {
        Hand hand = new(s_basic, up: true);
        hand.Step(Allowed | Flash);
        hand.Step(Allowed | FlashBefore);
        Assert.Equal((1, false), (hand.Camera.Filter, hand.Camera.Flash));
        hand.Step(Allowed | Flash);
        hand.Run(8, Allowed | Flash | FlashBefore);
        hand.Step(Allowed | FlashBefore);
        Assert.Equal((1, true), (hand.Camera.Filter, hand.Camera.Flash));
        hand.Step(Allowed | Shutter);
        Assert.Equal((1, 1), (hand.Camera.Photos, hand.Camera.Flashes));

        HandCamera again = HandCamera.Drawn(s_basic, hand.Camera.PutAway(hand.Frame));
        Assert.True(again is { Up: false, Flash: true, Filter: 1, Photos: 0, UseEnded: null });
        hand.Step(Allowed | Flash);
        hand.Step(Allowed | FlashBefore);
        Assert.Equal(0, hand.Camera.Filter);
    }

    // A camera and the frame it is at.
    private sealed class Hand
    {
        private readonly CameraItemDefinition _item;

        public Hand(CameraItemDefinition item, bool up = false)
        {
            _item = item;
            Camera = HandCamera.Drawn(item, null);
            if (!up)
            {
                return;
            }

            Aim();
            Release();
        }

        public HandCamera Camera { get; private set; }
        public uint Frame { get; private set; } = 100;
        public bool ItemUseBlocked { get; init; }
        public bool AimBlocked { get; init; }
        public bool OnZipline { get; init; }

        public void Aim() => Step(Allowed | AimDown, pressed: true);

        public void Release() => Step(Allowed | AimBefore);

        public void Run(int frames, ulong flags = Allowed)
        {
            for (int frame = 0; frame < frames; frame++)
            {
                Step(flags);
            }
        }

        public void Step(ulong flags, bool pressed = false, Func<CameraInput, CameraInput>? camera = null)
        {
            CameraInput controls = new(flags);
            Camera = Camera.Step(new CameraTick(_item, new WeaponInput(++Frame, flags, 0, 0) { Camera = camera?.Invoke(controls) ?? controls }, (float)PawnBlackboard.TickSeconds)
            {
                Pressed = pressed,
                Works = true,
                ItemUseBlocked = ItemUseBlocked,
                AimBlocked = AimBlocked,
                OnZipline = OnZipline,
            });
        }
    }
}
