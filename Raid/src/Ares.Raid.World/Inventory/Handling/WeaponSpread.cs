using Ares.Structs.Core.Assets;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using static Ares.Raid.World.Inventory.Handling.HandlingMath;

namespace Ares.Raid.World.Inventory.Handling;

/// <summary>
/// The spread of the item in hand after a tick (<c>FPendulumDispersion</c>), which the client simulates the same way. The
/// spread at rest depends on what the character does and blends over from one state to the next; aiming blends it down.
/// Moving adds to it, and so does each shot: for a moment, and for longer until the gun has stopped firing for a while.
/// Values are rounded as the client stores them, so that both sides hold the same ones.
/// </summary>
public readonly record struct WeaponSpread()
{
    private static readonly StoredRange s_spread = new(0, WeaponHandlingFields.MostSpread);
    private static readonly StoredRange s_velocity = new(0, WeaponHandlingFields.MostVelocitySpread);
    private static readonly StoredRange s_curveTime = new(0, WeaponHandlingFields.MostCurveTime);
    private static readonly StoredRange s_ratio = new(0, WeaponHandlingFields.MostRatio);

    /// <summary>The spread the next shot has.</summary>
    private double Current { get; init; }

    /// <summary>The spread shots added that has not gone away.</summary>
    private double Fire { get; init; }

    /// <summary>How far the pattern of what a shot adds has got.</summary>
    private double FireGainTime { get; init; }

    /// <summary>The spread moving adds.</summary>
    private double Velocity { get; init; }

    /// <summary>How far the character aims, from 0 to 1.</summary>
    private SpreadBlend Zoom { get; init; } = new(new StoredRange(0, 1));

    /// <summary>The spread at rest.</summary>
    private SpreadBlend Base { get; init; } = new(new StoredRange(0, WeaponHandlingFields.MostBaseSpread));

    /// <summary>Ratio of the spread shots add while aiming.</summary>
    private SpreadBlend ZoomFireRatio { get; init; } = new(s_ratio);

    /// <summary>Ratio of the spread at rest while aiming.</summary>
    private SpreadBlend ZoomScale { get; init; } = new(s_ratio);

    /// <summary>What the character does.</summary>
    private SpreadState State { get; init; }

    /// <summary>Whether the spread of the latest shot has not begun to go away.</summary>
    private bool FirePending { get; init; }

    /// <summary>When the spread of the latest shots began to go away; these four are spread timestamps.</summary>
    private long FiredAt { get; init; }

    /// <summary>When the latest shot was fired.</summary>
    private long PoppedAt { get; init; }

    /// <summary>When the character last started or stopped aiming.</summary>
    private long ZoomedAt { get; init; }

    /// <summary>When the spread at rest last got another target.</summary>
    private long BlendedAt { get; init; }

    /// <summary>The gun it is the spread of; null for any other item.</summary>
    private Guid? Weapon { get; init; }

    /// <summary>How often that gun's mods had changed.</summary>
    private int ModVersion { get; init; }

    /// <summary>The spread after another tick.</summary>
    /// <param name="settings">What the spread of every item shares.</param>
    /// <param name="tick">The tick.</param>
    /// <returns>That spread.</returns>
    public WeaponSpread Advance(SpreadSettings settings, in HandlingTick tick)
    {
        ArgumentNullException.ThrowIfNull(settings);
        SpreadProfile profile = tick.Gun?.Firearm.Spread ?? settings.Shared;
        WeaponSpread shot = tick.Fired ? Shoot(profile, tick) : this;
        return shot.Retarget(settings, profile, tick).Settle(settings.Curves, profile, tick);
    }

    /// <summary>The fields of the inventory state that hold it, but for its flag.</summary>
    /// <param name="weapon">Gives the network id of the gun it is the spread of, or 0.</param>
    /// <returns>The fields' values.</returns>
    public IEnumerable<PendulumIntegerValue> Values(Func<Guid, ulong> weapon)
    {
        return
        [
            new PendulumIntegerValue(WeaponHandlingFields.SpreadField, s_spread.Store(Current)),
            new PendulumIntegerValue(WeaponHandlingFields.FireSpreadField, s_spread.Store(Fire)),
            new PendulumIntegerValue(WeaponHandlingFields.FireGainTimeField, s_curveTime.Store(FireGainTime)),
            new PendulumIntegerValue(WeaponHandlingFields.VelocitySpreadField, s_velocity.Store(Velocity)),
            .. Blend(WeaponHandlingFields.ZoomBlendField, Zoom),
            .. Blend(WeaponHandlingFields.BaseSpreadField, Base),
            .. Blend(WeaponHandlingFields.ZoomFireRatioField, ZoomFireRatio),
            .. Blend(WeaponHandlingFields.ZoomScaleField, ZoomScale),
            Stamp(WeaponHandlingFields.FireTimestampField, FiredAt),
            Stamp(WeaponHandlingFields.PopTimestampField, PoppedAt),
            Stamp(WeaponHandlingFields.ZoomTimestampField, ZoomedAt),
            Stamp(WeaponHandlingFields.BlendTimestampField, BlendedAt),
            new PendulumIntegerValue(WeaponHandlingFields.ModVersionField, (ulong)ModVersion),
            new PendulumIntegerValue(WeaponHandlingFields.StateField, (ulong)State),
            new PendulumIntegerValue(WeaponHandlingFields.WeaponField,Weapon is { } gun ? weapon(gun) : 0),
        ];

        static PendulumIntegerValue[] Blend(int field, SpreadBlend blend) =>
            [new(field, blend.Range.Store(blend.From)), new(field + 1, blend.Range.Store(blend.To)), new(field + 2, blend.Range.Store(blend.Current))];

        static PendulumIntegerValue Stamp(int field, long timestamp) => new(field, (ulong)(timestamp + WeaponHandlingFields.TimestampBias));
    }

    /// <summary>Its flag of the inventory state.</summary>
    public ulong Flags => FirePending ? WeaponHandlingFields.FirePendingFlag : 0;

    /// <summary>What the character does as the spread sees it.</summary>
    /// <param name="stance">Stance of the action layer.</param>
    /// <param name="locomotion">Its locomotion.</param>
    /// <returns>The spread's state.</returns>
    public static SpreadState Carriage(CharacterStance stance, LocoMode locomotion) => (stance, locomotion) switch
    {
        (CharacterStance.Stand or CharacterStance.Crouch, LocoMode.Sprinting) => SpreadState.Sprinting,
        (CharacterStance.Stand, LocoMode.Walking or LocoMode.Running) => SpreadState.StandMoving,
        (CharacterStance.Stand, _) => SpreadState.Standing,
        (CharacterStance.Crouch, LocoMode.Still) => SpreadState.Crouching,
        (CharacterStance.Crouch, LocoMode.Walking or LocoMode.Running) => SpreadState.CrouchMoving,
        (CharacterStance.Crouch, _) => SpreadState.Standing,
        (CharacterStance.InAir, _) => SpreadState.Falling,
        (CharacterStance.Slide, _) => SpreadState.StandMoving,
        _ => SpreadState.Uncontrollable,
    };

    /// <summary>A shot adds its spread (<c>AddFireDispersion</c>).</summary>
    private WeaponSpread Shoot(SpreadProfile profile, in HandlingTick tick)
    {
        double gain = tick.Apply(WeaponStat.FireDispersionGain, FloatCurve.Evaluate(profile.FireGain, FireGainTime, 0));
        double step = profile.FireGainSamples <= 0 ? 0 : (Last(profile.FireGain) - First(profile.FireGain)) / profile.FireGainSamples;
        double most = tick.Apply(WeaponStat.FireDispersionMax, profile.FireMaximum);
        return this with
        {
            FirePending = true,
            Fire = s_spread.Round(Math.Clamp(Fire + (gain * FireRatio(profile.Modes[(int)State])), 0, Math.Max(0, most))),
            FireGainTime = FireGainTime + step,
            PoppedAt = tick.Timestamp,
        };
    }

    /// <summary>
    /// Another state, gun or mod gives the spread at rest and its ratios another target; aiming or not does so for the aim
    /// (<c>UpdateDispersionState</c>).
    /// </summary>
    private WeaponSpread Retarget(SpreadSettings settings, SpreadProfile profile, in HandlingTick tick)
    {
        bool changed = State != tick.Carriage || Weapon != tick.Weapon || (tick.Weapon is not null && ModVersion != tick.ModVersion);
        WeaponSpread next = changed ? Toward(settings, profile, tick) : this;
        return tick.Zoomed == (next.Zoom.To > 0.5) ? next : next with { Zoom = next.Zoom.Toward(tick.Zoomed ? 1 : 0), ZoomedAt = tick.Timestamp };
    }

    /// <summary>The spread at rest and its ratios start toward those of the tick's state and gun.</summary>
    private WeaponSpread Toward(SpreadSettings settings, SpreadProfile profile, in HandlingTick tick)
    {
        SpreadMode mode = profile.Modes[(int)tick.Carriage];
        double shared = settings.Shared.Modes[(int)tick.Carriage].Amount;
        double amount = mode.ModifierMode switch
        {
            SpreadModifierMode.Multiply => shared * mode.Amount,
            SpreadModifierMode.Add => shared + mode.Amount,
            _ => mode.Amount,
        };
        return this with
        {
            State = tick.Carriage,
            Weapon = tick.Weapon,
            ModVersion = tick.Weapon is null ? ModVersion : tick.ModVersion,
            Base = Base.Toward(tick.Apply(WeaponStat.BaseDispersion, amount)),
            ZoomFireRatio = ZoomFireRatio.Toward(mode.ZoomFireMultiplier),
            ZoomScale = ZoomScale.Toward(tick.Apply(WeaponStat.ZoomDispersionScale, mode.OverridesZoom ? mode.ZoomScale : profile.ZoomScale)),
            BlendedAt = tick.Timestamp,
        };
    }

    /// <summary>Every part goes on toward where it is headed (the rest of <c>Update</c>).</summary>
    private WeaponSpread Settle(SpreadCurves curves, SpreadProfile profile, in HandlingTick tick)
    {
        SpreadMode mode = profile.Modes[(int)State];
        double share = FloatCurve.Evaluate(BlendCurve(curves, State), tick.Since(BlendedAt), 0);
        double within = Math.Clamp(share, 0, 1);
        WeaponSpread next = this with
        {
            // A curve may overshoot: beyond its end the spread is that much over its target, before its start over where it came from.
            Base = share > 1 ? Base.Set(Base.To * share) : share < 0 ? Base.Set(Base.From * (1 - share)) : Base.At(share),
            ZoomScale = ZoomScale.At(within),
            ZoomFireRatio = ZoomFireRatio.At(within),
            Velocity = s_velocity.Round(Math.Max(MovingSpread(profile, tick),
                Velocity - (PawnBlackboard.TickSeconds * tick.Apply(WeaponStat.VelocityDispersionRecovery, profile.VelocityRecovery)))),
        };

        // Aiming runs through the curve at the gun's own pace; ending the aim does not.
        double zoomTime = tick.Since(ZoomedAt);
        if (Zoom.Current < Zoom.To)
        {
            zoomTime *= tick.Apply(WeaponStat.ZoomSpeed, mode.OverridesZoom && mode.ZoomDuration > 0 ? 1 / mode.ZoomDuration : profile.ZoomDuration);
        }

        next = next with { Zoom = Zoom.At(curves.Zoom.Count == 0 ? 0 : WeightedCurve.Evaluate(curves.Zoom, zoomTime)) };
        double steady = (next.Base.Current * Lerp(1, next.ZoomScale.Current, next.Zoom.Current)) + next.Velocity + (Fire * next.FireRatio(mode));
        double pop = profile.PopMaximum * Left(tick.Since(PoppedAt), profile.PopSeconds);
        next = next with { Current = s_spread.Round(Math.Max(0, Math.Max(profile.Minimum, Math.Min(profile.Maximum, steady)) + pop)) };
        return tick.Firing ? next : next.Recover(profile, mode, tick);
    }

    /// <summary>The spread of shots goes away while the gun does not go on firing; the next tick's spread has less of it.</summary>
    private WeaponSpread Recover(SpreadProfile profile, SpreadMode mode, in HandlingTick tick)
    {
        long from = FirePending ? tick.Timestamp : FiredAt;
        double zoomRatio = tick.Apply(WeaponStat.ZoomDispersionRecoveryScale, mode.OverridesZoom ? mode.ZoomRecoveryMultiplier : profile.ZoomRecoveryMultiplier);
        double seconds = tick.Apply(WeaponStat.DispersionRecoverySpeed,
            Lerp(1, zoomRatio, Zoom.Current) * (mode.OverridesRecovery ? mode.RecoverySeconds : profile.RecoverySeconds));
        double since = tick.Since(from);
        double left = !profile.LinearRecovery ? Left(since, seconds) : seconds > 0 ? Math.Max(0, 1 - (since / seconds)) : 0;
        return this with { FirePending = false, FiredAt = from, Fire = s_spread.Round(Fire * left), FireGainTime = s_curveTime.Round(FireGainTime * left) };
    }

    /// <summary>The spread moving at the tick's speed adds.</summary>
    private static double MovingSpread(SpreadProfile profile, in HandlingTick tick)
    {
        double share = (tick.Speed - SpreadParameters.LeastSpeed) / (SpreadParameters.FullSpeed - SpreadParameters.LeastSpeed);
        return Math.Clamp(share * profile.Velocity, 0, Math.Max(0, tick.Apply(WeaponStat.VelocityDispersionMax, profile.VelocityMaximum)));
    }

    /// <summary>Ratio of the spread shots add, as far as the character aims (<c>CalcFireDispersionMultiplier</c>).</summary>
    private double FireRatio(SpreadMode mode) => Lerp(mode.FireMultiplier, ZoomFireRatio.Current, Zoom.Current);

    private static IReadOnlyList<FloatCurveKey> BlendCurve(SpreadCurves curves, SpreadState state) => state switch
    {
        SpreadState.Crouching => curves.Crouching,
        SpreadState.Standing => curves.Standing,
        SpreadState.CrouchMoving or SpreadState.StandMoving => curves.Moving,
        SpreadState.Sprinting => curves.Sprinting,
        SpreadState.Falling => curves.Falling,
        _ => curves.Uncontrollable,
    };
}
