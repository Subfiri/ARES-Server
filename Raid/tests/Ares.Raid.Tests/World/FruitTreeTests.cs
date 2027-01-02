using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>Fruit trees: a kick makes the fruit fall to the ground, where anyone can take it.</summary>
public sealed class FruitTreeTests
{
    private const string Apricot = "/BP_SalvageContainer_Apricot.";
    private const string Lemon = "/BP_SalvageContainer_Lemon.";
    private const string Olive = "/BP_SalvageContainer_Olive.";
    private const string FruitTag = "Socket.LootContainer.Nature.";

    [Theory]
    [InlineData(Apricot, "DA_Item_Consumable_Apricot")]
    [InlineData(Lemon, "DA_Item_Consumable_Lemon")]
    [InlineData(Olive, "DA_Item_Consumable_Olives")]
    public void A_kick_drops_the_fruit_next_to_the_tree_and_nothing_goes_into_the_backpack(string type, string fruit)
    {
        (ScriptedRaiders raiders, ScriptedPlayer other, LootContainer tree) = TwoAt(type);
        ScriptedPlayer first = raiders.First;
        RaidWorld raid = first.Raid;
        ContainerItem held = Assert.Single(raid.LootStates.Items(tree.Index).OfType<ContainerItem>());
        Assert.Equal(fruit, TestGameData.Items.Definitions.PlainItems.Single(item => item.UsableIndex == held.AssetIndex).TechnicalName);
        raid.LootStates.Store(tree.Index, [held with { Amount = 5 }]);
        (int, int) before = (Carried(first, held), Carried(other, held));
        int pickups = raid.Pickups.All.Count;

        raiders.Press(first, tree.Interaction);
        raiders.Run(tree.Class.AlignmentSeconds + (tree.Class.HoldSeconds / 2));
        Assert.Equal(pickups, raid.Pickups.All.Count);

        raiders.Run(HoldSeconds(tree));
        WorldPickup[] fallen = [.. raid.Pickups.All.Skip(pickups)];
        IReadOnlyList<Vector3D> places = tree.Class.DispenserLocations!;
        Assert.Equal(places.Count, fallen.Length);
        Assert.Equal(5, fallen.Sum(pickup => pickup.Item.Amount));
        Assert.InRange(fallen.Max(pickup => pickup.Item.Amount) - fallen.Min(pickup => pickup.Item.Amount), 0, 1);
        Assert.Equal(fallen.Length, fallen.Select(pickup => pickup.Item.Id).Distinct().Count());
        Assert.All(fallen, pickup => Assert.Equal(held.AssetIndex, pickup.Item.AssetIndex));
        Assert.Equal(before, (Carried(first, held), Carried(other, held)));
        Assert.Null(first.Member.Inventory.OpenLoot);

        // The tree gives nothing more in this raid, to anyone.
        Assert.Equal((true, true), (raid.LootStates.IsSpent(tree.Index), raid.LootStates.IsHidden(tree.Index)));
        Assert.Null(raid.LootStates.HoldOf(tree.Index));
        raiders.Press(first, tree.Interaction);
        raiders.Press(other, tree.Interaction);
        raiders.Run(HoldSeconds(tree));
        Assert.Equal((1, 0), (first.Channels.LootOpens, other.Channels.LootSearches));
        Assert.Equal(pickups + places.Count, raid.Pickups.All.Count);
    }

    /// <summary>The places turn with the tree, and a single fruit falls from the first of them.</summary>
    [Fact]
    public void Fruit_falls_from_the_places_of_the_tree_as_it_stands()
    {
        ScriptedPlayer session = new();
        LootContainer tree = Spawn(session, Apricot);
        LootContainer turned = tree with { Location = new Vector3D(1000, 2000, 300), Rotation = new Rotator(0, 90, 0) };
        Vector3D place = turned.At(new Vector3D(100, 20, 50));
        Assert.Equal((980, 2100, 350), (Math.Round(place.X, 6), Math.Round(place.Y, 6), Math.Round(place.Z, 6)));

        ContainerItem held = Assert.Single(session.Raid.LootStates.Items(tree.Index).OfType<ContainerItem>());
        session.Raid.LootStates.Store(tree.Index, [held with { Amount = 1 }]);
        int pickups = session.Raid.Pickups.All.Count;
        session.Raid.Dispense(tree, session.Principal.UserId, 1);
        WorldPickup fallen = Assert.Single(session.Raid.Pickups.All.Skip(pickups));
        Vector3D first = tree.At(tree.Class.DispenserLocations![0]);
        Assert.Equal((1, held.Id), (fallen.Item.Amount, fallen.Item.Id));

        // A pickup's place is rounded to whole centimetres.
        Assert.Equal((Math.Round(first.X), Math.Round(first.Y)), (fallen.Location.X, fallen.Location.Y));
        Assert.Null(Assert.Single(session.Raid.LootStates.Items(tree.Index)));
    }

