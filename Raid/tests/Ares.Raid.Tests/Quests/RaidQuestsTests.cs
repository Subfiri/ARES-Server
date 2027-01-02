using Ares.Common.Game.Quests;
using Ares.Raid.World.Quests;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Core.Geometry;
using static Ares.Raid.Tests.Quests.QuestGoals;

namespace Ares.Raid.Tests.Quests;

/// <summary>What happens in a raid, as it counts for the goals of the players of two squads.</summary>
public sealed class RaidQuestsTests
{
    private const long Player = 42;
    private const long Mate = 43;
    private const long Stranger = 44;
    private const long Named = 5;
    private const long Unnamed = 6;
    private const long Radio = 9;
    private const long Wasp = 20;
    private const long Gun = 30;
    private const long Leg = 40;

    private static readonly Vector3D s_named = new(1000, 0, 0);
    private static readonly Vector3D s_unnamed = new(2000, 0, 0);
    private static readonly Vector3D s_elsewhere = new(9000, 0, 0);

    [Theory]
    [InlineData(Yes, 1, 1, 0)]
    [InlineData(No, 0, 1, 0)]
    public void A_visit_counts_for_the_squad_unless_the_goal_says_otherwise(string squad, int mates, int players, int strangers)
    {
        QuestGoal goal = Goal(1, QuestActionTypes.VisitPoi, 1, (Place, "5"), (Squad, squad));
        (RaidQuests raid, Dictionary<long, PlayerQuests> quests) = Raid(goal);

        raid.Visited(Player, s_elsewhere);
        Assert.Equal((0, 0), quests[Player].Amount(1));
        raid.Visited(Player, s_named);
        raid.Visited(Player, s_named);
        Assert.Equal([players, mates, strangers], quests.Values.Select(player => player.Amount(1).Total));
        Assert.False(raid.Uses(Player).Any());
    }

    [Fact]
    public void An_area_without_a_name_on_the_map_is_no_visit()
    {
        (RaidQuests raid, Dictionary<long, PlayerQuests> quests) = Raid(Goal(1, QuestActionTypes.VisitPoi, 1, (Place, "6")));
        raid.Visited(Player, s_unnamed);
        Assert.Equal((0, 0), quests[Player].Amount(1));
    }

    [Fact]
    public void An_object_counts_once_unless_the_goal_takes_repeats()
    {
        (RaidQuests raid, Dictionary<long, PlayerQuests> quests) = Raid(
            Goal(1, QuestActionTypes.Interact, 3, (Target, "9")),
            Goal(2, QuestActionTypes.Interact, 3, (Target, "9"), ("AllowRepeatInteractions", Yes)),
            Goal(3, QuestActionTypes.Interact, 3, (Target, "9"), ("MustBeFirstInteraction", Yes)),
            Goal(4, QuestActionTypes.Interact, 3, (Target, "9"), (Place, "6")));
        raid.Used(Player, 1000, Set(Radio), s_elsewhere, first: true);
        raid.Used(Player, 1000, Set(Radio), s_elsewhere, first: false);
        raid.Used(Player, 1001, Set(Radio), s_unnamed, first: false);
        raid.Used(Player, 1002, Set(Radio + 1), s_unnamed, first: true);

        Assert.Equal([2, 3, 1, 1], quests[Player].Goals.Select(goal => goal.Total));
        Assert.All(quests[Mate].Goals, goal => Assert.Equal(0, goal.Total));

        // Which goals a use would still count for, before it happens.
        Assert.Equal([1, 2, 4], quests[Mate].Goals.Where(goal => raid.TakesUse(goal, 1000, s_unnamed, first: false)).Select(goal => goal.Goal.Id));
        Assert.Equal([2], quests[Player].Goals.Where(goal => raid.TakesUse(goal, 1000, s_elsewhere, first: false)).Select(goal => goal.Goal.Id));
    }

