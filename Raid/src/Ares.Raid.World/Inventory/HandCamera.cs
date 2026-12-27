using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Inventory;

/// <summary>A photo a raider took.</summary>
/// <param name="Frame">Input frame the shutter went down on.</param>
/// <param name="FieldOfView">Angle from the photo's left edge to its right one, in degrees.</param>
/// <param name="Selfie">Whether the camera was turned to the raider.</param>
public readonly record struct TakenPhoto(uint Frame, double FieldOfView, bool Selfie);

/// <summary>One input frame of a camera in hand.</summary>
/// <param name="Camera">The camera.</param>
/// <param name="Input">The controls.</param>
/// <param name="Seconds">Seconds since the frame before.</param>
internal readonly record struct CameraTick(CameraItemDefinition Camera, WeaponInput Input, double Seconds)
{
    /// <summary>Whether a press of the secondary control waits for the item in hand.</summary>
    public bool Pressed { get; init; }

    /// <summary>Whether the camera is not worn out.</summary>
    public bool Works { get; init; }

    /// <summary>Whether nothing in hand can be used: the raider is stunned, held, down or carries something.</summary>
    public bool ItemUseBlocked { get; init; }

    /// <summary>Whether the raider's movement keeps it from aiming.</summary>
    public bool AimBlocked { get; init; }

    /// <summary>Whether the raider rides a zipline, where the camera cannot be turned around.</summary>
    public bool OnZipline { get; init; }
}

