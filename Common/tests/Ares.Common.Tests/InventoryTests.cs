using Ares.Common.Game.Inventory;
using Ares.Common.Game.Quests;
using Ares.Common.Game.Skills;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Tests;

public sealed class InventoryTests
{
    private static InventoryItem Item(string id, params string[] slots) => new(id, 42, 1, slots, 0, 0, "", "test", 0);

    [Fact]
    public void Menu_frames_can_exceed_the_raid_item_bound_without_expanding_the_handoff_limit()
    {
        InventoryItem[] items = [.. Enumerable.Range(0, InventorySnapshots.MaximumItems + 1).Select(index => Item(index.ToString(System.Globalization.CultureInfo.InvariantCulture)))];
        InventorySnapshot snapshot = InventorySnapshots.Copy(new InventorySnapshot(1, 0, items, ["0"]));
        Assert.Single(InventorySnapshots.Loadout(snapshot).Items);
        Assert.Throws<InvalidDataException>(() => InventorySnapshots.Copy(new PlayerLoadout(1, 0, items)));
        InventoryItem[] largeTree = [items[0] with { Slots = [.. items.Skip(1).Select(item => item.InstanceId)] }, .. items.Skip(1)];
        Assert.Throws<InvalidDataException>(() => InventorySnapshots.Loadout(snapshot with { Items = largeTree }));
        InventoryItem[] oversized = [.. Enumerable.Range(0, InventorySnapshots.MaximumSnapshotItems + 1).Select(index => Item(index.ToString(System.Globalization.CultureInfo.InvariantCulture)))];
        Assert.Throws<InvalidDataException>(() => InventorySnapshots.Copy(new InventorySnapshot(1, 0, oversized, [])));
    }

    [Fact]
    public void Loadout_selects_complete_trees_and_does_not_share_mutable_lists()
    {
        string[] slots = ["carried"];
        InventoryItem[] items = [Item("loadout", slots), Item("carried"), Item("stash")];
        InventorySnapshot snapshot = InventorySnapshots.Copy(new InventorySnapshot(1, 7, items, ["loadout"]));
        PlayerLoadout loadout = InventorySnapshots.Loadout(snapshot);
        slots[0] = "stash";
        items[1] = Item("replacement");

        Assert.Equal(["loadout", "carried"], loadout.Items.Select(item => item.InstanceId));
        Assert.Equal(["carried"], loadout.Items[0].Slots);
        Assert.Equal(7, loadout.Revision);
        Assert.Equal("carried", snapshot.Items[1].InstanceId);
        Assert.Throws<NotSupportedException>(() => ((IList<InventoryItem>)snapshot.Items)[0] = Item("changed"));
    }

    [Fact]
    public void Invalid_item_graphs_are_rejected()
    {
        InventoryItem[][] graphs =
        [
            [Item("duplicate"), Item("duplicate")],
            [Item("root", "missing")],
            [Item("a", "child"), Item("b", "child"), Item("child")],
            [Item("a", "b"), Item("b", "a")],
            [Item("self", "self")],
            [Item("bad") with { Amount = 0 }],
            [Item("bad") with { Durability = double.NaN }],
            [Item("bad") with { Durability = 2, MaxDurability = 1 }],
            [Item("bad") with { Slots = [null!] }],
            [null!],
        ];
        Assert.All(graphs, items => Assert.Throws<InvalidDataException>(() =>
            InventorySnapshots.Copy(new InventorySnapshot(1, 0, items, []))));
        Assert.Throws<InvalidDataException>(() => InventorySnapshots.Copy(new InventorySnapshot(1, 0, [Item("a", "b"), Item("b")], ["b"])));
        Assert.Throws<InvalidDataException>(() => InventorySnapshots.Copy(new InventorySnapshot(1, 0, [Item("a")], ["a", "a"])));
    }

