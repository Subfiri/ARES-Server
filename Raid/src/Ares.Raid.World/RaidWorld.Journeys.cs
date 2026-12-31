using Ares.Common.Game.Players;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Journeys;
using Ares.Raid.World.Players;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World;

/// <content>What the raid notes of each player's way for their end-of-round screen (<see cref="PlayerJourney"/>).</content>
public sealed partial class RaidWorld
{
    /// <summary>A player got a downed raider up again. With an item, it healed them too (<see cref="Healed"/>).</summary>
    /// <param name="by">The player.</param>
    /// <param name="revived">The raider.</param>
    /// <param name="item">The item used; null when they did it by hand.</param>
    internal void Revived(RaidPlayer by, RaidPlayer revived, HealingItemDefinition? item = null)
    {
        JourneyRevive revive = new(WorldSeconds(Clock()), revived.Id, by.Id, AssetIdOf(item?.TechnicalName), RootOf(revived));
        by.Journey.Add(revive);
        revived.Journey.Add(revive);
        by.Tally.Add(PlayerStatEvents.Revived, KindOf(revived, by));
        revived.Tally.Add(PlayerStatEvents.RevivedBy, KindOf(by, revived));
        if (item is not null)
        {
            Healed(by, revived.Id, item.TechnicalName);
        }
    }

    /// <summary>A player called an extraction point.</summary>
    /// <param name="by">The player.</param>
    /// <param name="point">The extraction point.</param>
    /// <param name="at">World time the press is done.</param>
    internal static void Summoned(RaidPlayer by, ExtractionPoint point, double at) =>
        by.Journey.Add(new JourneyExtraction(at, ExtractionPointEvent.Summoned, point.Placement.TitleKey, point.Placement.Location, []));

    /// <summary>A player left the raid.</summary>
    /// <param name="player">The player.</param>
    /// <param name="point">The extraction point they left with; null for another way out, whose name is not known.</param>
    /// <param name="at">World time they left.</param>
    internal void LeftRaid(RaidPlayer player, ExtractionPoint? point, double at)
    {
        IReadOnlyList<long> together = point is null ? [] : ExtractionStates.Departure(point.Index)?.Players ?? [];
        long[] others = [.. together.Where(id => id != player.Id)];
        if (point is not null)
        {
            player.Journey.Add(new JourneyExtraction(at, ExtractionPointEvent.Extracted, point.Placement.TitleKey, point.Placement.Location, others));
        }

        player.Journey.Leave([.. others.Prepend(player.Id).Select(Player).OfType<RaidPlayer>().Select(survivor => new JourneySurvivor(survivor.Id,
            survivor.Vitals.Status == PlayerStateStatus.Alive ? survivor.Vitals.Health / survivor.Vitals.MaxHealth : 0))]);
    }

    // Notes what happens to a player from their entry into the raid on.
    private void FollowJourney(RaidPlayer player)
    {
        player.Inventory.Taken = (item, amount) => player.Journey.Add(new JourneyLoot(WorldSeconds(Clock()),
            GameData.Data.Items.All[item.AssetIndex].AssetId, item.Id, amount, RootOf(player)));
        player.Healing.Healed = (item, by, amount) => NoteHeal(player, by, item.TechnicalName, amount);
        player.Vitals.StatusChanged += status =>
        {
            if (status == PlayerStateStatus.Alive)
            {
                player.Journey.GotUp();
            }
            else if (player.Vitals.Death is { } death)
            {
                NoteDeath(player, death);
            }
        };
        player.Inventory.Consumed = item => player.Tally.Add(PlayerStatEvents.UsedConsumable, item.AssetId);
        player.Vitals.Died += death => player.Journey.Die(new JourneyDeath(death.At, RootOf(player), death.Killer));
    }

    // Notes where the players are, and which raiders of other squads are close to them.
    private void AdvanceJourneys(double now)
    {
        Sprays.NoteHeals(now);
        IReadOnlyList<RaidPlayer> players = Players;
        foreach (RaidPlayer player in players)
        {
            if (!Walks(player) || !player.Journey.PlaceDue(now))
            {
                continue;
            }

            double at = WorldSeconds(now);
            Double3 own = Double3.From(RootOf(player));
            player.Journey.Add(JourneyPlaceOf(player, at, JourneyRelation.Self));
            foreach (RaidPlayer other in players.Where(other => Walks(other) && !other.Vanished && !other.Party.SequenceEqual(player.Party)
                && (Double3.From(RootOf(other)) - own).Length() < JourneyProtocol.EnemyDistance))
            {
                player.Journey.Add(JourneyPlaceOf(other, at, JourneyRelation.Enemy));
            }
        }

        return;

        static bool Walks(RaidPlayer player) => player is { SpawnedAt: not null, Left: false, Departed: false, Vitals.IsDead: false };
    }

