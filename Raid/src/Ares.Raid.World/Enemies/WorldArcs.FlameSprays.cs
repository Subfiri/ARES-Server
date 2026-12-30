using System.Globalization;
using Ares.Common.Game.Enemies;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Enemies;

/// <summary>The players' sprays that burn the raid's ARCs.</summary>
public sealed partial class WorldArcs
{
    /// <summary>
    /// One application of a player's spray: the ARCs it reaches take its damage on the parts in it, the nearest most, and go into combat
    /// on who sprays. Of an ARC whose parts' places are not known all parts take the same.
    /// </summary>
    /// <param name="spray">The spray.</param>
    /// <param name="balls">What it looks for parts with, in the world.</param>
    /// <param name="origin">Where it comes from: the world must not stand between that point and the ARC.</param>
    /// <param name="from">The middle of who sprays, which the parts' distances count from.</param>
    /// <param name="by">Who sprays.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    internal void Burn(FlameSprayDefinition spray, IReadOnlyList<WorldBall> balls, Double3 origin, Double3 from, RoundShooter by, double now)
    {
        foreach (ArcBlastBody body in Bodies.ToArray())
        {
            ArcMotion motion = _motions[body.Index];
            if (motion.Health is not { Life: not ArcLife.Dead } health || SprayedShares(body, health, balls, origin, from) is not { } shares)
            {
                continue;
            }

            WorldArc arc = _arcs[body.Index];
            ArcDamageOutcome outcome = ArcExplosionRules.Damage(_damage, health.Model, health.Health, [new ArcAttackDamage(ArcDamageType.Thermal, spray.Burn.Damage)], shares);
            Apply(arc, motion, health, outcome, Pose(arc).Location, by.Pawn, now,
                string.Create(CultureInfo.InvariantCulture, $"in the flames of 0x{by.Pawn:x}: taken {outcome.TakenDamage:0.0}"), ArcDeathCause.Burned, ArcDamageType.Thermal,
                spray.TechnicalName);
            if (!by.Vanished)
            {
                Provoke(arc, by.Target, by.Location, now);
            }
        }
    }

    // The share each part of an ARC takes of a spray's damage, or null for an ARC it does not reach.
    private IReadOnlyList<double>? SprayedShares(ArcBlastBody body, ArcHealth health, IReadOnlyList<WorldBall> balls, Double3 origin, Double3 from)
    {
        if (body.Hull is not { } hull)
        {
            Double3 centre = Double3.From(body.Centre);
            return balls.Any(ball => (ball.Centre - centre).Length() < ball.Radius + body.Radius) && Blast?.Sees(origin, body) != false
                ? ArcExplosionRules.Sprayed(health.Health, FlameSprayDefinition.PartLogBase)
                : null;
        }

        HashSet<int> inside = [.. balls.SelectMany(ball => hull.Within(ball.Centre, ball.Radius)).Select(part => part.PartId)];
        if (inside.Count == 0)
        {
            return null;
        }

        double farthest = balls.Max(ball => (ball.Centre - from).Length() + ball.Radius);
        ArcHullPart[] parts = [.. hull.Within(from, farthest).Where(part => inside.Contains(part.PartId)).OrderBy(part => part.Distance).ThenBy(part => part.PartId)];
        return Blast is not { } blast || parts.Any(part => blast.Sees(origin, part.Point))
            ? ArcExplosionRules.Sprayed(health.Health, [.. parts.Select(part => part.PartId)], FlameSprayDefinition.PartLogBase)
            : null;
    }
}
