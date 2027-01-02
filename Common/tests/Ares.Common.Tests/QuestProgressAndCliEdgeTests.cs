using Ares.Common.CommandLine;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Quests;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Tests;

public sealed class QuestProgressAndCliEdgeTests
{
    private const string ValidTicket = "a5b8d0b4-6e0a-4b32-9a40-0c6d4a0d3c11";

    private static InventoryItem Item(string id, long assetId = 1001, long amount = 1, double durability = 10, double maxDurability = 10) =>
        new(id, assetId, amount, [], durability, maxDurability, "", "", 0);

    [Fact]
    public void Quest_progress_valid_allows_same_goal_id_across_different_quests()
    {
        QuestProgress[] progress =
        [
            new(1, 10, 1),
            new(2, 10, 3),
            new(1, 11, 2),
        ];

        Assert.True(QuestProgressLists.Valid(progress));
    }

    [Fact]
    public void Quest_progress_valid_rejects_duplicates_invalid_ids_amounts_and_oversized_lists()
    {
        Assert.False(QuestProgressLists.Valid(null));
        Assert.False(QuestProgressLists.Valid([null!]));
        Assert.False(QuestProgressLists.Valid([new QuestProgress(0, 10, 1)]));
        Assert.False(QuestProgressLists.Valid([new QuestProgress(1, 0, 1)]));
        Assert.False(QuestProgressLists.Valid([new QuestProgress(1, 10, 0)]));
        Assert.False(QuestProgressLists.Valid([new QuestProgress(1, 10, -2)]));
        Assert.False(QuestProgressLists.Valid([new QuestProgress(1, 10, 1), new QuestProgress(1, 10, 2)]));

        QuestProgress[] max = [.. Enumerable.Range(1, QuestProgressLists.Maximum).Select(i => new QuestProgress(1, i, 1))];
        Assert.True(QuestProgressLists.Valid(max));

        QuestProgress[] tooMany = [.. max, new(1, QuestProgressLists.Maximum + 1, 1)];
        Assert.False(QuestProgressLists.Valid(tooMany));
    }

    [Fact]
    public void Accepted_quests_copy_is_immutable_and_allows_shared_goal_ids_across_quests()
    {
        List<QuestGoalAmount> firstGoals = [new(10, 1)];
        List<AcceptedQuest> source =
        [
            new(1, firstGoals),
            new(2, [new QuestGoalAmount(10, 4)]),
        ];

        IReadOnlyList<AcceptedQuest> copy = QuestProgressLists.Copy(source);
        source.Add(new AcceptedQuest(3, []));
        firstGoals.Add(new(11, 2));

        Assert.Equal(2, copy.Count);
        Assert.Single(copy[0].Goals);
        Assert.True(QuestProgressLists.Same(copy, [new(1, [new(10, 1)]), new(2, [new(10, 4)])]));
        Assert.False(QuestProgressLists.Same(copy, [new(2, [new(10, 4)]), new(1, [new(10, 1)])]));
        Assert.False(QuestProgressLists.Same(copy, [new(1, [new(10, 2)]), new(2, [new(10, 4)])]));
    }

    [Fact]
    public void Accepted_quests_copy_and_same_validate_bounds_and_nulls()
    {
        Assert.Throws<InvalidDataException>(() => QuestProgressLists.Copy(null));
        Assert.Throws<InvalidDataException>(() => QuestProgressLists.Copy([null!]));
        Assert.Throws<InvalidDataException>(() => QuestProgressLists.Copy([new(0, [])]));
        Assert.Throws<InvalidDataException>(() => QuestProgressLists.Copy([new(1, []), new(1, [])]));
        Assert.Throws<InvalidDataException>(() => QuestProgressLists.Copy([new(1, [new(0, 1)])]));
        Assert.Throws<InvalidDataException>(() => QuestProgressLists.Copy([new(1, [new(10, 0)])]));
        Assert.Throws<InvalidDataException>(() => QuestProgressLists.Copy([new(1, [new(10, 1), new(10, 2)])]));

        QuestGoalAmount[] tooManyGoals = [.. Enumerable.Range(1, QuestProgressLists.Maximum + 1).Select(i => new QuestGoalAmount(i, 1))];
        Assert.Throws<InvalidDataException>(() => QuestProgressLists.Copy([new(1, tooManyGoals)]));

        Assert.Throws<ArgumentNullException>(() => QuestProgressLists.Same(null!, []));
        Assert.Throws<ArgumentNullException>(() => QuestProgressLists.Same([], null!));
    }

