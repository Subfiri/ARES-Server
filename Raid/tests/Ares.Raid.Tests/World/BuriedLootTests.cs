using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>Players who find buried loot and dig it up on a made-up map, through their connections.</summary>
public sealed class BuriedLootTests
{
    private const string Cell = "/Game/Synthetic/Cells/BuriedLoot";
    private const long Other = 43;

    // The first containers: one that is searched after it came up, and one that only gives an item.
    private const int Box = 0;
    private const int Single = 1;
    private const int Many = 40;

    // How far apart they lie, in centimetres.
    private const double Apart = 700;

    private static readonly Lazy<RaidGameData> s_raid = new(() => SyntheticHarvester.EmptyMap(Cell, content => content with
    {
        DynamicLootSpawners = [Spawner("AmmoBox", 1), Spawner("SpawnItem", 2), .. Enumerable.Range(3, Many).Select(place => Spawner("Suitcase", place))],
    }), LazyThreadSafetyMode.ExecutionAndPublication);

    [Fact]
    public void A_container_is_searched_only_after_who_found_it_dug_it_up()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        LootContainer box = At(raid, player, Box);
        BunkerInteraction dig = box.Buried!.Dig;
        raid.Press(player, box.Interaction);
        raid.Press(player, box.DigInteraction);
        raid.Run(dig.AlignmentSeconds + dig.HoldSeconds + 1);
        Assert.True(player.Raid.Buried.IsBuried(box));
        Assert.Null(player.Member.Inventory.OpenLoot);

        player.Raid.Buried.Find(Box, player.Member.Id);
        raid.Run(0.5);
        Assert.Equal([box.DigInteraction], player.Raid.Buried.FoundBy(player.Member.Id).Select(index => player.Raid.Loot.Containers[index].DigInteraction));
        Assert.Equal(CurrentInteractionState.Idle, DigState(player, box));
        raid.Press(player, box.DigInteraction);
        raid.Run(dig.AlignmentSeconds + dig.HoldSeconds - 1);
        Assert.Equal(CurrentInteractionState.Ongoing, DigState(player, box));
        Assert.True(player.Raid.Buried.IsBuried(box));
        raid.Run(2);
        Assert.False(player.Raid.Buried.IsBuried(box));
        Assert.Equal(CurrentInteractionState.SuccessDisabled, DigState(player, box));

