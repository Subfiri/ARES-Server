using Ares.Structs.Core.Assets;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using static Ares.Raid.World.Inventory.Handling.HandlingMath;

namespace Ares.Raid.World.Inventory.Handling;

/// <summary>
/// The recoil of the item in hand after a tick (<c>FRecoilState</c>), in degrees, which the client simulates the same way
/// and turns the camera by. The first shots follow two curves, later ones swing to and fro within a range. The recoil goes
/// away by itself, or steadily for a gun whose recoil does not; a player who aims against it takes it back sooner.
/// </summary>
public readonly record struct WeaponRecoil()
{
    /// <summary>Degrees per second the recoil goes back that does not go away by itself, at the client's input scale of 2.5.</summary>
    private const double SteadyReturn = 15 / 2.5;

    /// <summary>Share of a curve's step a shot may miss of its end and still follow it.</summary>
    private const double CurveTolerance = 0.9999;

    /// <summary>Slowest swing speed.</summary>
    private const double LeastSwingSpeed = 0.1;

    private static readonly StoredRange s_degrees = new(-WeaponHandlingFields.MostRecoil, WeaponHandlingFields.MostRecoil);
    private static readonly StoredRange s_curveTime = new(0, WeaponHandlingFields.MostCurveTime);
    private static readonly StoredRange s_timer = new(0, WeaponHandlingFields.MostRecoilTimer);
    private static readonly StoredRange s_swing = new(-Math.PI, Math.PI);

    /// <summary>The upward recoil.</summary>
    private double Pitch { get; init; }

    /// <summary>The upward recoil the camera shows, which follows <see cref="Pitch"/>.</summary>
    private double ShownPitch { get; init; }

    /// <summary>The sideways recoil.</summary>
    private double Yaw { get; init; }

    /// <summary>The sideways recoil the camera shows, which follows <see cref="Yaw"/>.</summary>
    private double ShownYaw { get; init; }

    /// <summary>Seconds left to wait while <see cref="Delayed"/>, else seconds the recoil has gone away for.</summary>
    private double Timer { get; init; }

    private double PitchTime { get; init; }

    private double YawTime { get; init; }

    private double PitchSwing { get; init; }

    private double YawSwing { get; init; }

    private bool Swinging { get; init; }

    private bool Recovers { get; init; } = true;

    private bool Recovering { get; init; }

    private bool Delayed { get; init; }

    /// <summary>The gun it is the recoil of; null for any other item.</summary>
    private Guid? Weapon { get; init; }

    /// <summary>The recoil after another tick.</summary>
    /// <param name="tick">The tick.</param>
    /// <returns>That recoil.</returns>
    public WeaponRecoil Advance(in HandlingTick tick)
    {
        RecoilProfile profile = tick.Gun?.Firearm.Recoil ?? RecoilProfile.Default;

        // Another item starts its curves over (SetWeaponRecoil).
        WeaponRecoil next = Weapon == tick.Weapon ? this : this with { Weapon = tick.Weapon, PitchTime = First(profile.Pitch), YawTime = First(profile.Yaw) };
        (double addedPitch, double addedYaw) = (0.0, 0.0);
        if (tick is { Fired: true, Gun: not null })
        {
            next = next.Shoot(profile, tick);
            (addedPitch, addedYaw) = ((next.Pitch - next.ShownPitch) * profile.LerpSpeed, (next.Yaw - next.ShownYaw) * profile.LerpSpeed);
        }

        next = next.Recover(profile, tick).Counter(tick);
        return next with
        {
            ShownPitch = next.ShownPitch + ((next.Pitch - next.ShownPitch) * profile.LerpSpeed) + addedPitch,
            ShownYaw = next.ShownYaw + ((next.Yaw - next.ShownYaw) * profile.LerpSpeed) + addedYaw,
        };
    }

    /// <summary>The fields of the inventory state that hold it, but for its flags.</summary>
    /// <returns>The fields' values.</returns>
    public IEnumerable<PendulumIntegerValue> Values() =>
    [
        new(WeaponHandlingFields.RecoilTimerField, s_timer.Store(Timer)),
        new(WeaponHandlingFields.RecoilPitchField, s_degrees.Store(Pitch)),
        new(WeaponHandlingFields.RecoilPitchField + 1, s_degrees.Store(ShownPitch)),
        new(WeaponHandlingFields.RecoilYawField, s_degrees.Store(Yaw)),
        new(WeaponHandlingFields.RecoilYawField + 1, s_degrees.Store(ShownYaw)),
        new(WeaponHandlingFields.PitchCurveTimeField, s_curveTime.Store(PitchTime)),
        new(WeaponHandlingFields.YawCurveTimeField, s_curveTime.Store(YawTime)),
        new(WeaponHandlingFields.YawSwingField, s_swing.Store(YawSwing)),
        new(WeaponHandlingFields.PitchSwingField, s_swing.Store(PitchSwing)),
    ];

    /// <summary>Its flags of the inventory state.</summary>
    public ulong Flags => (Swinging ? WeaponHandlingFields.SwingingFlag : 0) | (Recovers ? WeaponHandlingFields.RecoversFlag : 0)
        | (Recovering ? WeaponHandlingFields.RecoveringFlag : 0) | (Delayed ? WeaponHandlingFields.RecoveryDelayedFlag : 0);

    /// <summary>A shot kicks (<c>AddRecoil</c>): along the curves until one of them ends, then swinging.</summary>
    private WeaponRecoil Shoot(RecoilProfile profile, in HandlingTick tick)
    {
        int samples = Math.Max(1, profile.Samples);
        double pitchStep = (Last(profile.Pitch) - First(profile.Pitch)) / samples;
        double yawStep = (Last(profile.Yaw) - First(profile.Yaw)) / samples;
        bool ended = PitchTime > Last(profile.Pitch) - (pitchStep * CurveTolerance) || YawTime > Last(profile.Yaw) - (yawStep * CurveTolerance);
        WeaponRecoil next = ended ? Swing(profile, tick) : this with { Swinging = false, PitchTime = PitchTime + pitchStep, YawTime = YawTime + yawStep };
        (double pitch, double yaw) = ended
            ? next.SwingKick(profile, SwingStep(profile, tick))
            : (Rise(profile.Pitch, PitchTime, pitchStep), -Rise(profile.Yaw, YawTime, yawStep));
        double zoom = tick.ZoomedShot ? tick.Apply(WeaponStat.ZoomRecoilGainMultiplier, profile.ZoomGainMultiplier) : 1;
        double delay = tick.Apply(WeaponStat.RecoilRecoveryDelay, profile.RecoveryDelaySeconds);
        return next with
        {
            PitchTime = s_curveTime.Round(next.PitchTime),
            YawTime = s_curveTime.Round(next.YawTime),
            Pitch = Pitch + (tick.Apply(WeaponStat.VerticalRecoil, pitch) * zoom),
            Yaw = Yaw + (tick.Apply(WeaponStat.HorizontalRecoil, yaw) * zoom),
            Delayed = Delayed || delay > 0,
            Timer = delay > 0 ? delay : Timer,
        };
    }

    private static double Rise(IReadOnlyList<FloatCurveKey> curve, double time, double step) =>
        FloatCurve.Evaluate(curve, time + step, 0) - FloatCurve.Evaluate(curve, time, 0);

    /// <summary>How far a shot moves the swing, in radians: a whole turn takes a second at a swing speed of one.</summary>
    private static double SwingStep(RecoilProfile profile, in HandlingTick tick)
    {
        double rate = tick.Gun!.FireRate;
        double swingSpeed = double.IsFinite(profile.SwingSpeed) ? Math.Max(profile.SwingSpeed, LeastSwingSpeed) : LeastSwingSpeed;
        return !double.IsFinite(rate) || rate <= 0 ? 0 : Math.Tau / (rate / 60) / swingSpeed;
    }

    /// <summary>The swing goes on, or starts where the sideways recoil already is.</summary>
    private WeaponRecoil Swing(RecoilProfile profile, in HandlingTick tick)
    {
        double step = SwingStep(profile, tick);
        return Swinging
            ? this with { YawSwing = Turn(YawSwing + step), PitchSwing = Turn(PitchSwing + step) }
            : this with { Swinging = true, YawSwing = Math.Asin(-Side(profile.YawRange, Yaw)), PitchSwing = Math.PI / 2 };

        static double Turn(double angle) => ((angle + Math.PI) % Math.Tau) - Math.PI;

        // Where the value lies in the range, from -1 to 1. Some guns have the range the other way round.
        static double Side(RecoilRange range, double value)
        {
            double width = range.Most - range.Least;
            return width != 0 ? Math.Clamp(((value - range.Least) / width * 2) - 1, -1, 1) : value >= range.Most ? 1 : -1;
        }
    }

    /// <summary>What a shot at this place of the swing adds, before the gun's modifiers.</summary>
    private (double Pitch, double Yaw) SwingKick(RecoilProfile profile, double step)
    {
        return (Within(profile.PitchRange, Math.Sin(PitchSwing + step) - Math.Sin(PitchSwing)), Within(profile.YawRange, Math.Sin(YawSwing) - Math.Sin(YawSwing + step)));

        static double Within(RecoilRange range, double side) => Lerp(range.Least, range.Most, (Math.Clamp(side, -1, 1) + 1) / 2);
    }

    /// <summary>The recoil goes away by itself once its wait is over and the gun does not fire (the first half of <c>Update</c>).</summary>
    private WeaponRecoil Recover(RecoilProfile profile, in HandlingTick tick)
    {
        double rawSeconds = tick.Apply(WeaponStat.RecoilRecoveryTime, profile.RecoverySeconds) * (tick.Zoomed ? tick.Apply(WeaponStat.ZoomRecoilRecoveryScale, 1) : 1);
        double seconds = double.IsFinite(rawSeconds) ? rawSeconds : 0;
        double currentTimer = double.IsFinite(Timer) ? Timer : 0;
        double timer = Delayed ? Math.Max(0, currentTimer - PawnBlackboard.TickSeconds)
            : !tick.Fired && !Recovering ? 0
            : Math.Max(0, Math.Min(currentTimer + PawnBlackboard.TickSeconds, seconds));
        WeaponRecoil next = this with
        {
            Recovers = double.IsFinite(profile.RecoverySeconds) && profile.RecoverySeconds >= 0,
            Timer = timer,
            Delayed = Delayed && currentTimer >= PawnBlackboard.TickSeconds,
            Recovering = !tick.Fired,
        };
        if (tick.Fired || !next.Recovers || next.Delayed)
        {
            return next;
        }

        double left = Left(timer, seconds);
        return next with { Pitch = Pitch * left, Yaw = Yaw * left, PitchTime = s_curveTime.Round(PitchTime * left), YawTime = s_curveTime.Round(YawTime * left) };
    }

    /// <summary>
    /// The player aims against the recoil, which takes that much of it back; recoil that does not go away by itself goes
    /// back steadily instead (the second half of <c>Update</c>).
    /// </summary>
    private WeaponRecoil Counter(in HandlingTick tick)
    {
        const double Steady = SteadyReturn * PawnBlackboard.TickSeconds;
        double pitch = Recovers ? tick.AimPitch : -Steady;
        double yaw = Recovers ? tick.AimYaw : -Math.Sign(Yaw) * Steady;
        WeaponRecoil next = this;
        if (pitch < 0 && (Pitch > 0 || ShownPitch > 0))
        {
            next = next with { Pitch = Math.Max(0, Pitch + pitch), ShownPitch = Math.Max(0, ShownPitch + pitch) };
        }

        return Yaw != 0 && Math.Sign(Yaw) != Math.Sign(yaw) ? next with { Yaw = Yaw + (Math.Min(Math.Abs(yaw), Math.Abs(Yaw)) * Math.Sign(yaw)) } : next;
    }
}
