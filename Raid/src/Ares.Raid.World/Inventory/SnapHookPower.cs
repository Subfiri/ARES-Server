using Ares.Common.GameData;
using Ares.Raid.World.Movement;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using static Ares.Raid.World.Inventory.SimulationUnits;

namespace Ares.Raid.World.Inventory;

/// <summary>
/// Gadget power and Snap Hook throws. A throw costs power on the frame the client throws (the hook in hand, its
/// primary pressed and allowed); power recharges each frame up to full. The hook's flight and pull are the client's: it
/// allows its next use once the hook is cleared and power is back above the cost, which ends the throw here. A hook
/// cleared within its flight gives the power back (and recharging stopped from the pause time until then); one that held
/// on was cleared once power was back.
/// </summary>
/// <param name="data">The game data: the snap hook item's activation cost.</param>
internal sealed class SnapHookPower(GameDataSet data)
{
    // A hook that comes back within its flight (out and back) hit nothing or was called back, and gives its power back.
    private static readonly uint s_flightFrames = Frames(SnapHookParameters.ExtendSeconds + SnapHookParameters.PullbackSeconds);
    private static readonly uint s_rechargePauseFrames = Frames(QuickItemProtocol.PowerRechargePauseSeconds);

    private readonly Dictionary<uint, double> _powerByFrame = [];
    private double _unpausedPower = SnapHookParameters.PowerMaximum;
    private (uint Thrown, uint? Released)? _hookOut;

    /// <summary>Snap Hook throws: each costs gadget power.</summary>
    internal int Throws { get; private set; }

    /// <summary>Gadget power after the latest applied input (0 to <see cref="SnapHookParameters.PowerMaximum"/>).</summary>
    internal double Power { get; private set; } = SnapHookParameters.PowerMaximum;

    /// <summary>Whether a thrown hook is out at a frame.</summary>
    internal bool HookOut(uint frame) => _hookOut is { } hook && frame >= hook.Thrown && (hook.Released is not { } released || frame < released);

    /// <summary>The input frame that threw the hook that is still out, or null when none is.</summary>
    internal uint? ThrownAt => _hookOut is { Released: null } hook ? hook.Thrown : null;

    /// <summary>The inventory state's gadget power at a frame.</summary>
    internal ulong FieldValue(uint frame) =>
        (ulong)Math.Round(_powerByFrame.GetValueOrDefault(frame, Power) / SnapHookParameters.PowerMaximum * QuickItemProtocol.GadgetPowerMaximum, MidpointRounding.AwayFromZero);

    /// <summary>Ends or starts a throw on one input frame, then recharges it unless paused.</summary>
    /// <param name="input">The client's weapon controls.</param>
    /// <param name="frame">The input frame.</param>
    /// <param name="itemInHand">Whether a quick-use item is in hand.</param>
    /// <param name="hookReady">Whether the item in hand is a Snap Hook that is not being put away.</param>
    /// <param name="pauseRecharge">Whether an active gadget is pausing power recharge on this frame.</param>
    /// <returns>Whether a throw ended or started.</returns>
    internal bool Update(WeaponInput input, uint frame, bool itemInHand, bool hookReady, bool pauseRecharge = false)
    {
        bool changed = false;
        if (_hookOut is { Released: null } hook && frame > hook.Thrown && (input.AllowPrimary || !itemInHand))
        {
            Power = frame - 1 - hook.Thrown <= s_flightFrames
                ? Math.Min(SnapHookParameters.PowerMaximum, Power + data.Movement.SnapHookItem.ActivationCost)
                : PowerWhenUsableAgain(_unpausedPower);
            _unpausedPower = Power;
            _powerByFrame[frame - 1] = Power;
            _hookOut = hook with { Released = frame };
            changed = true;
        }

        if (_hookOut is not { Released: null } && hookReady && input is { FirePressed: true, AllowPrimary: true, FireBlocked: false }
            && SnapHookThrow.CanThrow(data, SnapHookHook.Stowed, Power))
        {
            Power = SnapHookThrow.PowerAfterThrow(data, Power);
            _unpausedPower = Power;
            _hookOut = (frame, null);
            Throws++;
            changed = true;
        }

        Recharge(frame, pauseRecharge);
        return changed;
    }

