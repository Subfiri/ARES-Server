using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using static Ares.Raid.World.Inventory.SimulationUnits;

namespace Ares.Raid.World.Inventory.Firing;

/// <summary>
/// A beam that starts once the held trigger has charged it and then fires on like an automatic gun (<c>UBeamFirearm</c>).
/// The damage of a beam with a damage curve follows its ramp, which each hit raises and time lowers.
/// </summary>
/// <param name="mechanism">The time of the charge and the steps of the ramp.</param>
internal sealed class BeamFiring(BeamMechanism mechanism) : WindupFiring(windupSeconds: 0, noWindupInCombat: false)
{
    private double _ramp;
    private uint? _rampAt;

    /// <inheritdoc/>
    internal override IEnumerable<PendulumValue> NodeValues()
    {
        List<PendulumValue> values = BeamTarget is { } target
            ? [.. AimProtocol.BeamTarget(FirearmNodes.Beam.Descriptor, FirearmNodes.BeamTargetXField, target)]
            : [];
        if (_rampAt is not { } at)
        {
            return values;
        }

        values.Add(new PendulumIntegerValue(FirearmNodes.BeamRampField, FirearmProtocol.ChargeProgress(_ramp)));
        values.Add(new PendulumIntegerValue(FirearmNodes.BeamRampTimeField, PawnSlideState.TimeBias + ((ulong)at * PawnBlackboard.TimePerTick)));
        return values;
    }

    /// <inheritdoc/>
    internal override void Update(in FiringTick tick)
    {
        if (tick.Stats.Damage.Damage.ByCharge.Count > 0)
        {
            (_ramp, _rampAt) = (Ramp(tick.Frame), tick.Frame);
        }

        base.Update(tick);
        if (tick.Gun.State is WeaponProtocol.FiringState or FirearmProtocol.ChargeState)
        {
            BeamTarget = tick.Aim?.Target ?? BeamTarget;
        }
    }

    /// <inheritdoc/>
    internal override void Landed()
    {
        if (_rampAt is not null && double.IsFinite(mechanism.RampPerHit) && mechanism.RampPerHit > 0)
        {
            _ramp = Math.Clamp(_ramp + mechanism.RampPerHit, 0, 1);
        }
    }

    /// <inheritdoc/>
    private protected override void StartCharge(in FiringTick tick)
    {
        base.StartCharge(tick);
        tick.Gun.ConsecutiveShots = 0;
        tick.Gun.SetTimer(tick.Frame, (long)Units(mechanism.ChargeSeconds), beforeStep: false);
    }

    /// <inheritdoc/>
    private protected override void Charging(in FiringTick tick) => FireOnceCharged(tick, mechanism.ChargeSeconds);

    /// <summary>A beam's damage follows its ramp, not its charge.</summary>
    private protected override double Charge(uint frame) => Ramp(frame);

    private double Ramp(uint frame)
    {
        if (_rampAt is not { } at || frame <= at)
        {
            return _ramp;
        }

        double decay = double.IsFinite(mechanism.RampDecayPerSecond) && mechanism.RampDecayPerSecond > 0 ? mechanism.RampDecayPerSecond : 0;
        return Math.Max(0, _ramp - ((frame - at) * PawnBlackboard.TickSeconds * decay));
    }
}