    [Fact]
    public void A_goal_opened_by_an_event_waits_for_the_next_one()
    {
        QuestGoal twice = Group(100, QuestGoalKind.Sequence, Goal(1, QuestActionTypes.Interact, 1, (Target, "9")), Goal(2, QuestActionTypes.Interact, 1, (Target, "9")));
        (RaidQuests raid, Dictionary<long, PlayerQuests> quests) = Raid(twice);
        int before = raid.Revision;
        raid.Used(Player, 1000, Set(Radio), s_named, first: true);
        Assert.Equal([1, 0], quests[Player].Goals.Select(goal => goal.Total));
        Assert.Equal([2], raid.Uses(Player).Select(goal => goal.Goal.Id));
        Assert.True(raid.Revision > before);
        raid.Used(Player, 1000, Set(Radio), s_named, first: false);
        Assert.Equal([1, 1], quests[Player].Goals.Select(goal => goal.Total));
        Assert.Empty(raid.Uses(Player));
    }

    [Fact]
    public void A_use_changes_which_objects_can_be_used_while_its_goal_stays_open()
    {
        (RaidQuests raid, Dictionary<long, PlayerQuests> quests) = Raid(Goal(1, QuestActionTypes.Interact, 3, (Target, "9")));
        int before = raid.Revision;
        raid.Used(Player, 1000, Set(Radio), s_named, first: true);
        Assert.Equal([1], quests[Player].OpenGoals());
        Assert.True(raid.Revision > before);
        Assert.False(raid.TakesUse(quests[Player].Goals[0], 1000, s_named, first: false));
    }

    [Fact]
    public void A_destroyed_arc_counts_once_for_the_squad_by_type_place_and_weapon()
    {
        (RaidQuests raid, Dictionary<long, PlayerQuests> quests) = Raid(
            Goal(1, QuestActionTypes.KillEnemy, 9, (Target, "20")),
            Goal(2, QuestActionTypes.KillEnemy, 9),
            Goal(3, QuestActionTypes.KillEnemy, 9, (Target, "20"), (Place, "5")),
            Goal(4, QuestActionTypes.KillEnemy, 9, (Target, "20"), (QuestParameters.Item, "30")));
        raid.Destroyed(Player, Arc(1, Wasp, s_elsewhere, Gun));
        raid.Destroyed(Player, Arc(1, Wasp, s_elsewhere, Gun));
        raid.Destroyed(Player, Arc(2, Wasp, s_named, null));
        raid.Destroyed(Player, Arc(3, Wasp + 1, s_named, Gun));

        Assert.Equal([2, 3, 1, 1], quests[Player].Goals.Select(goal => goal.Total));
        Assert.Equal([2, 3, 1, 1], quests[Mate].Goals.Select(goal => goal.Total));
        Assert.All(quests[Stranger].Goals, goal => Assert.Equal(0, goal.Total));
    }

    [Fact]
    public void Damage_adds_up_to_whole_points_and_stops_at_the_goal()
    {
        (RaidQuests raid, Dictionary<long, PlayerQuests> quests) = Raid(
            Goal(1, QuestActionTypes.Damage, 100, (Target, "20"), ("EnemyTargetType", "1")),
            Goal(2, QuestActionTypes.Damage, 100, (Target, "20"), ("EnemyTargetType", "1"), ("ExcludeSquadDamage", Yes)));
        int before = raid.Revision;
        for (int hit = 0; hit < 3; hit++)
        {
            raid.Damaged(Player, Arc(1, Wasp, s_named, Gun), 0.5);
        }

        Assert.Equal([1, 1], quests[Player].Goals.Select(goal => goal.Total));
        Assert.Equal([1, 0], quests[Mate].Goals.Select(goal => goal.Total));

        // Nobody can use other objects for that, until a goal is done.
        Assert.Equal(before, raid.Revision);
        raid.Damaged(Player, Arc(1, Wasp, s_named, Gun), 1e9);
        Assert.True(raid.Revision > before);
        Assert.Equal([100, 100], quests[Player].Goals.Select(goal => goal.Total));
        Assert.False(quests[Player].OpenGoals().Any());
    }