    [Fact]
    public void Raid_results_validate_shared_goal_ids_and_reject_malformed_results()
    {
        RaidResult sharedGoals = new(ValidTicket, 1, 0, RaidOutcomes.Extracted, [])
        {
            Quests = [new QuestProgress(1, 50, 1), new QuestProgress(2, 50, 2)],
        };
        RaidResults.Validate(sharedGoals);

        RaidResult[] invalid =
        [
            sharedGoals with { TicketId = ValidTicket.ToUpperInvariant() },
            sharedGoals with { UserId = 0 },
            sharedGoals with { Revision = -1 },
            sharedGoals with { Experience = -1 },
            sharedGoals with { Seconds = double.NaN },
            sharedGoals with { Seconds = double.PositiveInfinity },
            sharedGoals with { Seconds = -0.1 },
            sharedGoals with { Outcome = "UNKNOWN" },
            sharedGoals with { Quests = [new QuestProgress(1, 50, 1), new QuestProgress(1, 50, 2)] },
            new(ValidTicket, 1, 0, RaidOutcomes.Lost, [new(CarriedPlaces.Backpack, 0, Item("item-1"))]),
            new(ValidTicket, 1, 0, RaidOutcomes.Extracted, [new(CarriedPlaces.MainWeapon, 1, Item("item-1"))]),
            new(ValidTicket, 1, 0, RaidOutcomes.Extracted,
            [
                new(CarriedPlaces.MainWeapon, 0, Item("item-1"))
                {
                    Mods = [new(0, Item("item-1"))],
                },
            ]),
            new(ValidTicket, 1, 0, RaidOutcomes.Extracted,
            [
                new(CarriedPlaces.MainWeapon, 0, Item("item-1"))
                {
                    Mods = [new(0, Item("mod-1", amount: 2))],
                },
            ]),
        ];

        Assert.All(invalid, result => Assert.Throws<InvalidDataException>(() => RaidResults.Validate(result)));
    }

    [Theory]
    [InlineData("--=value")]
    [InlineData("--=")]
    [InlineData("--flag=true")]
    [InlineData("--")]
    public void Command_line_parse_rejects_empty_names_and_valued_flags(string arg)
    {
        Assert.Throws<CommandLineException>(() => CommandLineArguments.Parse([arg], new HashSet<string> { "flag" }));
    }

    [Theory]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("-Infinity")]
    [InlineData("not-a-number")]
    public void Command_line_get_double_rejects_non_finite_and_invalid_values(string raw)
    {
        CommandLineArguments args = CommandLineArguments.Parse(["--ratio", raw], new HashSet<string>());
        Assert.Throws<CommandLineException>(() => args.GetDouble("ratio", 0.5));
    }

    [Fact]
    public void Command_line_typed_getters_handle_fallbacks_and_invalid_integers()
    {
        CommandLineArguments args = CommandLineArguments.Parse(["--count", "999999999999", "--rate=1.25"], new HashSet<string>());

        Assert.Equal(42, args.GetInt32("missing-int", 42));
        Assert.Equal(0.75, args.GetDouble("missing-double", 0.75));
        Assert.Equal("default", args.GetString("missing-str", "default"));
        Assert.Equal(1.25, args.GetDouble("rate", 0.5));
        Assert.Throws<CommandLineException>(() => args.GetInt32("count", 1));
    }
}
