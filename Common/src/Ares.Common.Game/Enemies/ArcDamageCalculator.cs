using Ares.Common.Game.Inventory;
using Ares.Structs.Core.Assets;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;

namespace Ares.Common.Game.Enemies;

/// <summary>
/// Works out what damage does to an ARC's parts, as the game's damage execution and part attribute set do, without
/// keeping any state: callers pass the parts' current health (by part id; a broken part has zero) and apply the outcome.
/// A bullet damages the part it hits after the part's resistance (armor piercing and weak spot multipliers applied) and
/// passes the damage it took on to the frame and the part's parent by the part's propagation shares; each part's health
/// drops by the damage, clamped at zero, and an indestructible part keeps a sliver. A broken part counts for its health
/// group, and a group whose broken share reaches its destruction level breaks with its direct subgroups and damages the frame
/// by its destruction damage.
/// </summary>
public static class ArcDamageCalculator
{
    /// <summary>Damage below this is no damage.</summary>
    private const double Epsilon = 1e-8;

    /// <summary>Health an indestructible part keeps when damage would break it.</summary>
    private const double IndestructibleHealth = 0.0001;

    /// <summary>Shortest distance the falloff curve is read at, in centimetres.</summary>
    private const double MinFalloffDistance = 1;

    /// <summary>The health of every part of a fresh ARC, by part id.</summary>
    public static double[] FullHealth(ArcDamageModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return [.. model.Parts.Select(part => part.MaxHealth)];
    }

    /// <summary>The part whose bone a hit names, or null when no part has that bone.</summary>
    public static ArcDamagePart? PartOfBone(ArcDamageModel model, string bone)
    {
        ArgumentNullException.ThrowIfNull(model);
        return model.Parts.FirstOrDefault(part => part.Bone.Equals(bone, StringComparison.Ordinal));
    }

    /// <summary>The part a hit on a bone lands on: that bone's, or the only one of an ARC that has a single part, whatever the hit names.</summary>
    public static ArcDamagePart? HitPart(ArcDamageModel model, string bone) =>
        PartOfBone(model, bone) ?? (model.Parts.Count == 1 ? model.Parts[0] : null);

