using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>Which extracted Matriarch special attack fired or changed phase.</summary>
public enum MatriarchAttackKind
{
    /// <summary>Gas grenade launcher salvo (<see cref="MatriarchGasGrenade"/>).</summary>
    GasGrenade,

    /// <summary>Flashbang launcher salvo (<see cref="MatriarchFlashbang"/>).</summary>
    Flashbang,

    /// <summary>Smoke grenade state activation (<see cref="MatriarchSmoke"/>); projectile/cloud fields remain undecoded.</summary>
    Smoke,
}

/// <summary>Event raised when a Matriarch special attack fires a projectile or completes a state activation.</summary>
/// <param name="Attack">Which special attack emitted the event.</param>
/// <param name="Arc">The Matriarch that fired it.</param>
/// <param name="Target">The targeted player component id, or 0 when none.</param>
/// <param name="Origin">The Matriarch location in world centimetres.</param>
/// <param name="TargetLocation">The targeted world location in centimetres.</param>
/// <param name="MuzzleSocket">Head dispenser socket name selected for the shot, or null for smoke.</param>
/// <param name="SalvoIndex">Zero-based shot index within the current salvo.</param>
/// <param name="SalvoCount">Total shots scheduled in the current salvo.</param>
/// <param name="IsCrowdedSalvo">Whether the Rain 2 profile (4+ targets) was selected.</param>
/// <param name="FiredAt">Raid clock time in seconds.</param>
/// <param name="HasBallisticData">Whether projectile ballistics are decoded for this attack.</param>
/// <param name="HasCloudData">Whether smoke cloud radius and duration are decoded for this attack.</param>
public sealed record MatriarchAttackEvent(
    MatriarchAttackKind Attack,
    WorldArc Arc,
    ulong Target,
    Vector3D Origin,
    Vector3D TargetLocation,
    string? MuzzleSocket,
    int SalvoIndex,
    int SalvoCount,
    bool IsCrowdedSalvo,
    double FiredAt,
    bool HasBallisticData,
    bool HasCloudData);

/// <summary>Result of evaluating <see cref="MatriarchFlashbang"/> falloff curves for a single observer.</summary>
/// <param name="Intensity">Normalized flash intensity multiplier in [0, 1].</param>
/// <param name="DurationSeconds">Resulting flashblind duration in seconds.</param>
/// <param name="AppliesKnockback">Whether <see cref="MatriarchFlashbang.ApplyKnockback"/> is enabled.</param>
public sealed record MatriarchFlashEvaluation(float Intensity, float DurationSeconds, bool AppliesKnockback);

/// <summary>Helper methods that evaluate extracted <see cref="MatriarchArc"/> attack curves and salvo profiles without invented constants.</summary>
public static class MatriarchAttackMath
{
    /// <summary>Selects Rain 1 (up to 3 targets) or Rain 2 (4+ targets) for a salvo attack.</summary>
    /// <param name="rain1">Profile used when target count does not exceed <see cref="MatriarchSalvoProfile.MaxTargets"/>.</param>
    /// <param name="rain2">Profile used when target count meets <see cref="MatriarchSalvoProfile.MinTargets"/>.</param>
    /// <param name="targetCount">Number of perceived targets.</param>
    /// <returns>The selected profile and whether it is the crowded Rain 2 profile.</returns>
    public static (MatriarchSalvoProfile Profile, bool IsCrowded) SelectSalvo(
        MatriarchSalvoProfile rain1,
        MatriarchSalvoProfile rain2,
        int targetCount)
    {
        ArgumentNullException.ThrowIfNull(rain1);
        ArgumentNullException.ThrowIfNull(rain2);
        return rain2.MinTargets is { } minTargets && targetCount >= minTargets
            ? (rain2, true)
            : (rain1, false);
    }

    /// <summary>Evaluates a piecewise-linear curve extracted from a DataAsset, clamped to its endpoint keys.</summary>
    /// <param name="keys">Ordered keyframes extracted from the game asset.</param>
    /// <param name="x">Input coordinate.</param>
    /// <returns>The interpolated value.</returns>
    public static float EvaluateLinearCurve(IReadOnlyList<MatriarchCurveKey> keys, float x)
    {
        ArgumentNullException.ThrowIfNull(keys);
        if (keys.Count == 0)
        {
            return 0f;
        }

        if (x <= keys[0].Time)
        {
            return keys[0].Value;
        }

        for (int i = 1; i < keys.Count; i++)
        {
            MatriarchCurveKey previous = keys[i - 1];
            MatriarchCurveKey current = keys[i];
            if (x <= current.Time)
            {
                float span = current.Time - previous.Time;
                if (span <= 0f)
                {
                    return current.Value;
                }

                float t = (x - previous.Time) / span;
                return previous.Value + ((current.Value - previous.Value) * t);
            }
        }

        return keys[^1].Value;
    }

