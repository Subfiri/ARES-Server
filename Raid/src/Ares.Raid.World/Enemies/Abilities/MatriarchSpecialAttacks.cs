using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>Which Matriarch special attack fired.</summary>
public enum MatriarchAttackKind
{
    /// <summary>Gas grenade launcher salvo (<see cref="MatriarchGasGrenade"/>).</summary>
    GasGrenade,
}

/// <summary>Event raised when a Matriarch gas grenade salvo fires a projectile.</summary>
/// <param name="Attack">Which special attack emitted the event.</param>
/// <param name="Arc">The Matriarch that fired it.</param>
/// <param name="Target">The targeted player component id, or 0 when none.</param>
/// <param name="Origin">The Matriarch location in world centimetres.</param>
/// <param name="TargetLocation">The targeted world location locked at salvo start, in centimetres.</param>
/// <param name="MuzzleSocket">Head dispenser socket name selected for the shot.</param>
/// <param name="SalvoIndex">Zero-based shot index within the current salvo.</param>
/// <param name="SalvoCount">Total shots scheduled in the current salvo.</param>
/// <param name="IsCrowdedSalvo">Whether the Rain 2 profile (4+ targets) was selected.</param>
/// <param name="FiredAt">Raid clock time in seconds.</param>
/// <param name="HasBallisticData">Whether projectile ballistics are decoded for this attack.</param>
/// <param name="HasCloudData">Whether cloud radius and duration are decoded for this attack.</param>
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

/// <summary>Helper methods that evaluate <see cref="MatriarchGasGrenade"/> salvo profiles.</summary>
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
}

/// <summary>
/// Schedules the Matriarch's gas grenade (<see cref="MatriarchGasGrenade"/>) salvo state machine, locking the target
/// location once at the start of each salvo. Flashbang and smoke are intentionally deferred to follow-up PRs.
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

    private Phase _phase = Phase.Idle;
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

                StartGasSalvo(now, world.SeenBy(arc).Count, perception.Target, known);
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

    private void StartGasSalvo(double now, int targetCount, ulong target, Vector3D targetLocation)
    {
        _lockedTarget = target;
        _lockedTargetLocation = targetLocation;
        _shotsFired = 0;
        (_currentSalvo, _isCrowdedSalvo) = MatriarchAttackMath.SelectSalvo(
            MatriarchGasGrenade.Rain1,
            MatriarchGasGrenade.Rain2,
            targetCount);
        _phaseEndsAt = now + _currentSalvo.WindUpTime;
        _phase = Phase.WindUp;
    }

    private void UpdateActive(double now, WorldArc arc, ArcSituation situation)
    {
        MatriarchSalvoProfile salvo = _currentSalvo!;
        if (now < _nextShotAt)
        {
            return;
        }

        IReadOnlyList<string> sockets = MatriarchGasGrenade.MuzzleSocketOverrides;
        string socket = sockets[_shotsFired % sockets.Count];

        onAttack?.Invoke(new MatriarchAttackEvent(
            MatriarchAttackKind.GasGrenade,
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
        if (_phase is Phase.Idle or Phase.WindDown)
        {
            return;
        }

        if (_currentSalvo is { } salvo)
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
