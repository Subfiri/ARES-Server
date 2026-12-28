using Ares.Common.Game.Experience;
using Ares.Raid.World.Enemies;
using Ares.Structs.Game.Characters;

namespace Ares.Raid.World.Players;

/// <summary>
/// Who earns experience for what happens in the raid: damage to ARCs and their destruction, damage to raiders outside the
/// squad and downing them, and interactions (searches, breaches, looted bodies). Each player's
/// <see cref="PlayerExperience"/> keeps what they earn. Called on the raid's game loop only.
/// </summary>
/// <param name="rules">The experience rules.</param>
/// <param name="player">The raid's player with a user id, null when there is none.</param>
/// <param name="clock">The raid clock, in seconds.</param>
public sealed class RaidExperience(ExperienceRules rules, Func<long, RaidPlayer?> player, Func<double> clock)
{
    // An ARC that no player destroyed counts for its last attacker when they hit it at most this long before.
    private const double SelfDestructionCreditSeconds = 30;

    // A collision's damage counts for the last attacker when they hit the ARC, which pushed it, at most this long before.
    private const double PushCreditSeconds = 2.5;

    private readonly ExperienceRules _rules = rules ?? throw new ArgumentNullException(nameof(rules));
    private readonly Func<long, RaidPlayer?> _player = player ?? throw new ArgumentNullException(nameof(player));
    private readonly Func<double> _clock = clock ?? throw new ArgumentNullException(nameof(clock));

    // The players who damaged each ARC that still lives, by its index, and each raider, by user id.
    private readonly Dictionary<int, ArcAttackers> _arcs = [];
    private readonly Dictionary<long, HashSet<long>> _raiders = [];

    // When each player last downed a raider, or helped to.
    private readonly Dictionary<(long Victim, long Player, bool Assist), double> _knockdowns = [];

    // The interactions each player did with each object (its interaction component).
    private readonly HashSet<(long Player, ulong Target, string Interaction)> _interactions = [];

    /// <summary>
    /// An ARC took damage. What its frame lost counts for the player who shot it, also when the damage was passed on from
    /// another part, and a collision's for the player whose hit had just pushed it. A destroyed ARC counts for the player
    /// who destroyed it, else for its last attacker when that was a short time ago, and for the squadmates of that player
    /// who damaged it. An operator's damage counts for nobody.
    /// </summary>
    /// <param name="damage">The damage.</param>
    /// <param name="shooter">The user id of the player who shot it; null when none did.</param>
    /// <returns>The user id of the player the damage counts for, and of the one the destruction counts for; null for nobody.</returns>
    public (long? Dealt, long? Destroyed) ArcDamaged(ArcDamageTaken damage, long? shooter)
    {
        ArgumentNullException.ThrowIfNull(damage);
        int arc = damage.Arc.Index;
        ArcAttackers? attackers = _arcs.GetValueOrDefault(arc);
        if (damage.Cause is ArcDeathCause.Shot or ArcDeathCause.Blasted or ArcDeathCause.Burned or ArcDeathCause.Struck && shooter is { } id)
        {
            attackers ??= _arcs[arc] = new ArcAttackers();
            attackers.All.Add(id);
            (attackers.Last, attackers.LastAt) = (id, damage.At);
        }

        if (damage.Destroyed)
        {
            _arcs.Remove(arc);
        }

        if (attackers is null || damage.Cause == ArcDeathCause.Operator || _player(attackers.Last) is not { } attacker)
        {
            return (null, null);
        }

        double age = damage.At - attackers.LastAt;
        bool dealt = damage.Cause switch
        {
            ArcDeathCause.Shot or ArcDeathCause.Blasted or ArcDeathCause.Burned or ArcDeathCause.Struck => shooter is not null,
            ArcDeathCause.Collision => age <= PushCreditSeconds,
            _ => false,
        };
        bool destroyed = damage.Destroyed && age <= SelfDestructionCreditSeconds;
        if (_rules.Arcs.TryGetValue(damage.Arc.Class.Name, out ArcExperience? experience))
        {
            Reward(attacker, attackers, experience, dealt ? damage.FrameDamage : null, destroyed);
        }

        return (dealt ? attacker.Id : null, destroyed ? attacker.Id : null);
    }

