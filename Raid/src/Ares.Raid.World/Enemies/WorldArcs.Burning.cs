using System.Globalization;
using Ares.Common.Game.Enemies;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies;

/// <summary>
/// The ARCs that incendiary rounds and the fires of raiders set on fire. An ARC has one burn at a time, on the parts hit last:
/// another round or flame keeps it going and leaves its rhythm as it is. Each execution deals thermal damage to those parts, or to
/// what they sat on once they are broken, through the parts' resistance and with what they pass on.
/// </summary>
public sealed partial class WorldArcs
{
    // What a rounded sum of periods may miss an execution or the end by, in seconds.
    private const double BurnTolerance = 1e-6;

    /// <summary>A projectile sets an ARC on fire. A wreck and a bone of no part do not burn.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="bone">The bone the hit names.</param>
    /// <param name="effect">The burn.</param>
    /// <param name="instigator">Network id of the shooter's pawn, 0 when unknown.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="item">Technical name of the item that fired it; null when unknown.</param>
    /// <returns>Whether it burns.</returns>
    public bool Ignite(WorldArc arc, string bone, BurningEffect effect, uint instigator, double now, string? item = null)
    {
        ArgumentNullException.ThrowIfNull(arc);
        ArgumentNullException.ThrowIfNull(bone);
        ArgumentNullException.ThrowIfNull(effect);
        ArcMotion motion = _motions[arc.Index];
        if (_arcs[arc.Index].Destroyed || motion.Health is not { Life: not ArcLife.Dead } health
            || ArcDamageCalculator.HitPart(health.Model, bone) is not { } part)
        {
            return false;
        }

        SetAlight(motion, new Dictionary<int, double> { [part.PartId] = 1 }, effect, instigator, now, item);
        return true;
    }

    // Sets parts of an ARC on fire, each with its share of the burn, or keeps the ARC burning.
    private static void SetAlight(ArcMotion motion, IReadOnlyDictionary<int, double> shares, BurningEffect effect, uint instigator, double now, string? item, long itemUseId = 0) =>
        motion.Burn = new ArcBurn(effect, shares, instigator, motion.Burn?.NextAt ?? now + effect.Definition.Period,
            now + (effect.Definition.Duration ?? double.PositiveInfinity), item, itemUseId);

    // The burning ARCs take their damage up to now, the one at a burn's end included.
    private void BurnOn(double now)
    {
        for (int index = 0; index < _arcs.Count; index++)
        {
            ArcMotion motion = _motions[index];
            while (motion.Burn is { } burn)
            {
                if (_arcs[index].Destroyed || motion.Health is not { Life: not ArcLife.Dead } health || burn.NextAt > burn.EndsAt + BurnTolerance)
                {
                    motion.Burn = null;
                    break;
                }

                if (burn.NextAt > now + BurnTolerance)
                {
                    break;
                }

                motion.Burn = burn with { NextAt = burn.NextAt + burn.Effect.Definition.Period };
                Scorch(_arcs[index], motion, health, _damage, burn);
            }
        }
    }

    // One execution of a burn.
    private void Scorch(WorldArc arc, ArcMotion motion, ArcHealth health, ArcDamageRules rules, ArcBurn burn)
    {
        double[] shares = new double[health.Model.Parts.Count];
        SortedSet<int> burning = [];
        foreach ((int part, double share) in burn.Shares)
        {
            int standing = StandingPart(health, part);
            shares[standing] += share;
            burning.Add(standing);
        }

        ArcDamageOutcome outcome = ArcExplosionRules.Damage(rules, health.Model, health.Health, [new ArcAttackDamage(ArcDamageType.Thermal, burn.Effect.Damage)], shares);
        Apply(arc, motion, health, outcome, Pose(arc).Location, burn.Instigator, burn.NextAt,
            string.Create(CultureInfo.InvariantCulture, $"burned by 0x{burn.Instigator:x} part {string.Join(',', burning)}: taken {outcome.TakenDamage:0.0}"), ArcDeathCause.Burned, ArcDamageType.Thermal, burn.Item, burn.ItemUseId);
    }

    // A burn an ARC has: the share each part takes of it, who set it on fire, when it next deals its damage, when it ends and the item it is from.
    private sealed record ArcBurn(BurningEffect Effect, IReadOnlyDictionary<int, double> Shares, uint Instigator, double NextAt, double EndsAt, string? Item, long ItemUseId = 0);
}