    [Fact]
    public void Damage_to_raiders_counts_for_goals_that_take_it_and_never_within_a_squad()
    {
        (RaidQuests raid, Dictionary<long, PlayerQuests> quests) = Raid(
            Goal(1, QuestActionTypes.Damage, 100, ("EnemyTargetType", "1")),
            Goal(2, QuestActionTypes.Damage, 100, ("EnemyTargetType", "2")),
            Goal(3, QuestActionTypes.Damage, 100, ("EnemyTargetType", "3"), ("ExcludeSquadDamage", Yes)),
            Goal(4, QuestActionTypes.Damage, 100, ("EnemyTargetType", "3"), (QuestParameters.Item, "30"), (Place, "5")));

        raid.DamagedRaider(Player, new QuestRaider(Mate, s_named, Is(Gun)), 50);
        raid.DamagedRaider(Player, new QuestRaider(Player, s_named, Is(Gun)), 50);
        Assert.All(quests.Values, player => Assert.All(player.Goals, goal => Assert.Equal(0, goal.Total)));

        raid.DamagedRaider(Player, new QuestRaider(Stranger, s_named, Is(Gun)), 10);
        raid.DamagedRaider(Player, new QuestRaider(Stranger, s_elsewhere, Is(Gun)), 10);
        raid.DamagedRaider(Player, new QuestRaider(Stranger, s_named, Is(Gun + 1)), 10);
        Assert.Equal([0, 30, 30, 10], quests[Player].Goals.Select(goal => goal.Total));
        Assert.Equal([0, 30, 0, 10], quests[Mate].Goals.Select(goal => goal.Total));
        Assert.All(quests[Stranger].Goals, goal => Assert.Equal(0, goal.Total));

        // A goal for both takes ARCs too, one for raiders alone does not.
        raid.Damaged(Player, Arc(1, Wasp, s_named, Gun), 5);
        Assert.Equal([5, 30, 35, 15], quests[Player].Goals.Select(goal => goal.Total));
    }

    [Fact]
    public void Hits_with_something_thrown_count_whatever_they_do()
    {
        (RaidQuests raid, Dictionary<long, PlayerQuests> quests) = Raid(
            Goal(1, QuestActionTypes.DamageInstance, 9, (Target, "20"), ("EnemyTargetType", "1"), (QuestParameters.Item, "30")),
            Goal(2, QuestActionTypes.DamageInstance, 9, ("EnemyTargetType", "3"), (QuestParameters.Item, "30"), ("ExcludeSquadDamage", Yes)));
        raid.Hit(Player, Arc(1, Wasp, s_named, Gun));
        raid.Hit(Player, Arc(1, Wasp, s_named, Gun));
        raid.Hit(Player, Arc(1, Wasp, s_named, Gun + 1));
        raid.Hit(Player, Arc(2, Wasp + 1, s_named, Gun));
        raid.Hit(Player, new QuestRaider(Stranger, s_named, Is(Gun)));
        raid.Hit(Player, new QuestRaider(Mate, s_named, Is(Gun)));

        Assert.Equal([2, 4], quests[Player].Goals.Select(goal => goal.Total));
        Assert.Equal([2, 0], quests[Mate].Goals.Select(goal => goal.Total));
    }

