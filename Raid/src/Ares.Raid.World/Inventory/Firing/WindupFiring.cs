using Ares.Structs.Game.Inventory;
using static Ares.Raid.World.Inventory.SimulationUnits;

namespace Ares.Raid.World.Inventory.Firing;

/// <summary>
/// A trigger that charges the firearm while it is held. Fired from the hip, the charge starts after a short windup, which
/// falls away in combat.
/// </summary>
/// <param name="windupSeconds">Time before the charge starts when not aiming.</param>
/// <param name="noWindupInCombat">Whether that time falls away in combat.</param>
internal abstract class WindupFiring(double windupSeconds, bool noWindupInCombat) : TriggerFiring
{
    /// <inheritdoc/>
    internal override void Press(in FiringTick tick)
    {
        ChargeProgress = 0;
        if (windupSeconds > 0 && !tick.Zoomed && !(noWindupInCombat && tick.InCombat))
        {
            tick.Gun.State = FirearmProtocol.ChargeEnterState;
            tick.Gun.SetTimer(tick.Frame, (long)Units(windupSeconds), beforeStep: false);
        }
        else
        {
            StartCharge(tick);
        }
    }

    /// <inheritdoc/>
    internal override void Update(in FiringTick tick)
    {
        switch (tick.Gun.State)
        {
            case not (FirearmProtocol.ChargeEnterState or FirearmProtocol.ChargeState):
                ChargeProgress = 0;
                break;
            case var _ when !tick.TriggerHeld || !tick.Loaded:
                if (!Release(tick))
                {
                    tick.Gun.Settle(tick.Frame);
                }

                ChargeProgress = 0;
                break;
            case FirearmProtocol.ChargeState:
                Charging(tick);
                break;
            case var _ when tick.Gun.Remaining(tick.Frame) == 0:
                StartCharge(tick);
                break;
        }
    }

    /// <summary>The charge starts: the windup ended, or there is none.</summary>
    private protected virtual void StartCharge(in FiringTick tick) => tick.Gun.State = FirearmProtocol.ChargeState;

    /// <summary>The trigger is held on a loaded firearm that charges.</summary>
    private protected abstract void Charging(in FiringTick tick);

    /// <summary>Follows a charge that runs on the firearm's timer and fires a shot when it ends.</summary>
    /// <param name="tick">The input frame.</param>
    /// <param name="seconds">Time the whole charge takes.</param>
    private protected void FireOnceCharged(in FiringTick tick, double seconds)
    {
        double left = tick.Gun.Remaining(tick.Frame);
        double total = double.IsFinite(seconds) && seconds > 0 ? Units(seconds) : 0;
        ChargeProgress = total > 0 ? Math.Clamp(1 - (left / total), 0, 1) : 1;
        if (left <= 0)
        {
            StartFire(tick);
        }
    }

    /// <summary>The trigger is released on a firearm that winds up or charges, or its magazine is empty.</summary>
    /// <returns>Whether the firearm goes on, for example with a shot; one that does not is idle.</returns>
    private protected virtual bool Release(in FiringTick tick) => false;
}