    /// <summary>Consumes gadget power for a gadget activation or continuous drain, down to 0.</summary>
    /// <param name="amount">Power to spend, on the 0–<see cref="SnapHookParameters.PowerMaximum"/> scale.</param>
    /// <param name="frame">The input frame on which the power is spent.</param>
    /// <returns>Whether power changed.</returns>
    internal bool Consume(double amount, uint frame)
    {
        if (!double.IsFinite(amount) || amount <= 0 || Power <= 0)
        {
            return false;
        }

        double next = Math.Max(0, Power - amount);
        if (next.Equals(Power))
        {
            return false;
        }

        Power = next;
        _unpausedPower = next;
        _powerByFrame[frame] = next;
        return true;
    }

    /// <summary>Calls a hook that is out back, whatever the client did since. One still in its flight gives its power back.</summary>
    /// <param name="frame">The input frame from which it is no longer out.</param>
    /// <returns>Whether a hook was out.</returns>
    internal bool CallBack(uint frame)
    {
        if (_hookOut is not { Released: null } hook)
        {
            return false;
        }

        uint released = Math.Max(frame, hook.Thrown);
        if (released - hook.Thrown <= s_flightFrames)
        {
            Power = Refunded(Power);
            foreach (uint known in _powerByFrame.Keys.Where(known => known >= released).ToList())
            {
                _powerByFrame[known] = Refunded(_powerByFrame[known]);
            }
        }

        _unpausedPower = Power;
        _hookOut = hook with { Released = released };
        return true;

        double Refunded(double power) => Math.Min(SnapHookParameters.PowerMaximum, power + data.Movement.SnapHookItem.ActivationCost);
    }

    /// <summary>
    /// The character's movement was done with the hook that is out: it is out no more, and the power recharged again from then
    /// on, which the frames since lack.
    /// </summary>
    /// <param name="frame">The input frame from which it was done with it.</param>
    /// <returns>Whether a hook was out.</returns>
    internal bool Finish(uint frame)
    {
        if (!CallBack(frame))
        {
            return false;
        }

        double power = _powerByFrame.GetValueOrDefault(frame, Power);
        foreach (uint known in _powerByFrame.Keys.Where(known => known > frame).Order().ToList())
        {
            power = Math.Min(SnapHookParameters.PowerMaximum, SnapHookThrow.RechargePower(power, PawnBlackboard.TickSeconds));
            _powerByFrame[known] = power;
        }

        Power = Math.Max(Power, power);
        _unpausedPower = Power;
        return true;
    }

    /// <summary>Gadget power another gadget takes a second while it is on, in place of the recharge; 0 for none.</summary>
    internal double Drain { get; set; }

    /// <summary>Takes the gadget power that switching a gadget on costs.</summary>
    /// <param name="cost">The power.</param>
    /// <param name="frame">The input frame.</param>
    internal void Spend(double cost, uint frame)
    {
        if (!double.IsFinite(cost) || cost <= 0)
        {
            return;
        }

        Power = Math.Max(0, Power - cost);
        _unpausedPower = Power;
        _powerByFrame[frame] = Power;
    }

    /// <summary>One frame of gadget power recharge, paused for a thrown hook from the pause time on or while a gadget drains power; or of <see cref="Drain"/>.</summary>
    internal void Recharge(uint frame, bool pauseRecharge = false)
    {
        if (Drain > 0)
        {
            Spend(Drain * PawnBlackboard.TickSeconds, frame);
            _powerByFrame.Remove(frame - 64);
            return;
        }

        if (!pauseRecharge)
        {
            _unpausedPower = Math.Min(SnapHookParameters.PowerMaximum, SnapHookThrow.RechargePower(_unpausedPower, PawnBlackboard.TickSeconds));
            if (_hookOut is not { Released: null } hook || frame < hook.Thrown + s_rechargePauseFrames)
            {
                Power = Math.Min(SnapHookParameters.PowerMaximum, SnapHookThrow.RechargePower(Power, PawnBlackboard.TickSeconds));
            }
        }

        _powerByFrame[frame] = Power;
        _powerByFrame.Remove(frame - 64);
    }

    /// <summary>
    /// Power on the frame before the client allowed the next use after a hook that held on: the first value of its
    /// recharge at or above the cost. Raid's recharge, which does not know when the hook stopped recharging, is ahead by
    /// whole frames of it; much further ahead, the hook was cleared after power was already back.
    /// </summary>
    private double PowerWhenUsableAgain(double unpaused)
    {
        const double Step = SnapHookParameters.PowerRechargePerSecond * PawnBlackboard.TickSeconds;
        double cost = data.Movement.SnapHookItem.ActivationCost;
        double excess = unpaused - cost;
        return excess < 0 ? cost : excess > Step * s_flightFrames ? unpaused : cost + (excess % Step);
    }
}