    [Fact]
    public void The_most_a_single_item_does_counts()
    {
        (RaidQuests raid, Dictionary<long, PlayerQuests> quests) = Raid(
            Goal(1, QuestActionTypes.MaxDamage, 1000, (Target, "20"), ("EnemyTargetType", "1"), (QuestParameters.Item, "30")),
            Goal(2, QuestActionTypes.MultiKill, 9, (Target, "20"), (QuestParameters.Item, "30")),
            Goal(3, QuestActionTypes.MaxDamage, 1000, ("EnemyTargetType", "3")));

        // One item (itemUseId: 1) damages and destroys two ARCs.
        raid.DamagedAtOnce(Player, Arc(1, Wasp, s_named, Gun), 60.5, itemUseId: 1);
        raid.DamagedAtOnce(Player, Arc(2, Wasp, s_named, Gun), 40, itemUseId: 1);
        raid.DestroyedAtOnce(Player, Arc(1, Wasp, s_named, Gun), itemUseId: 1);
        raid.DestroyedAtOnce(Player, Arc(1, Wasp, s_named, Gun), itemUseId: 1);
        raid.DestroyedAtOnce(Player, Arc(2, Wasp, s_named, Gun), itemUseId: 1);
        Assert.Equal([100, 2, 100], quests[Player].Goals.Select(goal => goal.Total));

        // A second item (itemUseId: 2) right after does not add to the first; neither does a squadmate's item (itemUseId: 3).
        raid.DamagedAtOnce(Player, Arc(3, Wasp, s_named, Gun), 80, itemUseId: 2);
        raid.DamagedAtOnce(Mate, Arc(3, Wasp, s_named, Gun), 80, itemUseId: 3);
        raid.DestroyedAtOnce(Player, Arc(3, Wasp, s_named, Gun), itemUseId: 2);
        Assert.Equal([100, 2, 100], quests[Player].Goals.Select(goal => goal.Total));

        // Further hits from the squadmate's same item (itemUseId: 3) add up and beat the previous best.
        raid.DamagedAtOnce(Mate, Arc(3, Wasp, s_named, Gun), 80, itemUseId: 3);
        raid.DamagedAtOnce(Mate, new QuestRaider(Stranger, s_named, Is(Gun)), 5, itemUseId: 3);
        Assert.Equal([160, 2, 165], quests[Player].Goals.Select(goal => goal.Total));
        Assert.All(quests[Stranger].Goals, goal => Assert.Equal(0, goal.Total));
    }

    [Fact]
    public void Two_items_in_a_row_count_separately_and_one_long_burn_counts_as_one()
    {
        (RaidQuests raid, Dictionary<long, PlayerQuests> quests) = Raid(
            Goal(1, QuestActionTypes.MaxDamage, 1000, (Target, "20"), ("EnemyTargetType", "1"), (QuestParameters.Item, "30")),
            Goal(2, QuestActionTypes.MultiKill, 9, (Target, "20"), (QuestParameters.Item, "30")));

        // Two grenades thrown right after each other have distinct item ids and do not sum together.
        raid.DamagedAtOnce(Player, Arc(1, Wasp, s_named, Gun), 50, itemUseId: 10);
        raid.DamagedAtOnce(Player, Arc(2, Wasp, s_named, Gun), 50, itemUseId: 11);
        raid.DestroyedAtOnce(Player, Arc(1, Wasp, s_named, Gun), itemUseId: 10);
        raid.DestroyedAtOnce(Player, Arc(2, Wasp, s_named, Gun), itemUseId: 11);
        Assert.Equal([50, 1], quests[Player].Goals.Select(goal => goal.Total));

        // One incendiary grenade burning for ten ticks (same item id) sums all its damage and kills together.
        for (int tick = 0; tick < 10; tick++)
        {
            raid.DamagedAtOnce(Player, Arc(3, Wasp, s_named, Gun), 15, itemUseId: 12);
        }

        raid.DestroyedAtOnce(Player, Arc(3, Wasp, s_named, Gun), itemUseId: 12);
        raid.DestroyedAtOnce(Player, Arc(4, Wasp, s_named, Gun), itemUseId: 12);
        raid.DestroyedAtOnce(Player, Arc(5, Wasp, s_named, Gun), itemUseId: 12);
        Assert.Equal([150, 3], quests[Player].Goals.Select(goal => goal.Total));
    }

    [Fact]
    public void Damage_while_riding_counts_on_the_right_arc_and_not_what_is_done_to_it()
    {
        (RaidQuests raid, Dictionary<long, PlayerQuests> quests) = Raid(
            Goal(1, QuestActionTypes.DamageWhileStandingOnArc, 100, ("ARCtoStandOn", "20"), ("ExcludeStandingOnTargetDamage", Yes), ("EnemyTargetType", "1")),
            Goal(2, QuestActionTypes.DamageWhileStandingOnArc, 100, ("ARCtoStandOn", "20"), ("EnemyTargetType", "1")));
        raid.DamagedRiding(Player, Arc(1, Wasp, s_named, Gun), 10, (1, Is(Wasp)));
        Assert.Equal([0, 10], quests[Player].Goals.Select(goal => goal.Total));
        raid.DamagedRiding(Player, Arc(2, Wasp + 1, s_named, Gun), 10, (1, Is(Wasp)));
        raid.DamagedRiding(Player, Arc(1, Wasp, s_named, Gun), 10, (2, Is(Wasp + 1)));
        Assert.Equal([10, 20], quests[Player].Goals.Select(goal => goal.Total));
    }