    // What an ARC's damage earns: its attacker for what it lost, and them and their helpers for its destruction.
    private void Reward(RaidPlayer attacker, ArcAttackers attackers, ArcExperience experience, double? dealt, bool destroyed)
    {
        if (dealt is { } lost)
        {
            attacker.Experience.Earn(ExperienceCategory.DamageArc, (int)(experience.DamagePerPoint * lost), popup: true);
            attacker.Journey.RecordConstructDamage();
        }

        if (!destroyed)
        {
            return;
        }

        attacker.Experience.Earn(ExperienceCategory.KillArc, experience.Kill, popup: true);
        attacker.Journey.RecordKill();
        foreach (RaidPlayer helper in Helpers(attacker, attackers.All))
        {
            helper.Experience.Earn(ExperienceCategory.KillAssistArc, experience.KillAssist, popup: true);
        }
    }

    /// <summary>
    /// A player's hit damaged a raider. The health it took from one who was up, and downing them (or killing them at once),
    /// counts for the attacker, and the downing for the squadmates of the attacker who damaged the raider before, unless the
    /// raider is in their squad. Downing the same raider again shortly after counts for nothing and starts that time again.
    /// </summary>
    /// <param name="attackerId">The user id of the player who dealt it.</param>
    /// <param name="victim">The raider, after the hit.</param>
    /// <param name="damage">The health the hit took.</param>
    /// <param name="before">The raider's life state before the hit.</param>
    public void RaiderDamaged(long attackerId, RaidPlayer victim, double damage, PlayerStateStatus before)
    {
        ArgumentNullException.ThrowIfNull(victim);
        if (!_raiders.TryGetValue(victim.Id, out HashSet<long>? attackers))
        {
            attackers = _raiders[victim.Id] = [];
        }

        attackers.Add(attackerId);
        if (before != PlayerStateStatus.Alive)
        {
            return;
        }

        bool downed = victim.Vitals.Status != PlayerStateStatus.Alive;
        if (downed)
        {
            attackers.Remove(attackerId);
        }

        if (_player(attackerId) is not { } attacker || attacker.Party.Contains(victim.Id))
        {
            return;
        }

        attacker.Experience.Earn(ExperienceCategory.DamageRaider, (int)(_rules.Raiders.DamagePerPoint * damage), popup: false);
        attacker.Journey.RecordPlayerDamage();
        if (!downed)
        {
            return;
        }

        double now = _clock();
        if (!DownedRecently(victim, attacker, assist: false, now))
        {
            attacker.Experience.Earn(ExperienceCategory.KillRaider, _rules.Raiders.Knockdown, popup: false);
            attacker.Journey.RecordKill();
        }

        foreach (RaidPlayer helper in Helpers(attacker, attackers))
        {
            if (!DownedRecently(victim, helper, assist: true, now))
            {
                helper.Experience.Earn(ExperienceCategory.KillAssistRaider, _rules.Raiders.KnockdownAssist, popup: false);
            }
        }
    }

    /// <summary>A player completed an interaction with an object: a container's search, a door's breach, a body opened.</summary>
    /// <param name="by">The player.</param>
    /// <param name="target">The object's interaction component.</param>
    /// <param name="interactions">Asset names of the interactions it counts as.</param>
    /// <param name="first">Whether nobody had interacted with the object before.</param>
    public void Interacted(RaidPlayer by, ulong target, IEnumerable<string> interactions, bool first)
    {
        ArgumentNullException.ThrowIfNull(by);
        ArgumentNullException.ThrowIfNull(interactions);
        foreach (string interaction in interactions)
        {
            bool repeated = !_interactions.Add((by.Id, target, interaction));
            if (_rules.Interactions.TryGetValue(interaction, out InteractionExperience? experience) && (first || !experience.FirstOnly)
                && (!repeated || experience.Repeats))
            {
                by.Experience.Earn(experience.Category, experience.Amount, popup: true);
                if (experience.Category == ExperienceCategory.Scavenge)
                {
                    by.Journey.RecordContainerOpened();
                }
            }
        }
    }

    // The other players of a player's squad among the attackers.
    private IEnumerable<RaidPlayer> Helpers(RaidPlayer of, HashSet<long> attackers) =>
        of.Party.Where(id => id != of.Id && attackers.Contains(id)).Select(_player).OfType<RaidPlayer>();

    // Whether the player already downed the raider, or helped to, a short time ago; the time starts again now.
    private bool DownedRecently(RaidPlayer victim, RaidPlayer by, bool assist, double now)
    {
        (long, long, bool) key = (victim.Id, by.Id, assist);
        bool recent = _knockdowns.TryGetValue(key, out double at) && now - at < _rules.Raiders.RepeatKnockdownSeconds;
        _knockdowns[key] = now;
        return recent;
    }

    // The players who damaged an ARC, the last of them and when, on the raid clock.
    private sealed class ArcAttackers
    {
        public HashSet<long> All { get; } = [];

        public long Last { get; set; }

        public double LastAt { get; set; }
    }
}
