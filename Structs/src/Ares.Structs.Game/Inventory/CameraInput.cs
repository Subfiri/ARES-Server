using Ares.Structs.Game.Pendulum;

namespace Ares.Structs.Game.Inventory;

/// <summary>What a client's weapon input says about a camera in hand (<c>UPioneerWeaponInputState</c>).</summary>
/// <param name="Flags">The controls, as <see cref="WeaponInput.Flags"/> holds them.</param>
public readonly record struct CameraInput(ulong Flags)
{
    /// <summary>Bit set while the player uses a gamepad.</summary>
    public const int GamepadBit = 15;

    /// <summary>Bit set while the control that turns the camera around is held; the next one is that of the input before.</summary>
    public const int SelfieDownBit = 16;

    /// <summary>Bit set while a gamepad's control that moves the lens in is held; the next one is that of the input before.</summary>
    public const int LensInDownBit = 18;

    /// <summary>Bit set while a gamepad's control that moves the lens out is held; the next one is that of the input before.</summary>
    public const int LensOutDownBit = 20;

    /// <summary>Bit set when the control of the previous lens setting was held on the input before; the next one is that of this input.</summary>
    public const int PreviousLensOldBit = 22;

    /// <summary>The same for the control of the next lens setting.</summary>
    public const int NextLensOldBit = 24;

    /// <summary>The same for the control that turns the automatic focus on and off.</summary>
    public const int AutoFocusOldBit = 26;

    /// <summary>The same for the shutter.</summary>
    public const int ShutterOldBit = 28;

    /// <summary>The same for the control of the flash and the filters.</summary>
    public const int FlashOldBit = 30;

    /// <summary>Bit set on the input on which the player opened a menu with a camera in hand.</summary>
    public const int MenuOpenedBit = 32;

    /// <summary>Input field holding how far the mouse wheel turned, spread over several inputs.</summary>
    private const int SmoothScrollField = 13;

    /// <summary>Input field holding the distance to what the camera is on.</summary>
    private const int AutoFocusDistanceField = 14;

    /// <summary>Input field holding the angle the player chose for selfies.</summary>
    private const int SelfieAngleField = 15;

    /// <summary>Input field holding the whole notches the mouse wheel turned, a signed byte.</summary>
    private const int ScrollField = 22;

    private const double SmoothScrollRange = 8;
    private const double AutoFocusRange = 100000;
    private const double SelfieAngleRange = 90;

    /// <summary>How far the mouse wheel turned on this input, in notches; positive zooms in.</summary>
    public double SmoothScroll { get; init; }

    /// <summary>Whole notches the mouse wheel turned.</summary>
    public int Scroll { get; init; }

    /// <summary>Distance to what the camera is on, in centimetres; the client only says it while its camera is up.</summary>
    public double AutoFocusDistance { get; init; }

    /// <summary>The angle the player chose for selfies, in degrees.</summary>
    public double SelfieAngle { get; init; }

    /// <summary>Whether the player uses a gamepad.</summary>
    public bool Gamepad => Set(GamepadBit);

    /// <summary>Whether the control that turns the camera around went down with this input.</summary>
    public bool SelfiePressed => Set(SelfieDownBit) && !Set(SelfieDownBit + 1);

    /// <summary>Whether a gamepad's control that moves the lens in is held.</summary>
    public bool LensInDown => Set(LensInDownBit);

    /// <summary>Whether it went down with this input.</summary>
    public bool LensInPressed => LensInDown && !Set(LensInDownBit + 1);

    /// <summary>Whether a gamepad's control that moves the lens out is held.</summary>
    public bool LensOutDown => Set(LensOutDownBit);

    /// <summary>Whether it went down with this input.</summary>
    public bool LensOutPressed => LensOutDown && !Set(LensOutDownBit + 1);

    /// <summary>Whether the control of the previous lens setting went down with this input.</summary>
    public bool PreviousLensPressed => Pressed(PreviousLensOldBit);

    /// <summary>Whether the control of the next lens setting is held.</summary>
    public bool NextLensDown => Set(NextLensOldBit + 1);

    /// <summary>Whether it was held on the input before.</summary>
    public bool NextLensDownBefore => Set(NextLensOldBit);

    /// <summary>Whether the control that turns the automatic focus on and off went down with this input.</summary>
    public bool AutoFocusPressed => Pressed(AutoFocusOldBit);

    /// <summary>Whether the shutter went down with this input: a photo.</summary>
    public bool ShutterPressed => Pressed(ShutterOldBit);

    /// <summary>Whether the control of the flash and the filters is held.</summary>
    public bool FlashDown => Set(FlashOldBit + 1);

    /// <summary>Whether it was held on the input before.</summary>
    public bool FlashDownBefore => Set(FlashOldBit);

    /// <summary>Whether the player opened a menu, which puts the camera down.</summary>
    public bool MenuOpened => Set(MenuOpenedBit);

    /// <summary>Reads what a weapon input says about the camera.</summary>
    /// <param name="flags">The input's flags.</param>
    /// <param name="fields">The fields of the input.</param>
    /// <param name="value">Its value.</param>
    /// <returns>The camera's part of it.</returns>
    internal static CameraInput Read(ulong flags, IReadOnlyList<PendulumField> fields, byte[] value)
    {
        return new CameraInput(flags)
        {
            SmoothScroll = Signed(SmoothScrollField, SmoothScrollRange),
            Scroll = (int)PendulumCodec.Kept(fields[ScrollField], value) - (int)((PendulumScalarField)fields[ScrollField]).Default,
            AutoFocusDistance = PendulumCodec.Kept(fields[AutoFocusDistanceField], value) * AutoFocusRange / (((PendulumScalarField)fields[AutoFocusDistanceField]).Maximum - 1.0),
            SelfieAngle = Signed(SelfieAngleField, SelfieAngleRange),
        };

        // Zero lies between two steps, and the field's default stands for it.
        double Signed(int index, double range)
        {
            PendulumScalarField field = (PendulumScalarField)fields[index];
            ulong steps = PendulumCodec.Kept(field, value);
            return steps == field.Default ? 0 : (steps * (2 * range / (field.Maximum - 1.0))) - range;
        }
    }

    private bool Pressed(int oldBit) => Set(oldBit + 1) && !Set(oldBit);

    private bool Set(int bit) => (Flags & (1UL << bit)) != 0;
}