    [Fact]
    public void Damage_a_player_takes_counts_by_what_deals_it()
    {
        (RaidQuests raid, Dictionary<long, PlayerQuests> quests) = Raid(
            Goal(1, QuestActionTypes.ReceiveDamage, 100, ("Instigator", "20"), (Squad, Yes)),
            Goal(2, QuestActionTypes.ReceiveDamage, 100, ("EnvironmentalDamageSource", "7")));
        raid.TookDamage(Player, s_named, 10, Is(Wasp));
        raid.TookDamage(Player, s_named, 10, Is(Wasp + 1));
        raid.TookDamage(Player, s_named, 15, arc: null);

        Assert.Equal([10, 15], quests[Player].Goals.Select(goal => goal.Total));
        Assert.Equal([10, 0], quests[Mate].Goals.Select(goal => goal.Total));
    }

    [Fact]
    public void Parts_count_each_by_their_kind()
    {
        (RaidQuests raid, Dictionary<long, PlayerQuests> quests) = Raid(Goal(1, QuestActionTypes.DestroyConstructablePart, 5, (Target, "20"), ("ConstructablePart", "40")));
        raid.BrokeOff(Player, Arc(1, Wasp, s_named, Gun), number => number == Leg);
        raid.BrokeOff(Player, Arc(1, Wasp, s_named, Gun), number => number == Leg);
        raid.BrokeOff(Player, Arc(1, Wasp, s_named, Gun), number => number == Leg + 1);
        raid.BrokeOff(Player, Arc(2, Wasp + 1, s_named, Gun), number => number == Leg);
        Assert.Equal((2, 2), quests[Player].Amount(1));
    }

    [Fact]
    public void A_ping_counts_on_a_place_or_on_an_arc_and_only_for_its_maker()
    {
        (RaidQuests raid, Dictionary<long, PlayerQuests> quests) = Raid(
            Goal(1, QuestActionTypes.Ping, 3, (Target, "5")),
            Goal(2, QuestActionTypes.Ping, 3, (Target, "20")),
            Goal(3, QuestActionTypes.Ping, 3, (Target, "20"), (Place, "5")));
        raid.Pinged(Player, s_named, null);
        raid.Pinged(Player, s_elsewhere, (1, Is(Wasp)));
        raid.Pinged(Player, s_elsewhere, (1, Is(Wasp)));
        raid.Pinged(Player, s_elsewhere, (2, Is(Wasp + 1)));

        Assert.Equal([1, 1, 0], quests[Player].Goals.Select(goal => goal.Total));
        Assert.All(quests[Mate].Goals, goal => Assert.Equal(0, goal.Total));
    }

    [Fact]
    public void Healing_counts_each_raider_once_and_the_squad_only_when_the_goal_says_so()
    {
        (RaidQuests raid, Dictionary<long, PlayerQuests> quests) = Raid(
            Goal(1, QuestActionTypes.HealInstance, 5, ("IncludeHealingSquadMembers", Yes), ("ExcludeSquadProgress", Yes)),
            Goal(2, QuestActionTypes.HealInstance, 5));
        raid.Healed(Player, Player, Is(Gun));
        raid.Healed(Player, Mate, Is(Gun));
        raid.Healed(Player, Mate, Is(Gun));
        raid.Healed(Player, Stranger, Is(Gun));

        Assert.Equal([2, 1], quests[Player].Goals.Select(goal => goal.Total));
        Assert.Equal([0, 1], quests[Mate].Goals.Select(goal => goal.Total));
    }

