using Ares.Common.Game.Codex;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Pings;
using Ares.Raid.World.Players;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Game.Characters;

namespace Ares.Raid.World;

/// <content>What happens in the raid, as it unlocks texts of the players' Codex and counts for their statistics.</content>
public sealed partial class RaidWorld
{
    // A player used something, which counts as the interactions with these ids.
    private static void NoteUse(RaidPlayer by, HashSet<long> uses) => by.Codex.Did(CodexObjectiveTypes.Interact, goal => uses.Contains(goal.Target));

    // A player pinged a place or an ARC, or answered a ping on it.
    private void NotePing(RaidPlayer by, RaidPing ping) => by.Codex.Did(CodexObjectiveTypes.Ping,
        goal => GameData.QuestPlaces.Contains(goal.Target, ping.Position) || (ping.Look.Arc is { } arc && StandsFor(arc.Class)(goal.Target)));

    // A player hurt or destroyed an ARC.
    private void NoteArcHit(ArcDamageTaken damage, long? dealt, long? destroyed)
    {
        long target = GameData.QuestTargets.EnemyOf(damage.Arc.Class.Class.Class) ?? 0;
        if (dealt is { } by && Player(by) is { } dealer)
        {
            dealer.Codex.Did(CodexObjectiveTypes.Damage, goal => !goal.Raiders && IsIt(goal));
            dealer.Tally.Add(PlayerStatEvents.Damaged, target, damage.FrameDamage);
            CountWeapon(dealer, damage.Item, damage.FrameDamage);
        }

        if (destroyed is not { } killer || Player(killer) is not { } victor)
        {
            return;
        }

        victor.Codex.Did(CodexObjectiveTypes.KillEnemy, IsIt);
        victor.Tally.Add(PlayerStatEvents.Killed, target);
        return;

        bool IsIt(CodexGoal goal) => (goal.Target == 0 || StandsFor(damage.Arc.Class)(goal.Target)) && IsWith(goal, damage.Item);
    }

    // An ARC or a raider hurt a player. The Codex only takes hits that leave the player up, and those of raiders of other squads.
    private void NoteHit(PlayerDamageTaken damage)
    {
        RaidPlayer victim = damage.Player;
        PlayerStateStatus after = victim.Vitals.Status;
        double amount = damage.Outcome.HealthDealt + damage.Outcome.ShieldDamage;
        if (damage.Shown.Arc is { } index && Arcs.All.ElementAtOrDefault(index) is { } arc)
        {
            victim.Tally.Add(PlayerStatEvents.DamagedBy, GameData.QuestTargets.EnemyOf(arc.Class.Class.Class) ?? 0, amount);
            if (after == PlayerStateStatus.Alive)
            {
                victim.Codex.Did(CodexObjectiveTypes.ReceiveDamage,
                    goal => !goal.Raiders && (goal.Target == 0 || StandsFor(arc.Class)(goal.Target)) && IsWith(goal, damage.Shown.Item));
            }

            return;
        }

        if (damage.Attacker is not { } by || by == victim.Id || Player(by) is not { } attacker)
        {
            return;
        }

        victim.Tally.Add(PlayerStatEvents.DamagedBy, KindOf(attacker, victim), amount);
        attacker.Tally.Add(PlayerStatEvents.Damaged, KindOf(victim, attacker), amount);
        CountWeapon(attacker, damage.Shown.Item, amount);
        if (damage.Before == PlayerStateStatus.Alive && after != PlayerStateStatus.Alive)
        {
            attacker.Tally.Add(PlayerStatEvents.Downed, KindOf(victim, attacker));
        }

        if (after != PlayerStateStatus.Alive || victim.Party.Contains(by))
        {
            return;
        }

        victim.Codex.Did(CodexObjectiveTypes.ReceiveDamage, goal => goal.Raiders && IsWith(goal, damage.Shown.Item));
        attacker.Codex.Did(CodexObjectiveTypes.Damage, goal => goal.Raiders && IsWith(goal, damage.Shown.Item));
    }

    // A player was knocked out: by the raider who did it, or by what downed them when they bled out. Called before their raid ends.
    private void NoteDeath(RaidPlayer victim, PlayerDeath death)
    {
        RaidPlayer? killer = death.Killer is { } by && by != victim.Id ? Player(by) : null;
        killer?.Tally.Add(PlayerStatEvents.Killed, KindOf(victim, killer));
        long? target = killer is not null ? KindOf(killer, victim)
            : victim.Journey.DownedBy is not { } hit ? null
            : hit.Arc?.AssetId ?? (hit.By is { } raider && raider != victim.Id && Player(raider) is { } attacker ? KindOf(attacker, victim) : null);
        if (target is { } known)
        {
            victim.Tally.Add(PlayerStatEvents.KilledBy, known);
        }
    }

    // Watches where the player is and what they carry, from their spawn until their raid ends.
    private void FollowCodex(RaidPlayer player)
    {
        if (player is not { SpawnedAt: not null, Left: false, Departed: false, Vitals.IsDead: false } || player.Codex.Texts.IsEmpty)
        {
            return;
        }

        if (player.Motion is { Motion.Position: var at } && player.Codex.Waits(CodexObjectiveTypes.VisitPoi))
        {
            player.Codex.Did(CodexObjectiveTypes.VisitPoi, goal => GameData.QuestPlaces.Visits(goal.Target, at));
        }

        uint version = player.Inventory.Version;
        if (player.Codex.SeenInventory == version)
        {
            return;
        }

        player.Codex.SeenInventory = version;
        player.Codex.Did(CodexObjectiveTypes.Obtain, goal => player.Inventory.Carrying(goal.Item) > 0);
    }

    // Damage by weapon. What has no item, or one the game data does not know, is in the other sums only.
    private void CountWeapon(RaidPlayer by, string? item, double amount)
    {
        if (AssetIdOf(item) is not 0 and var weapon)
        {
            by.Tally.Add(PlayerStatEvents.DamagedWithItem, weapon, amount);
        }
    }

    private bool IsWith(CodexGoal goal, string? item) => goal.Item == 0 || StandsForItem(item)(goal.Item);

    // What a raider is to a player, as the statistics tell raiders apart.
    private static long KindOf(RaidPlayer raider, RaidPlayer to) => raider.Id == to.Id ? PlayerStatRaiders.Self
        : to.Party.Contains(raider.Id) ? PlayerStatRaiders.SquadMember
        : PlayerStatRaiders.Enemy;
}
