using Ares.Common.Game.Players;
using Ares.Common.GameData;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Common.Game.Enemies;

/// <summary>
/// Works out what an ARC's explosion does to whom it reaches, without keeping any state. A blast reaches whatever its
/// sphere touches and deals its damage times a share, which falls off with the distance from its centre. A player takes it
/// as area damage. An ARC takes it on each part it reaches, less the part's resistance; what the parts pass on is added up
/// and dealt after that. The ARC that blew up breaks its own parts outright.
/// </summary>
public static class ArcExplosionRules
{
    /// <summary>
    /// The share of a blast's damage a body takes: none when the sphere does not touch it, else what the falloff curve gives
    /// for the distance to the body's centre. A body whose centre lies outside the sphere takes the curve's last value.
    /// </summary>
    /// <param name="area">The blast's sphere.</param>
    /// <param name="nearest">Distance from the blast to the nearest point of the body, in centimetres.</param>
    /// <param name="centre">Distance from the blast to the body's centre, in centimetres.</param>
    /// <returns>The share, 0 to 1.</returns>
    public static double Share(BlastArea area, double nearest, double centre)
    {
        ArgumentNullException.ThrowIfNull(area);
        if (!(nearest <= area.Radius) || !(area.Radius > 0))
        {
            return 0;
        }

        double distance = Math.Clamp(centre / area.Radius, 0, 1);
        return Math.Clamp(ArcDamageCalculator.Evaluate(area.Falloff, distance, 1 - distance), 0, 1);
    }

    /// <summary>The hit a player takes from a blast: area damage that names no bone.</summary>
    /// <param name="explosion">The explosion.</param>
    /// <param name="share">The share of its damage the player takes (see <see cref="Share"/>).</param>
    /// <returns>The hit, or null when it deals no damage.</returns>
    public static PlayerHit? PlayerHit(ArcExplosion explosion, double share)
    {
        ArgumentNullException.ThrowIfNull(explosion);
        if (!double.IsFinite(share) || share <= 0)
        {
            return null;
        }

        PlayerDamagePart[] damage = [.. explosion.Damage.Select(damage => new PlayerDamagePart(damage.Type, damage.Amount * share)).Where(damage => double.IsFinite(damage.Amount) && damage.Amount > 0)];
        return damage.Length > 0 ? new PlayerHit(damage, Zone: null) : null;
    }

    /// <summary>Whether enough of the explosion's parts are unbroken for the capability to work; damage that leaves them whole does not matter.</summary>
    /// <param name="explosion">The explosion.</param>
    /// <param name="health">The current health of every part, by part id.</param>
    /// <returns>True when it can start and go on.</returns>
    public static bool Works(ArcExplosion explosion, IReadOnlyList<double> health)
    {
        ArgumentNullException.ThrowIfNull(explosion);
        return ArcCapabilityRules.Works(explosion.PartIds, explosion.RequiredIntactness, health);
    }

    /// <summary>
    /// Spreads a blast's share over the parts of an ARC it reaches, for a blast that is only known to reach the ARC as a
    /// whole: every unbroken part takes the same, and together they take the share once.
    /// </summary>
    /// <param name="health">The current health of every part, by part id.</param>
    /// <param name="share">The share of the blast's damage the ARC takes (see <see cref="Share"/>).</param>
    /// <returns>The share each part takes, by part id.</returns>
    public static IReadOnlyList<double> Spread(IReadOnlyList<double> health, double share)
    {
        ArgumentNullException.ThrowIfNull(health);
        int unbroken = health.Count(part => part > 0);
        return [.. health.Select(part => part > 0 ? share / unbroken : 0)];
    }