    /// <summary>
    /// The damage multiplier of <paramref name="shot"/> at <paramref name="distance"/> centimetres: its falloff curve's at
    /// that distance with the gun's modifier (1 cm at least), clamped from 0 to <see cref="ArcDamageRules.MaxFalloff"/>; a
    /// multiplier below 1 takes the gun's modifier of it, clamped from 0 to 1. It is 1 without a curve.
    /// </summary>
    public static double Falloff(ArcDamageRules rules, ShotDamage shot, double distance)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(shot);
        double rawDistance = shot.Modifiers.Apply(WeaponStat.FalloffDistance, distance);
        double at = double.IsFinite(rawDistance) ? Math.Max(MinFalloffDistance, rawDistance) : MinFalloffDistance;
        double falloff = Math.Clamp(Evaluate(shot.Damage.Falloff, at, 1), 0, rules.MaxFalloff);
        return falloff < 1 ? Math.Clamp(shot.Modifiers.Apply(WeaponStat.FalloffDamageMultiplier, falloff), 0, 1) : falloff;
    }

    /// <summary>
    /// A float curve's value at <paramref name="time"/>: the first key's value before it, the last key's after it, else
    /// as the earlier key of the segment interpolates; <paramref name="fallback"/> without keys.
    /// </summary>
    public static double Evaluate(IReadOnlyList<FloatCurveKey> keys, double time, double fallback) => FloatCurve.Evaluate(keys, time, fallback);

    /// <summary>
    /// The collision class of a collision whose impulse per kilogram of the ARC is <paramref name="impulsePerMass"/>: the
    /// class with the highest threshold below it, or null when it is below every threshold.
    /// </summary>
    public static ArcCollisionClass? CollisionClass(ArcDamageModel model, double impulsePerMass)
    {
        ArgumentNullException.ThrowIfNull(model);
        return model.Collisions.LastOrDefault(collision => impulsePerMass > collision.Threshold);
    }

    /// <summary>What a projectile that does <paramref name="shot"/>, fired from <paramref name="distance"/> centimetres, does when it hits part <paramref name="partId"/>.</summary>
    /// <param name="rules">The damage rules.</param>
    /// <param name="model">The ARC's damage model.</param>
    /// <param name="health">The current health of every part, by part id.</param>
    /// <param name="partId">The part the bullet hit.</param>
    /// <param name="shot">What the projectile does.</param>
    /// <param name="distance">Distance from the shooter, in centimetres.</param>
    /// <returns>The outcome; <see cref="ArcDamageOutcome.None"/> when the part or the frame is already broken.</returns>
    public static ArcDamageOutcome Shoot(ArcDamageRules rules, ArcDamageModel model, IReadOnlyList<double> health, int partId, ShotDamage shot, double distance)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(shot);
        Application application = new(model, health);
        ArgumentOutOfRangeException.ThrowIfNegative(partId);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(partId, model.Parts.Count);
        if (health[model.FramePartId] <= 0 || health[partId] <= 0)
        {
            return ArcDamageOutcome.None;
        }

        ArcDamagePart part = model.Parts[partId];
        double resistance = rules.Resistance(part.ResistanceGroup, ArcDamageType.Blunt);
        double multiplier = 1;
        switch (part.ResistanceGroup)
        {
            case ArcResistanceGroup.Armor:
                resistance = Math.Clamp(1 - (shot.Damage.AiArmorMultiplier * (1 - resistance)), 0, 1);
                break;
            case ArcResistanceGroup.WeakPoint or ArcResistanceGroup.Critical:
                multiplier *= shot.Damage.AiWeakSpotMultiplier;
                break;
        }

        double baseDamage = shot.Damage.Physical * Falloff(rules, shot, distance);
        if (!double.IsFinite(baseDamage) || baseDamage <= 0)
        {
            return ArcDamageOutcome.None;
        }

        double raw = baseDamage * multiplier;
        double taken = Math.Max(0, raw) * (1 - resistance);
        if (!double.IsFinite(raw) || raw <= 0 || !double.IsFinite(taken))
        {
            return ArcDamageOutcome.None;
        }

        ArcDamageSeverity severity = Severity(rules, part, taken, raw);
        (double frameShare, double parentShare, int parent) = HitPropagation(rules, model, part, shot);
        application.Inflict(partId, taken, severity, propagated: false);
        application.Inflict(model.FramePartId, taken * frameShare, ArcDamageSeverity.Normal, propagated: true);
        if (parent >= 0)
        {
            application.Inflict(parent, taken * parentShare, ArcDamageSeverity.Normal, propagated: true);
        }

        return application.Outcome(raw, taken, severity);
    }

    /// <summary>
    /// What <paramref name="damage"/> straight to the frame does (a collision): no resistance and
    /// nothing passed on; a broken frame breaks its health group.
    /// </summary>
    /// <param name="model">The ARC's damage model.</param>
    /// <param name="health">The current health of every part, by part id.</param>
    /// <param name="damage">The damage.</param>
    /// <returns>The outcome; <see cref="ArcDamageOutcome.None"/> when the frame is already broken.</returns>
    public static ArcDamageOutcome DamageFrame(ArcDamageModel model, IReadOnlyList<double> health, double damage)
    {
        Application application = new(model, health);
        if (health[model.FramePartId] <= 0 || !double.IsFinite(damage) || !(damage > 0))
        {
            return ArcDamageOutcome.None;
        }

        application.Inflict(model.FramePartId, damage, ArcDamageSeverity.Normal, propagated: false);
        return application.Outcome(damage, damage, ArcDamageSeverity.Normal);
    }

    /// <summary>
    /// What breaking part <paramref name="partId"/> outright does (an operator's command or a self-destruct): it drops to
    /// zero whatever its immunity, as one destroying change of all its health, nothing passed on, and it counts for its
    /// health group like any broken part (a broken frame breaks the whole ARC).
    /// </summary>
    /// <param name="model">The ARC's damage model.</param>
    /// <param name="health">The current health of every part, by part id.</param>
    /// <param name="partId">The part to break.</param>
    /// <returns>The outcome; <see cref="ArcDamageOutcome.None"/> when the part is already broken.</returns>
    public static ArcDamageOutcome DestroyPart(ArcDamageModel model, IReadOnlyList<double> health, int partId)
    {
        Application application = new(model, health);
        ArgumentOutOfRangeException.ThrowIfNegative(partId);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(partId, model.Parts.Count);
        double before = health[partId];
        if (before <= 0)
        {
            return ArcDamageOutcome.None;
        }

        application.Destroy(partId);
        return application.Outcome(before, before, ArcDamageSeverity.Normal);
    }

    /// <summary>
    /// Effective when the part took more than the raw damage, ineffective when it took at most
    /// <see cref="ArcDamageRules.IneffectiveShare"/> of it, else normal; the critical variant on a core or weak point that took damage.
    /// </summary>
    private static ArcDamageSeverity Severity(ArcDamageRules rules, ArcDamagePart part, double taken, double raw)
    {
        bool critical = part.Critical && taken > 0;
        if (taken > raw)
        {
            return critical ? ArcDamageSeverity.EffectiveCritical : ArcDamageSeverity.Effective;
        }

        if (taken <= raw * rules.IneffectiveShare)
        {
            return critical ? ArcDamageSeverity.IneffectiveCritical : ArcDamageSeverity.Ineffective;
        }

        return critical ? ArcDamageSeverity.Critical : ArcDamageSeverity.Normal;
    }

    /// <summary>
    /// The shares of a hit part's damage passed to the frame and to its parent, and that parent (-1 when none): the frame
    /// passes nothing; a part hanging from the frame passes both shares to the frame (at most all of it); a deeper part
    /// keeps them. An armor part hit by a firearm passes the firearm's armor propagation (at most 1) wherever its share is
    /// not zero.
    /// </summary>
    private static (double Frame, double Parent, int ParentPartId) HitPropagation(ArcDamageRules rules, ArcDamageModel model, ArcDamagePart part, ShotDamage shot)
    {
        if (part.PartId == model.FramePartId)
        {
            return (0, 0, -1);
        }

        ArcPropagation shares = rules.PropagationOf(part.ResistanceGroup, part.PreferParent);
        int parent = part.ParentPartId >= 0 ? part.ParentPartId : model.FramePartId;
        (double frame, double toParent) = parent == model.FramePartId ? (Math.Min(shares.Frame + shares.Parent, 1), 0) : (shares.Frame, shares.Parent);
        int parentPartId = parent == model.FramePartId ? -1 : parent;
        if (part.ResistanceGroup != ArcResistanceGroup.Armor)
        {
            return (frame, toParent, parentPartId);
        }

        double armor = Math.Min(shot.Damage.AiArmorPropagation, 1);
        return (frame <= 0 ? 0 : armor, toParent <= 0 ? 0 : armor, parentPartId);
    }

    /// <summary>The working health of one hit: the parts' health, which health groups are broken, and the changes so far.</summary>
    private sealed class Application
    {
        private readonly ArcDamageModel _model;
        private readonly double[] _health;
        private readonly int[] _groupOf;
        private readonly bool[] _groupBroken;
        private readonly double _frameHealth;
        private readonly List<ArcPartChange> _changes = [];

        /// <summary>
        /// Starts from <paramref name="health"/>. A part counts for the last group that matches it (the base group's parts
        /// first); a group counts as broken when it has parts and all are broken.
        /// </summary>
        public Application(ArcDamageModel model, IReadOnlyList<double> health)
        {
            ArgumentNullException.ThrowIfNull(model);
            ArgumentNullException.ThrowIfNull(health);
            if (health.Count != model.Parts.Count)
            {
                throw new ArgumentException($"{model.ArcClass} has {model.Parts.Count} parts, but {health.Count} health values were given", nameof(health));
            }

            _model = model;
            _health = [.. health];
            _frameHealth = _health[model.FramePartId];
            _groupOf = [.. Enumerable.Repeat(-1, model.Parts.Count)];
            for (int group = 0; group < model.HealthGroups.Count; group++)
            {
                foreach (int part in model.HealthGroups[group].PartIds)
                {
                    _groupOf[part] = group;
                }
            }

            _groupBroken = [.. model.HealthGroups.Select(group => group.PartIds.Count > 0 && group.PartIds.All(part => _health[part] <= 0))];
        }

        /// <summary>Takes <paramref name="taken"/> from a standing part's health; nothing below <see cref="Epsilon"/> or on a broken part.</summary>
        public void Inflict(int partId, double taken, ArcDamageSeverity severity, bool propagated)
        {
            double before = _health[partId];
            if (!(Math.Abs(taken) > Epsilon) || before <= 0)
            {
                return;
            }

            ArcDamagePart part = _model.Parts[partId];
            double after = Math.Clamp(before - taken, 0, part.MaxHealth);
            if (after < Epsilon)
            {
                after = part.Indestructible ? IndestructibleHealth : 0;
            }

            _health[partId] = after;
            bool broken = after <= 0;
            _changes.Add(new ArcPartChange(partId, after, after - before, taken, broken ? ArcDamageReason.Destroyed : ArcDamageReason.Damaged, severity, propagated));
            if (broken)
            {
                Broke(partId);
            }
        }

        /// <summary>Breaks a standing part outright, whatever its immunity: one destroying change of all its health.</summary>
        public void Destroy(int partId)
        {
            double before = _health[partId];
            _health[partId] = 0;
            _changes.Add(new ArcPartChange(partId, 0, -before, before, ArcDamageReason.Destroyed, ArcDamageSeverity.Normal, Propagated: false));
            Broke(partId);
        }

        public ArcDamageOutcome Outcome(double raw, double taken, ArcDamageSeverity severity) =>
            new(raw, taken, severity, [.. _changes], _frameHealth > 0 && _health[_model.FramePartId] <= 0);

        /// <summary>Counts a broken part for its group; a group that reaches its level breaks with its direct subgroups.</summary>
        private void Broke(int partId)
        {
            int groupId = _groupOf[partId];
            if (groupId < 0 || _groupBroken[groupId])
            {
                return;
            }

            ArcHealthGroup group = _model.HealthGroups[groupId];
            int counted = group.PartIds.Count(part => _groupOf[part] == groupId && _health[part] <= 0);
            if ((double)counted / Math.Max(1, group.PartIds.Count) < group.DestructionMaxLevel)
            {
                return;
            }

            List<int> parts = [.. group.PartIds];
            for (int child = 0; child < _model.HealthGroups.Count; child++)
            {
                if (child == groupId || _model.HealthGroups[child].ParentGroupId != groupId || _groupBroken[child])
                {
                    continue;
                }

                parts.AddRange(_model.HealthGroups[child].PartIds);
                _groupBroken[child] = true;
            }

            _groupBroken[groupId] = true;
            foreach (int part in parts)
            {
                double before = _health[part];
                if (before <= 0)
                {
                    continue;
                }

                _health[part] = 0;
                _changes.Add(new ArcPartChange(part, 0, -before, 0, ArcDamageReason.GroupDestroyed, ArcDamageSeverity.Normal, Propagated: true));
                Broke(part);
            }

            Inflict(_model.FramePartId, group.DestructionDamage, ArcDamageSeverity.Normal, propagated: true);
        }
    }
}