    private JourneyPlace JourneyPlaceOf(RaidPlayer raider, double at, JourneyRelation relation)
    {
        double yaw = raider.Motion?.Motion.Yaw ?? raider.Spawn.Yaw * Math.PI / 180;
        return new JourneyPlace(at, raider.Id, RootOf(raider), new Vector3D(Math.Cos(yaw), Math.Sin(yaw), 0), relation);
    }

    // Notes a hit for the player it hurt and for the raider who dealt it. What the round's map condition or an operator does has
    // no source a client could name, so it is left out.
    private void NoteDamage(PlayerDamageTaken damage)
    {
        NoteHit(damage);
        RaidPlayer victim = damage.Player;
        JourneyArc? arc = damage.Shown.Arc is { } index && Arcs.All.ElementAtOrDefault(index) is { } attacking ? JourneyArcOf(attacking) : null;
        ulong pawn = State.FindPlayer(victim.Id)?.Pawn ?? 0;
        bool own = damage.Cause == PlayerDeathCause.Fall || (pawn != 0 && damage.Shown.Instigator == pawn);
        long? by = arc is not null ? null : damage.Attacker ?? (own ? victim.Id : null);
        if (arc is null && by is null)
        {
            return;
        }

        PlayerDamageOutcome outcome = damage.Outcome;
        JourneyShield shield = ShieldOf(victim) with
        {
            Health = outcome.CurrentShieldHealth,
            Lost = outcome.ShieldDamage,
            Mitigated = outcome.MitigatedByShield,
        };
        JourneyHit hit = new(WorldSeconds(Clock()), arc, by, victim.Id, damage.Shown.ImpactLocation, damage.Shown.AttackOrigin, outcome.RawDamage,
            outcome.HealthDealt, outcome.CurrentHealth, victim.Vitals.MaxHealth, shield, AssetIdOf(damage.Shown.Item), damage.Before, victim.Vitals.Status,
            by == victim.Id ? damage.Before : by is { } attacker && Player(attacker) is { } raider ? raider.Vitals.Status : PlayerStateStatus.Alive);
        victim.Journey.Add(hit, own: true);
        if (by is { } dealer && dealer != victim.Id)
        {
            Player(dealer)?.Journey.Add(hit, own: false);
        }
    }

    /// <summary>
    /// Notes a heal, which is a hit the player took that takes less than nothing. One another raider gave also counts for that raider's
    /// quests.
    /// </summary>
    /// <param name="player">The player healed.</param>
    /// <param name="by">User id of who used the item.</param>
    /// <param name="item">Technical name of the item.</param>
    /// <param name="amount">The health given.</param>
    internal void NoteHeal(RaidPlayer player, long by, string item, double amount)
    {
        PlayerVitals vitals = player.Vitals;
        Vector3D place = RootOf(player);
        RaidPlayer? healer = by == player.Id ? player : Player(by);
        player.Journey.Add(new JourneyHit(WorldSeconds(Clock()), null, by, player.Id, place, healer is null ? place : RootOf(healer), -amount, -amount,
            vitals.Health, vitals.MaxHealth, ShieldOf(player), AssetIdOf(item), vitals.Status, vitals.Status, healer?.Vitals.Status ?? PlayerStateStatus.Alive), own: true);
        healer?.Tally.Add(PlayerStatEvents.Healed, KindOf(player, healer), amount);
        if (healer is not null && by != player.Id)
        {
            Healed(healer, player.Id, item);
        }
    }

    // Notes a player's hit on an ARC. Where exactly it landed is not kept, so it stands at the ARC's place.
    private void NoteArcDamage(ArcDamageTaken damage, long by)
    {
        if (damage.FrameDamage <= 0 || Player(by) is not { } player || JourneyArcOf(damage.Arc) is not { } arc)
        {
            return;
        }

        player.Journey.Add(new JourneyArcHit(WorldSeconds(damage.At), arc, Arcs.Pose(damage.Arc).Location, RootOf(player), damage.FrameDamage,
            damage.Destroyed, AssetIdOf(damage.Item)));
    }

    // An ARC whose enemy type the game data does not know has no name on the screen either.
    private JourneyArc? JourneyArcOf(WorldArc arc) =>
        GameData.QuestTargets.EnemyOf(arc.Class.Class.Class) is { } enemy ? new JourneyArc(arc.Index, enemy) : null;

    private JourneyShield ShieldOf(RaidPlayer player)
    {
        ShieldVitals shield = player.Vitals.Shield;
        return new JourneyShield(shield.Health, 0, 0, shield.MaxHealth,
            player.Vitals.ShieldItem is { } worn ? GameData.Data.Items.All[worn.AssetIndex].AssetId : 0);
    }

    private long AssetIdOf(string? item) => item is null ? 0 : GameData.Data.Items.ByTechnicalName.GetValueOrDefault(item)?.AssetId ?? 0;

    private Vector3D RootOf(RaidPlayer player) => CharacterRoot(player.Id) ?? player.Spawn.Location;
}