    [Fact]
    public void Nobody_listens_for_what_no_open_goal_asks()
    {
        (RaidQuests raid, Dictionary<long, PlayerQuests> quests) = Raid(Goal(1, QuestActionTypes.Interact, 1, (Target, "9")));
        Assert.True(raid.Listens(RaidGoalKind.Use));
        Assert.False(raid.Listens(RaidGoalKind.Visit));

        foreach (long player in quests.Keys)
        {
            Assert.True(raid.Counts(player));
            raid.Leave(player);
        }

        Assert.False(raid.Listens(RaidGoalKind.Use));
        raid.Used(Player, 1000, Set(Radio), s_named, first: true);
        Assert.Equal((0, 0), quests[Player].Amount(1));
    }

    [Fact]
    public void A_photo_counts_for_what_it_shows_where_it_is_and_which_way_the_camera_looks()
    {
        (RaidQuests raid, Dictionary<long, PlayerQuests> quests) = Raid(
            Goal(1, QuestActionTypes.Photo, 3, (Target, "50"), ("CameraMode", "0"), ("SquadMatePhotosCount", Yes)),
            Goal(2, QuestActionTypes.Photo, 3, (Target, "50"), ("CameraMode", "1")),
            Goal(3, QuestActionTypes.Photo, 3, (Target, "50"), ("CameraMode", "2")),
            Goal(4, QuestActionTypes.Photo, 3, (Target, "50"), ("POIVolumeFilter", "5")),
            Goal(5, QuestActionTypes.Photo, 3, (Target, "51")));
        Dictionary<long, Vector3D[]> shown = new() { [50] = [s_named, s_elsewhere] };
        raid.Photographed(Player, selfie: false, target => shown.GetValueOrDefault(target, []));
        Assert.Equal([2, 2, 0, 1, 0], quests[Player].Goals.Select(goal => goal.Total));
        Assert.Equal([2, 0, 0, 0, 0], quests[Mate].Goals.Select(goal => goal.Total));
        Assert.All(quests[Stranger].Goals, goal => Assert.Equal(0, goal.Total));

        raid.Photographed(Player, selfie: true, _ => [s_elsewhere]);
        Assert.Equal([3, 2, 1, 1, 1], quests[Player].Goals.Select(goal => goal.Total));
    }

    [Fact]
    public void What_a_player_owns_counts_while_they_are_in_the_raid()
    {
        (RaidQuests raid, Dictionary<long, PlayerQuests> quests) = Raid(Goal(1, QuestActionTypes.Obtain, 5, (QuestParameters.Item, "30")));
        raid.Owns(Player, item => item == Gun ? (4, 1) : default);
        Assert.Equal((4, 1), quests[Player].Amount(1));
        Assert.Equal((0, 0), quests[Mate].Amount(1));
        raid.Leave(Player);
        raid.Owns(Player, _ => (5, 5));
        Assert.Equal((4, 1), quests[Player].Amount(1));
    }

    // Two squadmates and a stranger, all on the same quests.
    private static (RaidQuests Raid, Dictionary<long, PlayerQuests> Quests) Raid(params IReadOnlyList<QuestGoal> quests)
    {
        RaidQuests raid = new(new QuestPlaces([(Named, Area(s_named)), (Unnamed, Area(s_unnamed, countsVisits: false))]));
        Dictionary<long, PlayerQuests> players = [];
        foreach ((long player, long[] squad) in (IReadOnlyList<(long, long[])>)[(Player, [Player, Mate]), (Mate, [Player, Mate]), (Stranger, [Stranger])])
        {
            players[player] = Accepted(quests);
            raid.Join(new QuestMember(player, squad, players[player]));
        }

        return (raid, players);
    }

    private static QuestArc Arc(ulong id, long type, Vector3D at, long? weapon) => new(id, Is(type), at, weapon is { } held ? Is(held) : static number => number == 0);

    private static Func<long, bool> Is(long id) => number => number == 0 || number == id;

    private static HashSet<long> Set(long id) => [id];
}