    /// <summary>Evaluates the extracted <see cref="MatriarchFlashbang"/> intensity and duration curves.</summary>
    /// <param name="normalizedDistance">Distance divided by flash range, clamped to [0, 1] by the curve endpoints.</param>
    /// <param name="viewDot">Dot product between observer view direction and direction to the flashbang.</param>
    /// <returns>The resulting intensity multiplier, duration in seconds, and knockback flag.</returns>
    public static MatriarchFlashEvaluation EvaluateFlashbang(float normalizedDistance, float viewDot)
    {
        float distanceFactor = EvaluateLinearCurve(MatriarchFlashbang.DistanceFalloffCurve, normalizedDistance);
        float angleFactor = EvaluateLinearCurve(MatriarchFlashbang.ViewAngleFalloffCurve, viewDot);
        float intensity = distanceFactor * angleFactor;
        float duration = MatriarchFlashbang.MaxFlashDurationSeconds * distanceFactor * angleFactor;
        return new MatriarchFlashEvaluation(intensity, duration, MatriarchFlashbang.ApplyKnockback);
    }

    /// <summary>Returns whether <see cref="MatriarchSmoke"/> has decoded projectile and cloud parameters.</summary>
    public static bool HasDecodedSmokeCloudParameters =>
        MatriarchSmoke.ProjectileRadius is not null
        && MatriarchSmoke.MuzzleSpeed is not null
        && MatriarchSmoke.CloudRadius is not null
        && MatriarchSmoke.CloudDurationSeconds is not null;
}

/// <summary>
/// Schedules the Matriarch's extracted gas grenade (<see cref="MatriarchGasGrenade"/>), flashbang (<see cref="MatriarchFlashbang"/>),
/// and smoke (<see cref="MatriarchSmoke"/>) state machines using only verified game-data timings.
/// Smoke emits state activations without spawning a projectile or cloud until <c>GA_Spearmint_Smoke</c> fields are decoded.
/// </summary>
internal sealed class MatriarchSpecialAttacks(Action<MatriarchAttackEvent>? onAttack) : IArcAbility
{
    private enum Phase
    {
        Idle,
        WindUp,
        Active,
        WindDown,
    }

    private static readonly MatriarchAttackKind[] s_rotation =
    [
        MatriarchAttackKind.GasGrenade,
        MatriarchAttackKind.Flashbang,
        MatriarchAttackKind.Smoke,
    ];

    private int _nextAttackIndex;
    private Phase _phase = Phase.Idle;
    private MatriarchAttackKind _currentKind;
    private MatriarchSalvoProfile? _currentSalvo;
    private bool _isCrowdedSalvo;
    private int _shotsFired;
    private double _phaseEndsAt;
    private double _nextShotAt;
    private ulong _lockedTarget;
    private Vector3D _lockedTargetLocation;

    /// <inheritdoc />
    public ArcAbilityKind Kind => ArcAbilityKind.Call;

    /// <inheritdoc />
    public bool Idle => _phase == Phase.Idle;

    /// <inheritdoc />
    public bool HoldsStill => false;

    /// <inheritdoc />
    public bool HoldsOthers => false;

    /// <summary>Current phase, exposed for focused tests.</summary>
    internal string PhaseName => _phase.ToString();

    /// <inheritdoc />
    public void Update(double now, WorldArc arc, ArcSituation situation, IArcSurroundings world)
    {
        if (situation.Dead || situation.Health[MatriarchArc.HeadPartId] <= 0)
        {
            Cancel(now);
            return;
        }

        if (!situation.InCombat || situation.Held)
        {
            if (_phase != Phase.Idle && _phase != Phase.WindDown)
            {
                Cancel(now);
            }
            else if (_phase == Phase.WindDown && now >= _phaseEndsAt)
            {
                _phase = Phase.Idle;
            }

            return;
        }

        ArcPerception perception = world.Perception(arc);
        switch (_phase)
        {
            case Phase.Idle:
                if (perception.Target == 0 || perception.KnownLocation is not { } known)
                {
                    return;
                }

                StartNextAttack(now, world.SeenBy(arc).Count, perception.Target, known);
                break;

            case Phase.WindUp:
                if (now >= _phaseEndsAt)
                {
                    _phase = Phase.Active;
                    _shotsFired = 0;
                    _nextShotAt = now;
                }

                break;

            case Phase.Active:
                UpdateActive(now, arc, situation);
                break;

            case Phase.WindDown:
                if (now >= _phaseEndsAt)
                {
                    _phase = Phase.Idle;
                }

                break;
        }
    }