/// <summary>
/// A camera in hand after an input frame, stepped as the client does (<c>UCameraItem.SimUpdate</c>): a press of the aim
/// control raises it, the release of the next one lowers it, and each press of the shutter while it is up is a photo. Its
/// other controls turn it around and set the lens, the flash and the filter.
/// </summary>
internal readonly record struct HandCamera
{
    // How long the camera takes to be up, before which it does not turn around, and how long it takes to turn back.
    private const double UpSeconds = 1.5;
    private const double TurnBackSeconds = 0.4;

    // A control held for longer than this does its second thing.
    private const double HoldSeconds = 0.2;

    // The focus distance before the camera focused on anything, in centimetres.
    private const double FirstFocusDistance = 500;

    public bool Up { get; private init; }
    public bool Lowering { get; private init; }
    public bool SecondaryUse { get; private init; }
    public bool Selfie { get; private init; }
    public bool SelfiePending { get; private init; }
    public bool AutoFocus { get; private init; }
    public bool Flash { get; private init; }
    public bool ApertureChanged { get; private init; }
    public int Aperture { get; private init; }
    public int Filter { get; private init; }
    public CameraLensControl Lens { get; private init; }
    public double FocalLength { get; private init; }
    public double FocusDistance { get; private init; }
    public double SelfieAngle { get; private init; }
    public double ApertureHeld { get; private init; }
    public double SecondsUp { get; private init; }
    public double SelfieExit { get; private init; }
    public int Photos { get; private init; }
    public int Flashes { get; private init; }

    /// <summary>The frame the control of the flash and the filters went down on, while it has yet to do something.</summary>
    public uint? FlashPressed { get; private init; }

    /// <summary>The same for a gamepad's control of the next lens setting.</summary>
    public uint? NextLensPressed { get; private init; }

    /// <summary>Whether the camera was used at all since it was drawn.</summary>
    public bool Used { get; private init; }

    /// <summary>The frame its latest use ended on, or null before any.</summary>
    public uint? UseEnded { get; private init; }

    public ItemEndUseReason EndReason { get; private init; }

    /// <summary>A camera as it is drawn: with the settings it was put away with, or its own the first time.</summary>
    /// <param name="camera">The camera.</param>
    /// <param name="before">How it was put away; null when it was not in hand yet.</param>
    /// <returns>The camera, down.</returns>
    public static HandCamera Drawn(CameraItemDefinition camera, HandCamera? before)
    {
        HandCamera first = new()
        {
            AutoFocus = true,
            FocusDistance = FirstFocusDistance,
            FocalLength = CameraNodeFields.Kept(Within(camera.FocalLength, camera.DefaultFocalLength), CameraNodeFields.FocalLengthSteps),
            Aperture = camera.Apertures.IsEmpty ? 0 : Enumerable.Range(0, camera.Apertures.Length).MinBy(index => Math.Abs(camera.Apertures[index] - camera.DefaultAperture)),
        };
        return before is not { } settings
            ? first
            : first with
            {
                Flash = settings.Flash,
                Filter = settings.Filter,
                FocalLength = settings.FocalLength,
                Aperture = settings.Aperture,
                AutoFocus = settings.AutoFocus,
                FocusDistance = settings.AutoFocus ? FirstFocusDistance : settings.FocusDistance,
            };
    }

    /// <summary>Whether the raider cannot take another item yet: for a moment after the camera went down.</summary>
    /// <param name="camera">The camera.</param>
    /// <param name="frame">Input frame.</param>
    /// <returns>True while it keeps the hands busy.</returns>
    public bool KeepsHands(CameraItemDefinition camera, uint frame) =>
        UseEnded is { } ended && (ulong)(frame - ended) * PawnBlackboard.TimePerTick <= SimulationUnits.Units(camera.SecondaryUseSeconds);

    /// <summary>The camera after one input frame.</summary>
    /// <param name="tick">The frame.</param>
    /// <returns>The camera; <see cref="Photos"/> went up when it took a photo.</returns>
    public HandCamera Step(in CameraTick tick)
    {
        HandCamera used = Use(tick);
        return used.Raise(tick).Expose(tick, used.Up).TurnAround(tick).ChooseLens(tick).SwitchFlash(tick).MoveLens(tick);
    }

    /// <summary>The camera once another item is in hand instead.</summary>
    /// <param name="frame">Input frame.</param>
    /// <returns>The camera, down.</returns>
    public HandCamera PutAway(uint frame) => SecondaryUse ? EndUse(frame, ItemEndUseReason.Cancelled) : this;

    /// <summary>Whether a step takes the press that waits for the item in hand.</summary>
    /// <param name="tick">The frame.</param>
    /// <returns>True when it does.</returns>
    public static bool TakesPress(in CameraTick tick) => tick.Pressed && MayStart(tick);

    private static bool MayStart(in CameraTick tick) => tick is { AimBlocked: false, ItemUseBlocked: false, Works: true, Input.AllowSecondary: true };

    // What every item does with its secondary use, which lasts from the press to the frame after the camera went down.
    private HandCamera Use(in CameraTick tick)
    {
        HandCamera next = SecondaryUse && (tick.AimBlocked || tick.ItemUseBlocked) ? EndUse(tick.Input.Frame, ItemEndUseReason.Cancelled) : this;
        if ((tick.Pressed || next is { Up: true, SecondaryUse: false }) && MayStart(tick))
        {
            // A press made before the camera could take it, such as while it was drawn, raises it now.
            return next with { Used = true, SecondaryUse = true, Up = next.Up || tick.Input.AnySecondaryDownBefore };
        }

        return !tick.Input.AnySecondaryDown && (tick.Input.AnySecondaryDownBefore || next.SecondaryUse) && !next.Up
            ? next.EndUse(tick.Input.Frame, ItemEndUseReason.Finished)
            : next;
    }

    private HandCamera EndUse(uint frame, ItemEndUseReason reason)
    {
        bool up = Up && reason != ItemEndUseReason.Cancelled;
        return this with { Used = true, SecondaryUse = false, UseEnded = frame, EndReason = reason, Up = up, Selfie = Selfie && up };
    }

    private HandCamera Raise(in CameraTick tick)
    {
        HandCamera next = this;
        if (tick.Input.AnySecondaryPressed)
        {
            next = Up ? this with { Lowering = true } : this with { Up = !tick.ItemUseBlocked };
        }
        else if (Lowering && !tick.Input.AnySecondaryDown)
        {
            next = this with { Up = false, Lowering = false };
        }

        return next.Up && (tick.Input.Camera.MenuOpened || tick.ItemUseBlocked) ? next with { Up = false, Selfie = false } : next;
    }

    // Counts the time the camera is up, and a photo when the shutter goes down. The shutter of a camera that is down does nothing.
    private HandCamera Expose(in CameraTick tick, bool wasUp)
    {
        if (!Up)
        {
            return this with { SecondsUp = 0, SelfiePending = false, SelfieExit = 0, Lowering = false };
        }

        bool shutter = tick.Input.Camera.ShutterPressed;
        return this with
        {
            SecondsUp = wasUp ? SecondsUp + tick.Seconds : 0,
            Photos = Photos + (shutter ? 1 : 0),
            Flashes = Flashes + (shutter && Flash ? 1 : 0),
        };
    }

    private HandCamera TurnAround(in CameraTick tick)
    {
        if (tick.OnZipline)
        {
            return this;
        }

        bool rising = Up && SecondsUp < UpSeconds;
        bool pressed = tick.Input.Camera.SelfiePressed;
        bool pending = SelfiePending || (pressed && rising);
        bool turns = pending ? !rising : pressed;
        double exit = SelfieExit;
        if (turns && Selfie && exit <= 0)
        {
            (pending, exit) = (false, TurnBackSeconds);
        }

        // Turning back takes its time, and is done when that is over.
        bool turningBack = exit > 0;
        exit = Math.Max(exit - tick.Seconds, 0);
        turns = turningBack ? exit <= 0 : turns;
        return this with
        {
            Selfie = Selfie != turns,
            SelfiePending = pending && !turns,
            SelfieExit = exit,
            SelfieAngle = tick.Input.Camera.SelfieAngle,
        };
    }

    private HandCamera ChooseLens(in CameraTick tick)
    {
        (CameraItemDefinition camera, CameraInput input, uint frame) = (tick.Camera, tick.Input.Camera, tick.Input.Frame);
        HandCamera next = this;
        if (input.PreviousLensPressed)
        {
            next = this with { Lens = NextLens(camera, -1) };
        }
        else if (input is { NextLensDown: true, NextLensDownBefore: false })
        {
            next = input.Gamepad ? this with { NextLensPressed = frame } : this with { Lens = NextLens(camera, 1) };
        }
        else if (input.Gamepad && NextLensPressed is { } pressed)
        {
            if (input.NextLensDown && Held(pressed, frame))
            {
                next = SwitchAutoFocus(camera) with { NextLensPressed = null };
            }
            else if (input is { NextLensDown: false, NextLensDownBefore: true })
            {
                next = this with { Lens = NextLens(camera, 1), NextLensPressed = null };
            }
        }

        return input.AutoFocusPressed ? next.SwitchAutoFocus(camera) : next;
    }

    private HandCamera SwitchAutoFocus(CameraItemDefinition camera) =>
        camera.ManualFocus && Lens == CameraLensControl.FocusDistance ? this with { AutoFocus = !AutoFocus } : this;

    // The next setting of the lens one way that the camera has.
    private CameraLensControl NextLens(CameraItemDefinition camera, int step)
    {
        int next = (int)Lens;
        do
        {
            next = (next + step + 3) % 3;
        }
        while ((CameraLensControl)next != Lens && !((CameraLensControl)next switch
        {
            CameraLensControl.FocusDistance => camera.ManualFocus,
            CameraLensControl.Aperture => camera.ApertureControl,
            _ => true,
        }));

        return (CameraLensControl)next;
    }

    // Held, the control switches the flash; a short press takes the next filter.
    private HandCamera SwitchFlash(in CameraTick tick)
    {
        (CameraInput input, uint frame) = (tick.Input.Camera, tick.Input.Frame);
        return (input.FlashDown, input.FlashDownBefore, FlashPressed) switch
        {
            (true, false, _) => this with { FlashPressed = frame },
            (true, _, { } pressed) when Held(pressed, frame) => this with { Flash = !Flash, FlashPressed = null },
            (false, true, not null) => this with { Filter = tick.Camera.Filters > 0 ? (Filter + 1) % tick.Camera.Filters : 0, FlashPressed = null },
            _ => this,
        };
    }

    // A press counts from the end of its frame, a hold up to the start of the present one.
    private static bool Held(uint pressed, uint frame) =>
        frame > pressed && (ulong)(frame - pressed - 1) * PawnBlackboard.TimePerTick > SimulationUnits.Units(HoldSeconds);

    private HandCamera MoveLens(in CameraTick tick)
    {
        (CameraItemDefinition camera, CameraInput input) = (tick.Camera, tick.Input.Camera);
        return Lens switch
        {
            CameraLensControl.FocalLength => this with
            {
                FocalLength = CameraNodeFields.Kept(Moved(camera.FocalLength, camera.FocalLength.Maximum, FocalLength, input, tick.Seconds), CameraNodeFields.FocalLengthSteps),
            },
            CameraLensControl.FocusDistance when !AutoFocus => this with
            {
                // One centimetre beyond the farthest distance, everything is in focus.
                FocusDistance = CameraNodeFields.Kept(Moved(camera.FocusDistance, camera.FocusDistance.Maximum + 1, FocusDistance, input, tick.Seconds), CameraNodeFields.FocusDistanceSteps),
            },
            CameraLensControl.FocusDistance when Up => this with
            {
                FocusDistance = CameraNodeFields.Kept(Within(camera.FocusDistance, input.AutoFocusDistance), CameraNodeFields.FocusDistanceSteps),
            },
            CameraLensControl.Aperture => MoveAperture(camera, input, tick.Seconds),
            _ => this,
        };
    }

    private HandCamera MoveAperture(CameraItemDefinition camera, CameraInput input, double seconds)
    {
        if (camera.Apertures.IsEmpty)
        {
            return this with { ApertureChanged = false };
        }

        int steps = input.Scroll;
        double held = ApertureHeld;
        if (input.LensInPressed || input.LensOutPressed)
        {
            steps += input.LensInPressed ? 1 : -1;
            held = 0;
        }
        else if (input.LensInDown || input.LensOutDown)
        {
            held += seconds;
            if (held >= camera.ApertureStepSeconds)
            {
                held -= camera.ApertureStepSeconds;
                steps += input.LensInDown ? 1 : -1;
            }
        }

        int aperture = Math.Clamp(Aperture + steps, 0, camera.Apertures.Length - 1);
        return this with { Aperture = aperture, ApertureChanged = aperture != Aperture, ApertureHeld = held };
    }

    // The lens after a gamepad's controls and the mouse wheel, both of which double or halve it at a steady rate.
    private static double Moved(CameraLensRange range, double most, double value, CameraInput input, double seconds)
    {
        double stops = input.LensInDown ? range.StopsPerSecond * seconds : input.LensOutDown ? -range.StopsPerSecond * seconds : 0;
        value = stops == 0 ? value : Math.Clamp(value * Math.Pow(2, stops), range.Minimum, most);
        return input.SmoothScroll == 0
            ? value
            : Math.Clamp(value * Math.Pow(range.Maximum / range.Minimum, input.SmoothScroll / range.ScrollNotches), range.Minimum, most);
    }

    private static double Within(CameraLensRange range, double value) => Math.Clamp(value, range.Minimum, range.Maximum);
}