        raid.Press(player, box.Interaction);
        raid.Run(2);
        Assert.NotNull(player.Member.Inventory.OpenLoot);
        Assert.Contains("dug=1 found=0 own=1", player.Channels.BuriedLoot, StringComparison.Ordinal);
    }

    [Fact]
    public void Digging_goes_on_where_the_last_one_stopped()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        LootContainer box = At(raid, player, Box);
        ScriptedPlayer other = raid.Join(Other);
        other.Member.Vanished = true;
        At(raid, other, Box);
        BunkerInteraction dig = box.Buried!.Dig;
        player.Raid.Buried.Find(Box, player.Member.Id);
        player.Raid.Buried.Find(Box, Other);
        raid.Run(0.5);
        raid.Press(player, box.DigInteraction);
        raid.Run(dig.AlignmentSeconds + 4);

        // One digs at a time.
        raid.Press(other, box.DigInteraction);
        raid.Run(0.5);
        Assert.False(player.Raid.Buried.Digs(Box, Other));
        raid.Move(player);
        raid.Run(0.5);
        Assert.False(player.Raid.Buried.Digs(Box, player.Member.Id));
        Assert.InRange(player.Raid.Buried.Digging(Box).HoldSeconds, 0.5, dig.HoldSeconds - 3);

        raid.Press(other, box.DigInteraction);
        raid.Run(dig.AlignmentSeconds + 3);
        Assert.False(player.Raid.Buried.IsBuried(box));
    }

    [Fact]
    public void A_single_item_comes_to_lie_on_the_ground()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        LootContainer single = player.Raid.Loot.Containers[Single];
        Assert.True(single.GivesOneItem);
        ContainerItem held = Assert.Single(player.Raid.LootStates.Items(Single).OfType<ContainerItem>());
        int before = player.Raid.Pickups.All.Count;
        Dig(raid, player, Single);

        WorldPickup pickup = Assert.Single(player.Raid.Pickups.All.Skip(before));
        Assert.Equal(held.AssetIndex, pickup.Item.AssetIndex);
        Assert.InRange(double.Hypot(pickup.Location.X - single.Location.X, pickup.Location.Y - single.Location.Y), 0, 150);
        raid.Press(player, single.Interaction);
        raid.Run(1);
        Assert.Null(player.Member.Inventory.OpenLoot);
        Assert.DoesNotContain(player.Raid.LootStates.Items(Single), item => item is not null);
    }

    [Fact]
    public void Some_containers_bring_up_a_Tick_or_a_mine()
    {
        ScriptedRaiders raid = new(Player());
        RaidWorld world = raid.First.Raid;
        long digger = raid.First.Member.Id;
        for (int index = Single + 1; index < Single + 1 + Many; index++)
        {
            world.Buried.Find(index, digger);
            Assert.True(world.Buried.TryDig(index, digger, raid.World));
        }

        raid.Run(world.Loot.Containers[Single + 1].Buried!.Dig.HoldSeconds + 1);
        Assert.Equal(Many, world.Buried.DugUp);
        int mines = world.BuriedMines.All.Count;
        int ticks = world.Arcs.All.Count(arc => arc.Class == TickArc.Class);
        Assert.InRange(mines, 1, Many / 2);
        Assert.InRange(ticks, 1, Many / 2);
        Assert.InRange(mines + ticks, Many / 10, Many * 6 / 10);
        Assert.All(world.BuriedMines.All, mine => Assert.Contains(world.Loot.Containers, container => container.Location == mine.Location));
    }

    [Fact]
    public void A_raider_disarms_a_mine_and_another_sets_one_off()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        RaidWorld world = player.Raid;
        player.Member.Vanished = false;
        Vector3D start = player.Member.Spawn.Location;
        Vector3D ground = start with { Z = start.Z - 90 };
        BuriedMine first = world.BuriedMines.Lay(ground with { X = ground.X + 200 }, default, raid.World)!;
        raid.Run(1);
        Assert.Contains("mines=1 ready=1", player.Channels.BuriedLoot, StringComparison.Ordinal);
        raid.Press(player, BuriedMineBunches.DisarmInteraction(first.Index));
        raid.Run(0.2);

        // The clients that have the mine are told since when somebody disarms it.
        BuriedMineView view = new(StepOnMineState.Armed, world.BuriedMines.All[first.Index].Hold!.Value.PressedAt);
        byte[] shown = world.BuriedMineBunches.UpdateBunch(first.Index, 0, default, view).Payload;
        Assert.NotEqual(shown, world.BuriedMineBunches.UpdateBunch(first.Index, 0, default, view with { DisarmedSince = null }).Payload);
        Assert.Single(player.Sent, bunch => world.Channels.BuriedMines.Contains(bunch.Channel) && bunch.Payload.SequenceEqual(shown));
        Assert.True(((IPlayerChannelsContext)player.Channels).HasInteraction(BuriedMineBunches.DisarmInteraction(first.Index)));

        raid.Run(world.BuriedMines.Mine!.Disarm.AlignmentSeconds + world.BuriedMines.Mine.Disarm.HoldSeconds + 0.5);
        Assert.Equal(StepOnMineState.Disarmed, world.BuriedMines.All[first.Index].State);

        BuriedMine second = world.BuriedMines.Lay(ground, default, raid.World)!;
        raid.Run(2);
        Assert.Equal(StepOnMineState.Triggered, world.BuriedMines.All[second.Index].State);
        Assert.True(player.Member.Vitals.IsFullHealth);
        raid.StandAt(player, start with { X = start.X + 250 });
        Assert.Equal(StepOnMineState.Detonated, world.BuriedMines.All[second.Index].State);
        raid.Run(BuriedMines.GoneAfter + 1);
        Assert.Contains(player.Sent, bunch => world.Channels.BuriedMines.Contains(bunch.Channel) && bunch.CloseReason is not null);
    }

    [Fact]
    public void A_detector_shows_how_near_the_nearest_buried_container_is_and_where()
    {
        RaidWorld raid = Player().Raid;
        BuriedLootStates buried = raid.Buried;
        LootContainer box = raid.Loot.Containers[Box];
        MetalDetector detector = raid.GameData.Data.BuriedLoot!.Detectors[0];
        Vector3D near = box.Location with { X = box.Location.X - 100 };

        Assert.Equal(new Detection(1, 1, Box), buried.Detect(detector, near, 0));
        Assert.Equal(0, buried.Detect(detector, near, Math.PI).Direction, 6);
        Assert.Equal(0.5, buried.Detect(detector, near, Math.PI / 2).Direction, 6);
        Vector3D halfway = box.Location with { X = box.Location.X - ((detector.NearRange + detector.FarRange) / 2) };
        Assert.Equal(0.5, buried.Detect(detector, halfway, 0).Amount, 6);
        Assert.Equal(default, buried.Detect(detector, box.Location with { X = box.Location.X - detector.FarRange - 1 }, 0));
    }

    [RealDataFact]
    public void Holding_the_detector_on_a_buried_container_lets_only_its_owner_dig()
    {
        RaidGameData data = s_raid.Value;
        Assert.SkipWhen(data.Data.BuriedLoot is null, "the game data is older than the buried loot");
        long asset = data.Data.Items.ByTechnicalName[data.Data.BuriedLoot!.Detectors[0].TechnicalName].AssetId;
        ScriptedPlayer player = new(loadout: GadgetTests.AddGadget(WeaponTests.WithWeapons(), asset, 0), lootRules: Rules(), gameData: data) { Member = { Vanished = true } };
        player.Possess();
        ScriptedPlayer other = new(player, Other) { Member = { Vanished = true } };
        other.Possess();
        LootContainer box = player.Raid.Loot.Containers[Box];
        Vector3D near = box.Location with { X = box.Location.X - 100 };
        (uint frame, double at) = player.Settle(30, 100, near);
        other.Settle(30, 100, near);
        at += SpawnInEffect.Seconds;
        player.Equip(frame + 1, player.Player.HeldItems[player.Member.Inventory.Containers[player.Member.Inventory.Belt].Items[0]!.Id], 1);

        const ulong Up = 1UL << WeaponProtocol.AllowPrimaryBit;
        const ulong Down = Up | (1UL << WeaponProtocol.FireDownBit);
        Go(60, _ => Up);
        Assert.Empty(player.Raid.Buried.FoundBy(player.Member.Id));
        Go(30, step => step == 0 ? Down | (1UL << WeaponProtocol.FirePressedBit) : Down);
        Assert.NotNull(player.Member.Weapons.DetectorOn);
        Assert.Equal([Box], player.Raid.Buried.FoundBy(player.Member.Id));
        Assert.Empty(player.Raid.Buried.FoundBy(Other));
        ChannelBunch access = Bunches.Actor(ChannelLayout.Pawn, player.Raid.State.InteractorAccess(player.Player, SpecialAccess.None with { Found = [box.DigInteraction] }).Write);
        Assert.Contains(player.Sent, bunch => bunch.Channel == access.Channel && bunch.PayloadBits == access.PayloadBits && bunch.Payload.SequenceEqual(access.Payload));
        return;

        void Go(int steps, Func<int, ulong> controls)
        {
            for (int step = 0; step < steps; step++)
            {
                player.Input(frame, frame + 1, position: near, weaponFlags: controls(step));
                frame++;
                at += PawnBlackboard.TickSeconds;
                player.Service(at);
                other.Service(at);
            }
        }
    }

    [Fact]
    public void Beachcombing_has_loot_at_every_place_of_Riven_Tides_where_a_regular_raid_has_some()
    {
        GameDataSet data = TestGameData.Data;
        Assert.SkipWhen(data.BuriedLoot is null || !data.MapConditions.ContainsKey("BuriedTreasure"), "the game data is older than the buried loot");
        MapData tides = data.Map(GameNames.Maps.RivenTides);
        RoundConfiguration beach = data.MapConditions["BuriedTreasure"];
        int all = tides.DynamicLootSpawners.Count(Buries);

        Assert.Equal(all, Drawn(beach, beach.ContentQuery));
        Assert.InRange(Drawn(null, tides.Rounds[0].ContentQuery), 1, all / 2 + 1);
        return;

        static bool Buries(DynamicLootSpawner spawner) => spawner.Classes.Any(entry => BuriedLootClasses.IsContainer(entry.Class));

        int Drawn(RoundConfiguration? condition, GameplayTagQuery round) =>
            DynamicLootRuns.Pick(FreeStandingLoot.Of(tides, TestGameData.Raid.LootSpawn.Under(condition)).Groups, round, new Random(1)).Distinct().Count(Buries);
    }

    [Fact]
    public void The_tables_of_the_single_items_give_one_of_their_items()
    {
        BuriedLoot? loot = TestGameData.Data.BuriedLoot;
        Assert.SkipWhen(loot is null, "the game data is older than the buried loot");
        string usual = loot.Containers.Single(container => container.Class.EndsWith("_SpawnItem_C", StringComparison.Ordinal)).ItemTable!;
        Random random = new(1);
        LootStack[] drawn = [.. Enumerable.Range(0, 200).Select(_ => Assert.Single(TestGameData.Raid.LootRolls.RollItem(usual, random).Stacks))];

        Assert.All(drawn, stack => Assert.InRange(stack.Amount, 1, stack.Item.MaxStack));
        Assert.Contains(drawn, stack => stack.Item.TechnicalName == "DA_Item_Salvage_RedCoralJewelry_01");
        Assert.Contains(drawn, stack => TestGameData.Data.Items.Firearms.Any(gun => gun.ItemClass == stack.Item.ItemClass) && stack.Durability is >= 0.2 and <= 0.6);
        Assert.Empty(TestGameData.Raid.LootRolls.RollItem("StaticValueLootTable_Nope", random).Stacks);
    }

    [Fact]
    public void The_code_of_the_Storm_Huts_is_all_its_own_places_give_and_rare_in_the_other_ones_of_Snowblind()
    {
        BuriedLoot? loot = TestGameData.Data.BuriedLoot;
        Assert.SkipWhen(loot is null, "the game data is older than the buried loot");
        string[] tables = [.. loot.Containers.Select(container => container.ItemTable).OfType<string>().Distinct()];
        Random random = new(1);

        Assert.Equal(1000, Codes(tables.Single(table => table.EndsWith("_BlizzardKey", StringComparison.Ordinal))));
        Assert.InRange(Codes(tables.Single(table => table.EndsWith("_Blizzard", StringComparison.Ordinal))), 15, 50);
        Assert.Equal(0, tables.Where(table => !table.Contains("_Blizzard", StringComparison.Ordinal)).Sum(Codes));
        return;

        int Codes(string table) => Enumerable.Range(0, 1000).Select(_ => Assert.Single(TestGameData.Raid.LootRolls.RollItem(table, random).Stacks))
            .Count(stack => stack is { Item.TechnicalName: "DA_Item_Salvage_BlizzardKeyItem", Amount: 1 });
    }

    private static LootSpawnRules Rules() => LootSpawnRules.EverySocket with { FreeStanding = FreeStandingLoot.Of(s_raid.Value.Map, s_raid.Value.LootSpawn) };

    [Fact]
    public void Buried_loot_class_prefix_identifies_only_buried_containers()
    {
        Assert.True(BuriedLootClasses.IsContainer($"/Game/Pioneer/Interactables/LootActivity/{BuriedLootClasses.ContainerPrefix}AmmoBox_C"));
        Assert.True(BuriedLootClasses.IsContainer($"/Game/Pioneer/Interactables/LootActivity/{BuriedLootClasses.ContainerPrefix}SpawnItem_C"));
        Assert.False(BuriedLootClasses.IsContainer("/Game/Pioneer/Interactables/LootActivity/BP_OtherContainer_C"));
        Assert.False(BuriedLootClasses.IsContainer(string.Empty));
        Assert.Throws<ArgumentNullException>(() => BuriedLootClasses.IsContainer(null!));
        Assert.StartsWith("/Game/Pioneer/Interactables/LootActivity/", BuriedLootClasses.BaseBlueprint, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(BuriedLootClasses.ScriptActor));
    }

    // Has a player who found a container dig it up.
    private static void Dig(ScriptedRaiders raid, ScriptedPlayer player, int index)
    {
        LootContainer container = At(raid, player, index);
        player.Raid.Buried.Find(index, player.Member.Id);
        raid.Run(0.5);
        raid.Press(player, container.DigInteraction);
        raid.Run(container.Buried!.Dig.AlignmentSeconds + container.Buried.Dig.HoldSeconds + 1);
        Assert.False(player.Raid.Buried.IsBuried(container));
    }

    private static LootContainer At(ScriptedRaiders raid, ScriptedPlayer player, int index)
    {
        LootContainer container = player.Raid.Loot.Containers[index];
        raid.StandAt(player, container.Location with { X = container.Location.X - 100 });
        raid.Run(1);
        Assert.NotNull(container.Buried);
        return container;
    }

    // A spawner that puts a buried container this many places from where the raid starts.
    private static DynamicLootSpawner Spawner(string kind, int place)
    {
        Vector3D start = SyntheticHarvester.Start;
        BuriedLoot? loot = RealGameData.Data.BuriedLoot;
        DynamicLootClass[] classes = [.. (loot?.Containers ?? []).Where(container => container.Class.EndsWith($"{BuriedLootClasses.ContainerPrefix}{kind}_C", StringComparison.Ordinal)).Select(container => new DynamicLootClass(container.Class, 1))];
        return new DynamicLootSpawner(Cell, $"Spawner_{place}", null, classes, [new DynamicLootPoint(start with { X = start.X + (place * Apart) }, default, 1)], null, RandomRotation: false, RunsAtStart: true);
    }

    // A player who has not possessed their character yet, and whom ARCs leave alone.
    private static ScriptedPlayer Player()
    {
        Assert.SkipWhen(RealGameData.Require().BuriedLoot is null, "the game data is older than the buried loot");
        return new ScriptedPlayer(loadout: InventoryTests.StandardLoadout(), lootRules: Rules(), gameData: s_raid.Value) { Member = { Vanished = true } };
    }

    private static CurrentInteractionState DigState(ScriptedPlayer player, LootContainer container) =>
        (CurrentInteractionState)Assert.IsType<ulong>(ShownComponents.Members(player.Sent.Where(bunch => player.Raid.Channels.Loot.Contains(bunch.Channel) && !bunch.Opened),
            container.DigInteraction, BuriedLootClasses.DigInteractionClass)[PropertyNames.CurrentInteractionState]);
}