    /// <summary>
    /// The shares the parts of an ARC take of a round that explodes on it. Every unbroken part of an ARC the blast covers
    /// takes the whole share. Which parts of a larger one lie in its reach is not known: its frame takes
    /// <see cref="ArcDamageRules.LargeArcBlastShare"/> of the share for them all.
    /// </summary>
    /// <param name="rules">The damage rules.</param>
    /// <param name="model">The ARC's damage model.</param>
    /// <param name="health">The current health of every part, by part id.</param>
    /// <param name="share">The share of the blast's damage for the ARC's distance (see <see cref="Share"/>).</param>
    /// <param name="covered">Whether the blast covers the whole ARC.</param>
    /// <returns>The share each part takes, by part id.</returns>
    public static IReadOnlyList<double> Reached(ArcDamageRules rules, ArcDamageModel model, IReadOnlyList<double> health, double share, bool covered)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(health);
        return [.. health.Select((left, part) => left <= 0 ? 0 : covered ? share : part == model.FramePartId ? share * rules.LargeArcBlastShare : 0)];
    }

    /// <summary>The shares the parts of an ARC larger than the blast take of a round that explodes on one of them: that part takes the whole share.</summary>
    /// <param name="health">The current health of every part, by part id.</param>
    /// <param name="partId">The part the round hit.</param>
    /// <param name="share">The share of the blast's damage for the ARC's distance (see <see cref="Share"/>).</param>
    /// <returns>The share each part takes, by part id.</returns>
    public static IReadOnlyList<double> Struck(IReadOnlyList<double> health, int partId, double share)
    {
        ArgumentNullException.ThrowIfNull(health);
        return [.. health.Select((left, part) => part == partId && left > 0 ? share : 0)];
    }

    /// <summary>
    /// The shares the parts of an ARC with known part places take of an explosion: each unbroken part the blast reaches takes the
    /// share for its distance from the explosion (<see cref="Share"/>), and parts outside the blast take none.
    /// </summary>
    /// <param name="area">The blast's sphere and falloff.</param>
    /// <param name="health">The current health of every part, by part id.</param>
    /// <param name="reached">The parts the blast reaches and how far each is from its centre, in centimetres.</param>
    /// <returns>The share each part takes, by part id.</returns>
    public static IReadOnlyList<double> ReachedParts(BlastArea area, IReadOnlyList<double> health, IEnumerable<(int PartId, double Distance)> reached)
    {
        ArgumentNullException.ThrowIfNull(area);
        ArgumentNullException.ThrowIfNull(health);
        ArgumentNullException.ThrowIfNull(reached);
        double[] shares = new double[health.Count];
        foreach ((int partId, double distance) in reached)
        {
            if ((uint)partId >= (uint)health.Count || health[partId] <= 0)
            {
                continue;
            }

            double share = Share(area, distance, distance);
            if (share > shares[partId])
            {
                shares[partId] = share;
            }
        }

        return shares;
    }

    // The most parts of an ARC one application of a spray reaches.
    private const int MostSprayedParts = 25;

    /// <summary>
    /// The shares the parts of an ARC take of a spray that reaches them: together the more the more there are, by a logarithm, and the
    /// nearest three times as much as the farthest, but none more than the whole damage. Of very many only the nearest take any.
    /// </summary>
    /// <param name="health">The current health of every part, by part id.</param>
    /// <param name="parts">The parts it reaches, nearest first.</param>
    /// <param name="logBase">The base of the logarithm.</param>
    /// <returns>The share each part takes, by part id.</returns>
    public static IReadOnlyList<double> Sprayed(IReadOnlyList<double> health, IReadOnlyList<int> parts, double logBase)
    {
        ArgumentNullException.ThrowIfNull(health);
        ArgumentNullException.ThrowIfNull(parts);
        int[] reached = [.. parts.Where(part => health[part] > 0).Take(MostSprayedParts)];
        double each = SprayedEach(reached.Length, logBase);
        double[] shares = new double[health.Count];
        for (int place = 0; place < reached.Length; place++)
        {
            shares[reached[place]] = Math.Min(each * (1.5 - (place / Math.Max(reached.Length - 1.0, 1))), 1);
        }

        return shares;
    }

    /// <summary>
    /// The shares the parts of an ARC take of a spray when it is not known where they are: every unbroken part the same, together as much
    /// as if it reached them all.
    /// </summary>
    /// <param name="health">The current health of every part, by part id.</param>
    /// <param name="logBase">The base of the logarithm.</param>
    /// <returns>The share each part takes, by part id.</returns>
    public static IReadOnlyList<double> Sprayed(IReadOnlyList<double> health, double logBase)
    {
        ArgumentNullException.ThrowIfNull(health);
        int unbroken = health.Count(part => part > 0);
        int reached = Math.Min(unbroken, MostSprayedParts);
        return [.. health.Select(part => part > 0 ? SprayedEach(reached, logBase) * reached / unbroken : 0)];
    }

    // What a part takes on average of a spray that reaches this many.
    private static double SprayedEach(int parts, double logBase) => parts == 0 ? 0 : (Math.Log(parts, logBase) + 1) / parts;

    /// <summary>What a blast does to an ARC in its reach.</summary>
    /// <param name="rules">The damage rules.</param>
    /// <param name="model">The ARC's damage model.</param>
    /// <param name="health">The current health of every part, by part id.</param>
    /// <param name="damage">The damage of each type at the full share.</param>
    /// <param name="shares">The share each part takes, by part id; 0 for a part the blast does not reach.</param>
    /// <returns>
    /// The outcome: the parts' own changes in part order, then what they passed on; <see cref="ArcDamageOutcome.None"/> when
    /// the frame is already broken.
    /// </returns>
    /// <exception cref="ArgumentException"><paramref name="health"/> or <paramref name="shares"/> does not have a value for each part.</exception>
    public static ArcDamageOutcome Damage(ArcDamageRules rules, ArcDamageModel model, IReadOnlyList<double> health, IReadOnlyList<ArcAttackDamage> damage,
        IReadOnlyList<double> shares)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(health);
        ArgumentNullException.ThrowIfNull(damage);
        ArgumentNullException.ThrowIfNull(shares);
        if (health.Count != model.Parts.Count || shares.Count != model.Parts.Count)
        {
            throw new ArgumentException($"{model.ArcClass} has {model.Parts.Count} parts, but {health.Count} health values and {shares.Count} shares were given", nameof(shares));
        }

        if (health[model.FramePartId] <= 0)
        {
            return ArcDamageOutcome.None;
        }

        double[] current = [.. health];
        double[] passed = new double[current.Length];
        List<ArcPartChange> changes = [];
        (double raw, double taken) = (0, 0);
        foreach (ArcDamagePart part in model.Parts.Where(part => double.IsFinite(shares[part.PartId]) && shares[part.PartId] > 0 && health[part.PartId] > 0))
        {
            double own = damage.Sum(dealt => dealt.Amount * shares[part.PartId] * (1 - rules.Resistance(part.ResistanceGroup, dealt.Type)));
            if (!double.IsFinite(own))
            {
                continue;
            }

            raw += damage.Sum(dealt => dealt.Amount) * shares[part.PartId];
            taken += own;
            Inflict(model, current, part.PartId, own, propagated: false, changes);
            PassOn(rules, model, part, own, passed);
        }

        for (int part = 0; part < passed.Length; part++)
        {
            Inflict(model, current, part, passed[part], propagated: true, changes);
        }

        return new ArcDamageOutcome(raw, taken, ArcDamageSeverity.Normal, changes, current[model.FramePartId] <= 0);
    }

    /// <summary>
    /// What its own explosion does to an ARC once it has dealt its damage: the parts it names break outright and, when the
    /// frame is among them, so do the parts of the base health group. The ARC itself is the instigator of these changes, and
    /// they count as no damage.
    /// </summary>
    /// <param name="explosion">The explosion.</param>
    /// <param name="model">The ARC's damage model.</param>
    /// <param name="health">The current health of every part, by part id.</param>
    /// <returns>The outcome; <see cref="ArcDamageOutcome.None"/> when every part it names is already broken.</returns>
    public static ArcDamageOutcome SelfDestruct(ArcExplosion explosion, ArcDamageModel model, IReadOnlyList<double> health)
    {
        ArgumentNullException.ThrowIfNull(explosion);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(health);
        double[] current = [.. health];
        List<ArcPartChange> changes = [];
        bool frame = explosion.DestroyedPartIds.Contains(model.FramePartId);
        foreach (int named in explosion.DestroyedPartIds.Concat(frame ? model.HealthGroups[0].PartIds : []))
        {
            ArcDamageOutcome broken = ArcDamageCalculator.DestroyPart(model, current, named);
            broken.ApplyTo(current);
            changes.AddRange(broken.Changes.Select(change => change.PartId == named
                ? change with { Change = 0, Taken = 0, Reason = ArcDamageReason.ChainDestroyed }
                : change));
        }

        return changes.Count == 0 ? ArcDamageOutcome.None
            : new ArcDamageOutcome(0, 0, ArcDamageSeverity.Normal, changes, health[model.FramePartId] > 0 && current[model.FramePartId] <= 0);
    }

    // Damage to one part, which the frame's own damage rule gives: no resistance and nothing passed on.
    private static void Inflict(ArcDamageModel model, double[] health, int part, double taken, bool propagated, List<ArcPartChange> changes)
    {
        ArcDamageOutcome outcome = ArcDamageCalculator.DamageFrame(model with { FramePartId = part }, health, taken);
        outcome.ApplyTo(health);
        changes.AddRange(outcome.Changes.Select(change => propagated ? change with { Propagated = true } : change));
    }

    // Adds what a part passes on of the damage it took: to the frame and to its parent, or both shares (at most all of it) to
    // the frame when the part hangs from it. The frame passes nothing.
    private static void PassOn(ArcDamageRules rules, ArcDamageModel model, ArcDamagePart part, double taken, double[] passed)
    {
        if (part.PartId == model.FramePartId)
        {
            return;
        }

        ArcPropagation shares = rules.PropagationOf(part.ResistanceGroup, part.PreferParent);
        if (part.ParentPartId < 0 || part.ParentPartId == model.FramePartId)
        {
            passed[model.FramePartId] += taken * Math.Min(shares.Frame + shares.Parent, 1);
            return;
        }

        passed[model.FramePartId] += taken * shares.Frame;
        passed[part.ParentPartId] += taken * shares.Parent;
    }
}