    [Fact]
    public void Loadout_carries_the_quests_and_a_retry_compares_them()
    {
        PlayerLoadout loadout = new(1, 7, [Item("root")]) { Quests = [new AcceptedQuest(5, [new QuestGoalAmount(51, 2)])], QuestItemsInStash = [new ItemAssetAmount(42, 3)] };
        PlayerLoadout copy = InventorySnapshots.Copy(loadout);

        Assert.True(InventorySnapshots.Same(loadout, copy));
        PlayerLoadout[] others =
        [
            loadout with { Quests = [new AcceptedQuest(5, [new QuestGoalAmount(51, 3)])] },
            loadout with { Quests = [new AcceptedQuest(6, [new QuestGoalAmount(51, 2)])] },
            loadout with { QuestItemsInStash = [] },
        ];
        Assert.All(others, other => Assert.False(InventorySnapshots.Same(loadout, other)));
        Assert.All(others, other => Assert.NotEqual(InventorySnapshots.Receipt(loadout), InventorySnapshots.Receipt(other)));
        PlayerLoadout[] broken =
        [
            loadout with { Quests = null! },
            loadout with { Quests = [new AcceptedQuest(5, []), new AcceptedQuest(5, [])] },
            loadout with { Quests = [new AcceptedQuest(5, [new QuestGoalAmount(51, 0)])] },
            loadout with { QuestItemsInStash = [new ItemAssetAmount(42, 0)] },
            loadout with { QuestItemsInStash = [new ItemAssetAmount(42, 1), new ItemAssetAmount(42, 1)] },
        ];
        Assert.All(broken, other => Assert.Throws<InvalidDataException>(() => InventorySnapshots.Copy(other)));
    }

    [Fact]
    public void Loadout_carries_the_buff_and_a_retry_compares_it()
    {
        PlayerLoadout loadout = new(1, 7, [Item("root")]) { Bonuses = new RaidBonuses(0.05, 0.1) };

        Assert.Equal(new RaidBonuses(0.05, 0.1), InventorySnapshots.Copy(loadout).Bonuses);
        Assert.True(InventorySnapshots.Same(loadout, InventorySnapshots.Copy(loadout)));
        Assert.False(InventorySnapshots.Same(loadout, loadout with { Bonuses = RaidBonuses.None }));
        RaidBonuses[] broken = [new(-0.1, 0), new(0, double.NaN), new(double.PositiveInfinity, 0), null!];
        Assert.All(broken, bonuses => Assert.Throws<InvalidDataException>(() => InventorySnapshots.Copy(loadout with { Bonuses = bonuses })));
    }

    [Fact]
    public void Loadout_carries_the_codex_texts_to_find_and_a_retry_compares_them()
    {
        PlayerLoadout loadout = new(1, 7, [Item("root")]) { LockedCodexTexts = [5, 6] };
        PlayerLoadout copy = InventorySnapshots.Copy(loadout);

        Assert.Equal([5, 6], copy.LockedCodexTexts);
        Assert.True(InventorySnapshots.Same(loadout, copy));
        Assert.False(InventorySnapshots.Same(loadout, loadout with { LockedCodexTexts = [5] }));
        Assert.NotEqual(InventorySnapshots.Receipt(loadout), InventorySnapshots.Receipt(loadout with { LockedCodexTexts = [5] }));
        int[][] broken = [[5, 5], [0], null!];
        Assert.All(broken, texts => Assert.Throws<InvalidDataException>(() => InventorySnapshots.Copy(loadout with { LockedCodexTexts = texts })));
    }