    /// <inheritdoc />
    public void Abandon(double now, WorldArc arc, IArcSurroundings world) => Cancel(now);

    private void StartNextAttack(double now, int targetCount, ulong target, Vector3D targetLocation)
    {
        _currentKind = s_rotation[_nextAttackIndex % s_rotation.Length];
        _nextAttackIndex++;
        _lockedTarget = target;
        _lockedTargetLocation = targetLocation;
        _shotsFired = 0;

        switch (_currentKind)
        {
            case MatriarchAttackKind.GasGrenade:
                (_currentSalvo, _isCrowdedSalvo) = MatriarchAttackMath.SelectSalvo(
                    MatriarchGasGrenade.Rain1,
                    MatriarchGasGrenade.Rain2,
                    targetCount);
                _phaseEndsAt = now + _currentSalvo.WindUpTime;
                break;

            case MatriarchAttackKind.Flashbang:
                (_currentSalvo, _isCrowdedSalvo) = MatriarchAttackMath.SelectSalvo(
                    MatriarchFlashbang.Rain1,
                    MatriarchFlashbang.Rain2,
                    targetCount);
                _phaseEndsAt = now + _currentSalvo.WindUpTime;
                break;

            case MatriarchAttackKind.Smoke:
                _currentSalvo = null;
                _isCrowdedSalvo = false;
                _phaseEndsAt = now + MatriarchSmoke.WindUpTimeSeconds;
                break;
        }

        _phase = Phase.WindUp;
    }

    private void UpdateActive(double now, WorldArc arc, ArcSituation situation)
    {
        if (_currentKind == MatriarchAttackKind.Smoke)
        {
            onAttack?.Invoke(new MatriarchAttackEvent(
                MatriarchAttackKind.Smoke,
                arc,
                _lockedTarget,
                situation.Location,
                _lockedTargetLocation,
                MuzzleSocket: null,
                SalvoIndex: 0,
                SalvoCount: 1,
                IsCrowdedSalvo: false,
                FiredAt: now,
                HasBallisticData: MatriarchSmoke.ProjectileRadius is not null && MatriarchSmoke.MuzzleSpeed is not null,
                HasCloudData: MatriarchAttackMath.HasDecodedSmokeCloudParameters));

            _phase = Phase.WindDown;
            _phaseEndsAt = now + MatriarchSmoke.WindDownTimeSeconds;
            return;
        }

        MatriarchSalvoProfile salvo = _currentSalvo!;
        if (now < _nextShotAt)
        {
            return;
        }

        IReadOnlyList<string> sockets = _currentKind == MatriarchAttackKind.GasGrenade
            ? MatriarchGasGrenade.MuzzleSocketOverrides
            : MatriarchFlashbang.MuzzleSocketOverrides;
        string socket = sockets[_shotsFired % sockets.Count];

        onAttack?.Invoke(new MatriarchAttackEvent(
            _currentKind,
            arc,
            _lockedTarget,
            situation.Location,
            _lockedTargetLocation,
            MuzzleSocket: socket,
            SalvoIndex: _shotsFired,
            SalvoCount: salvo.NumberOfActivations,
            IsCrowdedSalvo: _isCrowdedSalvo,
            FiredAt: now,
            HasBallisticData: true,
            HasCloudData: false));

        _shotsFired++;
        if (_shotsFired >= salvo.NumberOfActivations)
        {
            _phase = Phase.WindDown;
            _phaseEndsAt = now + salvo.WindDownTime;
        }
        else
        {
            _nextShotAt = now + salvo.TimeBetweenActivations;
        }
    }

    private void Cancel(double now)
    {
        if (_phase == Phase.Idle || _phase == Phase.WindDown)
        {
            return;
        }

        if (_currentKind == MatriarchAttackKind.Smoke && MatriarchSmoke.EnterCoolingDownOnCancel)
        {
            _phase = Phase.WindDown;
            _phaseEndsAt = now + MatriarchSmoke.WindDownTimeSeconds;
        }
        else if (_currentSalvo is { } salvo)
        {
            _phase = Phase.WindDown;
            _phaseEndsAt = now + salvo.WindDownFailedTime;
        }
        else
        {
            _phase = Phase.Idle;
        }
    }
}
