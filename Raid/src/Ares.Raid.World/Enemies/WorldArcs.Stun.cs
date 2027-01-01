using Ares.Raid.World.Enemies.Abilities;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies;

/// <summary>
/// The ARCs an electric shock stuns. One that flies has only a share of its thrusters' force and sinks; any other stands still.
/// Its abilities find every part broken: it starts nothing, and what runs is cut short, a charge, a call or the wind-up of a
/// self-destruct too. Only one in the air comes down first, and an explosion already set off goes off. It keeps noticing players.
/// </summary>
public sealed partial class WorldArcs
{
    /// <summary>Stuns an ARC. One that is stunned already stays so until the later of the two ends; a wreck is not stunned.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="until">Raid clock at which it is over, in seconds.</param>
    /// <param name="thrust">The share of their force its thrusters keep.</param>
    /// <returns>Whether it is stunned.</returns>
    public bool Stun(WorldArc arc, double until, double thrust)
    {
        ArgumentNullException.ThrowIfNull(arc);
        ArcMotion motion = _motions[arc.Index];
        if (_arcs[arc.Index].Destroyed || motion.Health is not { Life: not ArcLife.Dead })
        {
            return false;
        }

        if (!motion.Stunned)
        {
            ShowStun(arc, motion, _now ?? 0);
        }

        motion.StunnedUntil = Math.Max(motion.StunnedUntil, until);
        HitFlight(arc, motion)?.Thrust = thrust;
        return true;
    }

    /// <summary>Whether an ARC is stunned.</summary>
    /// <param name="arc">The ARC.</param>
    public bool IsStunned(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return _motions[arc.Index].Stunned;
    }

    // Ends an ARC's stun when it is over or the ARC died.
    private void Recover(WorldArc arc, ArcMotion motion, double now)
    {
        if (!motion.Stunned || (now < motion.StunnedUntil && !IsWreck(arc)))
        {
            return;
        }

        motion.StunnedUntil = double.NegativeInfinity;
        motion.Hit?.Thrust = 1;
        if (motion.FireLog.Stun is { } shown)
        {
            // Also the parts that broke meanwhile: clients show the shock on each until it is named free of it.
            motion.FireLog.Add(shown with { Time = now, Stunned = false });
        }
    }

    // Tells clients that the parts a stun shows on, as far as they are not broken, are stunned.
    private static void ShowStun(WorldArc arc, ArcMotion motion, double now)
    {
        if (motion.Health is not { } health)
        {
            return;
        }

        int[] parts = [.. health.Model.Parts.Where(part => health.Health[part.PartId] > 0 && ArcHealthService.ShowsStun(arc.Class, part)).Select(static part => part.PartId)];
        if (parts.Length > 0)
        {
            motion.FireLog.Add(new ArcPartStunMessage(now, parts, true));
        }
    }

    // What the abilities of an ARC know that is stunned or staggers: it fights no one, and no part they need works.
    private static ArcSituation HelplessIn(ArcMotion motion, ArcSituation situation) =>
        situation with { Stunned = true, Held = true, Health = motion.StunnedHealth, InCombat = false, Target = 0, TargetLocation = null };
}