    [Fact]
    public void Loadout_carries_the_skills_and_a_retry_compares_them()
    {
        InventorySnapshot snapshot = new(1, 7, [Item("root")], ["root"]);
        List<SkillRank> skills = [new(5, 2)];
        PlayerLoadout loadout = InventorySnapshots.Loadout(snapshot, skills);
        skills.Clear();

        Assert.Equal([new SkillRank(5, 2)], loadout.Skills);
        Assert.Empty(InventorySnapshots.Loadout(snapshot).Skills);
        Assert.True(InventorySnapshots.Same(loadout, InventorySnapshots.Copy(loadout)));
        PlayerLoadout raised = loadout with { Skills = [new SkillRank(5, 3)] };
        Assert.False(InventorySnapshots.Same(loadout, raised));
        Assert.NotEqual(InventorySnapshots.Receipt(loadout), InventorySnapshots.Receipt(raised));
        Assert.Throws<InvalidDataException>(() => InventorySnapshots.Copy(loadout with { Skills = [new SkillRank(5, 0)] }));
        Assert.Throws<InvalidDataException>(() => InventorySnapshots.Copy(loadout with { Skills = null! }));
    }

    [Fact]
    public void Loadout_carries_the_equipped_item_skins_and_a_retry_compares_them()
    {
        Dictionary<long, long> skins = new() { [-100] = 200, [300] = -400 };
        PlayerLoadout loadout = new(1, 7, [Item("root")]) { EquippedItemSkins = skins };
        PlayerLoadout copy = InventorySnapshots.Copy(loadout);
        skins.Clear();

        Assert.Equal(2, copy.EquippedItemSkins.Count);
        Assert.Equal(200, copy.EquippedItemSkins[-100]);
        Assert.Equal(-400, copy.EquippedItemSkins[300]);
        Assert.True(InventorySnapshots.Same(copy, InventorySnapshots.Copy(copy)));

        PlayerLoadout reordered = copy with { EquippedItemSkins = new Dictionary<long, long> { [300] = -400, [-100] = 200 } };
        Assert.True(InventorySnapshots.Same(copy, reordered));
        Assert.Equal(InventorySnapshots.Receipt(copy), InventorySnapshots.Receipt(reordered));

        PlayerLoadout[] others =
        [
            copy with { EquippedItemSkins = new Dictionary<long, long> { [-100] = 201, [300] = -400 } },
            copy with { EquippedItemSkins = new Dictionary<long, long> { [-100] = 200 } },
            copy with { EquippedItemSkins = new Dictionary<long, long>() },
        ];
        Assert.All(others, other => Assert.False(InventorySnapshots.Same(copy, other)));
        Assert.All(others, other => Assert.NotEqual(InventorySnapshots.Receipt(copy), InventorySnapshots.Receipt(other)));

        PlayerLoadout[] broken =
        [
            copy with { EquippedItemSkins = null! },
            copy with { EquippedItemSkins = new Dictionary<long, long> { [0] = 200 } },
            copy with { EquippedItemSkins = new Dictionary<long, long> { [-100] = 0 } },
        ];
        Assert.All(broken, other => Assert.Throws<InvalidDataException>(() => InventorySnapshots.Copy(other)));
    }

    [Fact]
    public void Loadout_retries_compare_contents_and_player_identity()
    {
        PlayerLoadout original = new(42, 3, [Item("a", "b"), Item("b")]);
        Assert.True(InventorySnapshots.Same(original, InventorySnapshots.Copy(original)));
        Assert.True(InventorySnapshots.Same(original, original with { Items = [.. original.Items.Reverse()] }));
        Assert.Equal(InventorySnapshots.Receipt(original), InventorySnapshots.Receipt(original with { Items = [.. original.Items.Reverse()] }));
        Assert.False(InventorySnapshots.Same(original, original with { Revision = 4 }));
        Assert.False(InventorySnapshots.Same(original, original with { Items = [original.Items[0], Item("b") with { Amount = 2 }] }));
        Assert.NotEqual(InventorySnapshots.Receipt(original), InventorySnapshots.Receipt(original with { Items = [original.Items[0], Item("b") with { Amount = 2 }] }));
        Assert.Throws<InvalidDataException>(() => InventorySnapshots.ForPlayers([42], [original with { UserId = 43 }]));
        Assert.Throws<InvalidDataException>(() => InventorySnapshots.ForPlayers([42], []));
        Assert.Empty(Assert.Single(InventorySnapshots.ForPlayers([42], null)).Items);
    }
}
