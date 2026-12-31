using Ares.Common.Game.Quests;
using Ares.Raid.World.Quests;
using Ares.Structs.Backend.Progression;
using static Ares.Raid.Tests.Quests.QuestGoals;

namespace Ares.Raid.Tests.Quests;

/// <summary>Which goals of a player's quests are open during a raid, and what the player keeps of them.</summary>
public sealed class PlayerQuestsTests
{
    private const int Root = 100;
    private const long Item = 77;

    [Fact]
    public void All_goals_of_a_plain_group_are_open_until_they_are_done()
    {
        PlayerQuests quests = Accepted(Group(Root, QuestGoalKind.AllOf, Use(1, 2), Use(2)));
        Assert.Equal([1, 2], quests.OpenGoals());

        Do(quests, 1);
        Assert.Equal([1, 2], quests.OpenGoals());
        Do(quests, 1);
        Assert.Equal([2], quests.OpenGoals());
        Assert.Equal([new QuestProgress(1, 1, 2)], quests.Finish(extracted: false));
    }

    [Fact]
    public void A_sequence_opens_the_next_goal_once_the_one_before_is_done_and_optional_ones_hold_nothing_up()
    {
        PlayerQuests quests = Accepted(Group(Root, QuestGoalKind.Sequence, Use(1), Use(2) with { Optional = true }, Use(3), Use(4)));
        Assert.Equal([1], quests.OpenGoals());

        Do(quests, 1);
        Assert.Equal([2, 3], quests.OpenGoals());
        Do(quests, 3);
        Assert.Equal([2, 4], quests.OpenGoals());
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public void Getting_out_of_the_raid_counts_once(bool extracted, int times)
    {
        PlayerQuests quests = Accepted(new QuestGoal(1, QuestGoalKind.Atomic, new QuestAction(QuestActionTypes.Extract, 2, [], new Dictionary<string, string>()), [], 0, false, false, false));
        Assert.Equal([1], quests.OpenGoals());

        IReadOnlyList<QuestProgress> kept = quests.Finish(extracted);

        Assert.Equal(times, kept.Sum(goal => goal.Amount));
        Assert.Same(kept, quests.Finish(extracted: true));
    }

    [Fact]
    public void A_goal_the_player_brought_done_is_closed_and_not_reported()
    {
        PlayerQuests quests = Accepted(new Dictionary<int, int> { [1] = 1, [2] = 1 }, Group(Root, QuestGoalKind.Sequence, Use(1), Use(2, 3)));
        Assert.Equal([2], quests.OpenGoals());
        Assert.Equal((1, 1), quests.Amount(2));
        Assert.Empty(quests.Finish(extracted: true));

        quests = Accepted(new Dictionary<int, int> { [1] = 1, [2] = 1 }, Group(Root, QuestGoalKind.Sequence, Use(1), Use(2, 3)));
        Do(quests, 2);
        Assert.Equal([new QuestProgress(1, 2, 2)], quests.Finish(extracted: true));
    }

    [Fact]
    public void A_goal_raids_cannot_count_yet_is_done_at_its_turn_and_never_reported()
    {
        PlayerQuests quests = Accepted(Group(Root, QuestGoalKind.Sequence, Use(1), Use(2, 3) with { NotCounted = true }, Use(3)));
        Assert.Equal([1], quests.OpenGoals());
        Assert.Equal((0, 0), quests.Amount(2));

        Do(quests, 1);
        Assert.Equal([3], quests.OpenGoals());
        Assert.Equal((3, 3), quests.Amount(2));
        Assert.Equal([1, 2], quests.Changed.Select(goal => goal.Goal.Id));
        Assert.Equal([new QuestProgress(1, 1, 1)], quests.Finish(extracted: true));
    }

    [Fact]
    public void A_choice_closes_once_one_way_is_done()
    {
        PlayerQuests quests = Accepted(Group(Root, QuestGoalKind.AnyOf, Use(1), Use(2)));
        Do(quests, 2);
        Assert.Empty(quests.OpenGoals());
    }

    [Fact]
    public void Of_an_exclusive_choice_only_the_way_begun_goes_on()
    {
        PlayerQuests quests = Accepted(Group(Root, QuestGoalKind.AnyOfExclusive, Use(1, 2), Use(2, 2)));
        Assert.Equal([1, 2], quests.OpenGoals());
        Do(quests, 2);
        Assert.Equal([2], quests.OpenGoals());
    }

    [Fact]
    public void A_group_that_needs_some_of_its_goals_closes_with_the_last_of_those()
    {
        PlayerQuests quests = Accepted(Group(Root, QuestGoalKind.NOf, Use(1), Use(2), Use(3)) with { RequiredCount = 2 });
        Do(quests, 1);
        Assert.Equal([2, 3], quests.OpenGoals());
        Do(quests, 3);
        Assert.Empty(quests.OpenGoals());
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void A_group_for_one_raid_starts_anew_and_leaves_nothing_unless_it_is_done(bool finished, bool extracted)
    {
        QuestGoal inOneRaid = Group(Root, QuestGoalKind.Sequence, Use(1), Use(2)) with { InOneRaid = true };
        PlayerQuests quests = Accepted(new Dictionary<int, int> { [1] = 1 }, inOneRaid);
        Assert.Equal((0, 0), quests.Amount(1));
        Assert.Equal([1], quests.OpenGoals());

        Do(quests, 1);
        if (finished)
        {
            Do(quests, 2);
        }

        // The player had the first goal already.
        Assert.Equal(finished ? [new QuestProgress(1, 2, 1)] : [], quests.Finish(extracted));
    }

    [Fact]
    public void A_visit_that_needs_an_extraction_opens_what_comes_next_but_is_lost_with_the_raid()
    {
        QuestGoal tree = Group(Root, QuestGoalKind.Sequence, Goal(1, QuestActionTypes.VisitPoi, 1, (Place, "5"), ("ExtractionRequired", Yes)), Use(2));
        PlayerQuests lost = Accepted(tree);
        PlayerQuests home = Accepted(tree);
        foreach (PlayerQuests quests in (PlayerQuests[])[lost, home])
        {
            Assert.True(quests.Change(quests.Goals[0], goal => goal.Advance(1, secured: !goal.Goal.NeedsExtraction)));
            Assert.Equal((1, 0), quests.Amount(1));
            Assert.Contains(2, quests.OpenGoals());
        }

        Assert.Empty(lost.Finish(extracted: false));
        Assert.Equal([new QuestProgress(1, 1, 1)], home.Finish(extracted: true));
    }

    [Fact]
    public void Nothing_counts_after_the_players_raid_ended()
    {
        PlayerQuests quests = Accepted(Use(1, 5));
        Do(quests, 1);
        IReadOnlyList<QuestProgress> end = quests.Finish(extracted: false);

        Assert.False(quests.Change(quests.Goals[0], goal => goal.Advance(1)));
        Assert.Empty(quests.Open);
        Assert.Same(end, quests.Finish(extracted: true));
    }

    [Fact]
    public void Owned_items_go_up_and_down_and_are_never_reported()
    {
        PlayerQuests quests = Accepted(Group(Root, QuestGoalKind.Sequence, Goal(1, QuestActionTypes.Obtain, 5, (QuestParameters.Item, "77")), Use(2)));
        Assert.Equal([Item], quests.Items);

        Assert.True(quests.Own(Item, 9, 2));
        Assert.Equal((5, 2), quests.Amount(1));
        Assert.Contains(2, quests.OpenGoals());
        Assert.True(quests.Own(Item, 3, 2));
        Assert.Equal((3, 2), quests.Amount(1));
        Assert.DoesNotContain(2, quests.OpenGoals());
        Assert.False(quests.Own(Item, 3, 2));
        Assert.False(quests.Own(Item + 1, 3, 2));
        Assert.Empty(quests.Finish(extracted: true));
    }

    [Theory]
    [InlineData(QuestActionTypes.KillEnemy, 8L, RaidGoalKind.Kill)]
    [InlineData(QuestActionTypes.KillEnemy, 9L, RaidGoalKind.None)]
    [InlineData(QuestActionTypes.KillEnemy, null, RaidGoalKind.Kill)]
    [InlineData(QuestActionTypes.Obtain, 9L, RaidGoalKind.Own)]
    public void A_goal_only_counts_on_its_maps_unless_it_is_about_what_the_player_owns(string type, long? map, RaidGoalKind kind)
    {
        QuestGoal goal = Goal(1, type);
        Assert.Equal(kind, RaidGoal.Of(goal with { Action = goal.Action! with { MapIds = [7, 8] } }, map).Kind);
        Assert.NotEqual(RaidGoalKind.None, RaidGoal.Of(goal, map).Kind);
    }

    [Fact]
    public void A_goals_parameters_are_read_as_the_game_means_them()
    {
        // The squad counts for a visit unless the goal says otherwise, for a use only when it says so, and for a ping never.
        Assert.True(Read(QuestActionTypes.VisitPoi).SquadCounts);
        Assert.False(Read(QuestActionTypes.VisitPoi, (Squad, No)).SquadCounts);
        Assert.False(Read(QuestActionTypes.Interact).SquadCounts);
        Assert.True(Read(QuestActionTypes.Interact, (Squad, Yes)).SquadCounts);
        Assert.False(Read(QuestActionTypes.Ping, (Squad, Yes)).SquadCounts);

        // Damage is about ARCs, raiders or both.
        Assert.Equal([(false, false), (true, false), (false, true), (true, true)], Enumerable.Range(0, 4)
            .Select(type => Read(QuestActionTypes.Damage, ("EnemyTargetType", $"{type}"))).Select(goal => (goal.ArcDamageCounts, goal.RaiderDamageCounts)));
        Assert.Equal(RaidGoalKind.None, Read(QuestActionTypes.Damage).Kind);
        Assert.Equal(RaidGoalKind.Damage, Read(QuestActionTypes.Damage, ("EnemyTargetType", "2")).Kind);

        // A photo has names of its own for the place, the squad and the direction.
        RaidGoal photo = Read(QuestActionTypes.Photo, (Target, "7"), ("POIVolumeFilter", "5"), ("SquadMatePhotosCount", Yes), ("CameraMode", "2"));
        Assert.Equal((RaidGoalKind.Photo, 7, 5, true, PhotoDirection.Selfie), (photo.Kind, photo.Target, photo.Place, photo.SquadCounts, photo.PhotoDirection));
        Assert.Equal((false, PhotoDirection.Any), (Read(QuestActionTypes.Photo, (Squad, Yes)).SquadCounts, Read(QuestActionTypes.Photo).PhotoDirection));

        // What a visit is about is its place.
        Assert.Equal((5, 0), (Read(QuestActionTypes.VisitPoi, (Place, "5")).Target, Read(QuestActionTypes.VisitPoi, (Place, "5")).Place));
        Assert.Equal((7, 5), (Read(QuestActionTypes.KillEnemy, (Target, "7"), (Place, "5")).Target, Read(QuestActionTypes.KillEnemy, (Target, "7"), (Place, "5")).Place));
    }

    private static RaidGoal Read(string type, params IReadOnlyList<(string Name, string Value)> parameters) => RaidGoal.Of(Goal(1, type, 1, parameters));

    private static QuestGoal Use(int id, int amount = 1) => Goal(id, QuestActionTypes.Interact, amount, (Target, "9"));

    private static void Do(PlayerQuests quests, int goal) => Assert.True(quests.Change(quests.Goals.Single(progress => progress.Goal.Id == goal), progress => progress.Advance(1)));
}