    [Fact]
    public void Walking_away_from_a_kick_leaves_the_fruit_on_the_tree()
    {
        ScriptedPlayer session = new();
        LootContainer tree = Spawn(session, Olive);
        int pickups = session.Raid.Pickups.All.Count;
        (uint frame, double at) = LootTests.Reach(session, tree);
        session.Input(frame, frame + 3, tree.Interaction, tree.Interaction, tree.Prompt);
        session.Service(at);
        session.Input(frame + 3, frame + 6, focus: tree.Interaction, position: tree.Prompt, forward: 1);
        session.Service(at + tree.Class.AlignmentSeconds + tree.Class.HoldSeconds + 1);
        Assert.Equal((1, 0, 1), (session.Channels.LootSearches, session.Channels.LootOpens, session.Channels.CancelledSearches));
        Assert.Equal(pickups, session.Raid.Pickups.All.Count);
        Assert.False(session.Raid.LootStates.IsSpent(tree.Index));
    }

    /// <summary>The content gives every tree of every map its own fruit, a few of them in each raid.</summary>
    [Fact]
    public void Every_tree_of_the_maps_can_bear_fruit_and_only_some_do()
    {
        RaidGameData data = TestGameData.Raid;
        string[] tags = [.. TestGameData.Data.Maps.SelectMany(map => map.LootSockets).Select(socket => socket.ContainerTag).Where(IsFruit).Distinct().Order(StringComparer.Ordinal)];
        Assert.Equal([FruitTag + "Apricot", FruitTag + "Lemon", FruitTag + "Olive"], tags);
        Assert.All(tags, tag => Assert.InRange(data.LootSpawn.Chance(tag), 0.01, 0.99));
        IReadOnlyList<ItemDefinition> items = TestGameData.Items.Definitions.PlainItems;
        Assert.All((string[])[Apricot, Lemon, Olive], type =>
        {
            string path = Class(TestGameData.Loot, type).Container.Class;
            LootStack stack = Assert.Single(data.LootRolls.Roll(LootSocketClasses.ContainerTag(TestGameData.Loot, path)!, path, 4, PointOfInterestLootValue.Unknown, new Random(1)).Stacks);
            Assert.InRange(stack.Amount, 1, 3);
            Assert.Contains(stack.Item, items);
            Assert.Equal(1, new RaidInventory(TestGameData.Items, new PlayerLoadout(43, 0, [])).PickUp(new ContainerItem(checked((ushort)stack.Item.UsableIndex), Guid.NewGuid(), 1, 1)));
        });
    }

    /// <summary>The game places prickly pears at cacti only, and has places for loose fruit under the trees.</summary>
    [Theory]
    [InlineData("Socket.Loot.Nature.Cactus", "DA_Item_Consumable_PricklyPear")]
    [InlineData("Socket.Loot.Nature.Apricot", "DA_Item_Consumable_Apricot")]
    [InlineData("Socket.Loot.Nature.Lemon", "DA_Item_Consumable_Lemon")]
    [InlineData("Socket.Loot.Nature.Olive", "DA_Item_Consumable_Olives")]
    public void What_lies_at_a_cactus_or_under_a_fruit_tree_is_its_fruit(string tag, string fruit)
    {
        Assert.Contains(TestGameData.Data.Maps, map => map.LooseItemSockets.Any(socket => socket.Tag == tag));
        Assert.Contains(TestGameData.Data.Items.ByTechnicalName[fruit].LootPlacements, placement => placement.SocketTag == tag);
        Random random = new(1);
        LootStack?[] drawn = [.. Enumerable.Range(0, 200).Select(_ => TestGameData.Raid.LooseRolls.Roll(tag, PointOfInterestLootValue.Unknown, random))];
        Assert.All(drawn, stack => Assert.Equal((fruit, 1), (stack?.Item.TechnicalName, stack?.Amount)));
    }

