using Ares.Structs.Game.Inventory;
using static Ares.Raid.World.Inventory.SimulationUnits;

namespace Ares.Raid.World.Inventory.Firing;

/// <summary>
/// A plain trigger: a press fires a single, burst, automatic or bolt-action shot at once. The kinds that charge first
/// fire their shots through it.
/// </summary>
internal class TriggerFiring : FirearmFiring
{
    /// <summary>Most shots the weapon state counts in a row (<c>ConsecutiveShots</c> is a byte).</summary>
    private const int MaximumConsecutiveShots = byte.MaxValue;

    /// <inheritdoc/>
    internal override void Press(in FiringTick tick) => StartFire(tick);

    /// <summary>
    /// A burst fires its next shot until it has fired its size, then waits its cooldown; an automatic gun fires while the
    /// trigger is held; a bolt-action gun waits for its bolt cycle; any gun is idle once empty, broken or released.
    /// </summary>
    internal override void Continue(in FiringTick tick)
    {
        HeldFirearm gun = tick.Gun;
        FiringMode mode = tick.Stats.FiringMode;
        bool ready = tick is { Broken: false, Loaded: true };
        bool more = ready && mode switch
        {
            FiringMode.Burst => gun.ConsecutiveShots < gun.BurstSize,
            FiringMode.Auto => tick.TriggerHeld,
            _ => false,
        };
        switch (mode)
        {
            case var _ when more:
                Shoot(tick);
                break;
            case FiringMode.Burst when ready:
                gun.State = WeaponProtocol.IdleState;
                gun.SetTimer(tick.Frame, (long)Units(NonNegativeFinite(tick.Stats.CooldownSeconds)), beforeStep: false);
                break;
            case FiringMode.BoltAction when !tick.Broken:
                gun.State = FirearmProtocol.WaitForBoltActionState;
                gun.SetTimer(tick.Frame, 0, beforeStep: false);
                break;
            default:
                gun.State = WeaponProtocol.IdleState;
                break;
        }
    }

    /// <summary>
    /// Starts firing unless the last shot's cooldown still runs: the burst count restarts and the first shot goes. A
    /// bolt-action gun then waits for its bolt cycle.
    /// </summary>
    private protected void StartFire(in FiringTick tick)
    {
        HeldFirearm gun = tick.Gun;
        if (gun.FireCooldown(tick.Frame) > 0)
        {
            return;
        }

        gun.State = WeaponProtocol.FiringState;
        gun.ConsecutiveShots = 0;
        gun.BurstSize = tick.Stats.BurstSize;
        Shoot(tick);
        if (tick.Stats.FiringMode != FiringMode.BoltAction)
        {
            return;
        }

        gun.State = FirearmProtocol.WaitForBoltActionState;
        gun.SetTimer(tick.Frame, 0, beforeStep: false);
    }

    /// <summary>
    /// One shot: it spends a round and adds the time between shots to what is left of the gun's timer, which also sets the
    /// fire cooldown (a bolt-action gun's cooldown is its bolt cycle).
    /// </summary>
    private protected virtual void Shoot(in FiringTick tick)
    {
        HeldFirearm gun = tick.Gun;
        double interval = double.IsFinite(tick.Stats.FireRate) && tick.Stats.FireRate > 0 ? 60 / tick.Stats.FireRate : 0;
        long left = gun.Carry(tick.Frame) + (long)Units(interval);
        gun.SetTimer(tick.Frame, left, beforeStep: false);
        gun.FireCooldownFrom = tick.Frame;
        gun.FireCooldownUnits = tick.Stats.FiringMode == FiringMode.BoltAction
            ? Units(NonNegativeFinite(tick.Stats.CooldownSeconds))
            : (ulong)Math.Max(0, left);
        gun.Shots++;
        gun.ConsecutiveShots = Math.Min(MaximumConsecutiveShots, gun.ConsecutiveShots + 1);
        gun.State = WeaponProtocol.FiringState;
        tick.Magazine.Fired(tick, Charge(tick.Frame));
    }

    /// <summary>The charge a shot is fired with, 0 to 1 (<see cref="Common.Game.Inventory.ShotDamage.At"/>).</summary>
    private protected virtual double Charge(uint frame) => ChargeProgress;

    private static double NonNegativeFinite(double seconds) => double.IsFinite(seconds) && seconds > 0 ? seconds : 0;
}