    [Fact]
    public void A_kick_plays_in_the_interact_node_and_leaves_no_loot_screen_to_restage()
    {
        LootContainerClass tree = Class(TestGameData.Loot, Lemon);
        InteractNodeSource source = Assert.IsType<InteractNodeSource>(InteractNodeSource.Of(TestGameData.Data, tree.SearchAnimation, null, 0, tree.AlignmentSeconds, tree.HoldSeconds, restages: false));
        Assert.True(source.FirstClip > 0);
        Assert.True(TestGameData.Data.Movement.FindInteractionAnimation(tree.SearchAnimation!)?.FullBody);
    }

    /// <summary>Older game data does not hold where the fruit falls from. The raid runs, without fruit on the trees.</summary>
    [Fact]
    public void Trees_bear_nothing_on_game_data_without_the_places()
    {
        LootContainerClass tree = Class(TestGameData.Loot, Apricot);
        Assert.True(LootSocketClasses.LacksPlaces(tree with { DispenserLocations = null }));
        Assert.False(LootSocketClasses.LacksPlaces(tree with { DispenserLocations = [default] }));
        Assert.False(LootSocketClasses.LacksPlaces(tree with { Acquisition = LootAcquisitionMethod.AutoFill, DispenserLocations = null }));

        bool old = tree.DispenserLocations is null;
        Assert.Equal(old, TestGameData.Raid.LacksFruitPlaces);
        Assert.Equal(old, LootSocketClasses.Served(TestGameData.Loot, tree.Container.Class) is null);
        LootSpawnRules every = LootSpawnRules.Of(TestGameData.Dam, TestGameData.Raid.LootSpawn);
        int trees = new ScriptedPlayer(lootRules: every).Raid.Loot.Containers.Count(container => container.Class.Acquisition == LootAcquisitionMethod.Dispenser);
        Assert.InRange(trees, 0, old ? 0 : TestGameData.Dam.LootSockets.Count(socket => IsFruit(socket.ContainerTag)));
    }

    private static bool IsFruit(string tag) => tag is FruitTag + "Apricot" or FruitTag + "Lemon" or FruitTag + "Olive";

    private static LootContainerClass Class(LootData loot, string name) => loot.ContainerClasses.Single(type => type.Container.Class.Contains(name, StringComparison.Ordinal));

    // A tree where the cabinet stands.
    private static LootContainer Spawn(ScriptedPlayer session, string name)
    {
        LootContainerClass type = Class(TestGameData.Loot, name);
        Assert.SkipWhen(LootSocketClasses.LacksPlaces(type), "The game data was extracted before it had the places fruit falls from");
        LootContainer cabinet = LootTests.Cabinet(session);
        return Assert.IsType<LootContainer>(session.Raid.Loot.Spawn(type, cabinet.Location with { Z = cabinet.Location.Z + 100 }, cabinet.Rotation));
    }

    // Two players of one raid who stand at a tree and have it.
    private static (ScriptedRaiders Raiders, ScriptedPlayer Other, LootContainer Tree) TwoAt(string name)
    {
        ScriptedRaiders raiders = new(new ScriptedPlayer());
        ScriptedPlayer other = raiders.Join(43);
        LootContainer tree = Spawn(raiders.First, name);
        raiders.StandAt(raiders.First, tree.Prompt);
        raiders.StandAt(other, tree.Prompt);
        for (int step = 0; step < 100 && !(raiders.First.Channels.HasLoot(tree.Index) && other.Channels.HasLoot(tree.Index)); step++)
        {
            raiders.Run(0.5);
        }

        Assert.True(raiders.First.Channels.HasLoot(tree.Index) && other.Channels.HasLoot(tree.Index));
        return (raiders, other, tree);
    }

    // Until a kick is over and the character is free for the next.
    private static double HoldSeconds(LootContainer tree) => tree.Class.AlignmentSeconds + tree.Class.HoldSeconds + PlayerChannels.BreachEndingSeconds + 0.5;

    private static int Carried(ScriptedPlayer session, ContainerItem item) => session.Member.Inventory.Carrying(new HashSet<ushort> { item.AssetIndex });
}
