using Ares.Common.Game.Inventory;
using Ares.Common.Game.Loot;
using Ares.Raid.World;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Players;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>Containers without a loot screen, whose contents go into the backpack: snow piles and candleberry bushes. And bird nests, which have one.</summary>
public sealed class CollectedLootTests
{
    private const string Snowpile = "/BP_SalvageContainer_Snowpile.";
    private const string StormSnowpile = "/BP_SalvageContainer_Snowpile_Blizzard.";
    private const string Candleberries = "/BP_SocketContainer_CandleBerries.";
    private const string GreatMullein = "/BP_SalvageContainer_GreatMullein.";
    private const string Agave = "/BP_SalvageContainer_Agave.";
    private const string MushroomCluster = "/BP_SalvageContainer_MushroomCluster_01_A.";
    private const string Moss = "/BP_SalvageContainer_Moss.";
    private const string MossRock = "/BP_SalvageContainer_Moss_Rock.";
    private const string Resin = "/BP_SalvageContainer_Resin.";
    private const string AmmoBox = "/BP_SocketContainer_Raider_AmmoBox_01_Lid_A_Dynamic.";
    private const string AmmoBoxHighTier = "/BP_SocketContainer_Raider_AmmoBox_01_Lid_A_DynamicHighTier.";
    private const string Fertilizer = "/BP_SalvageContainer_Fertilizer.";
    private const string Shrub03H = "/BP_SalvageContainer_Shrub_03_H.";
    private const string VolcanicRockTemp = "/BP_SalvageContainer_VolcanicRock_Temp.";
    private const string AndroidLidA = "/BP_SocketContainer_Android_01_Lid_A.";
    private const string AndroidLidB = "/BP_SocketContainer_Android_01_Lid_B.";
    private const string CandleberriesTag = "Socket.LootContainer.Nature.Candleberries";
    private const string BirdNest = "Socket.LootContainer.Nature.BirdNest.A";

    // The game's own client starts a search from up to this far of its prompt.
    private const double ClientReach = InteractionMovementParameters.StationaryPromptDistance + InteractionMovementParameters.DistanceLeeway;
    private const double Away = 500;

    [Theory]
    [InlineData(Snowpile)]
    [InlineData(StormSnowpile)]
    [InlineData(Candleberries)]
    [InlineData(GreatMullein)]
    [InlineData(Agave)]
    [InlineData(MushroomCluster)]
    [InlineData(Moss)]
    [InlineData(MossRock)]
    [InlineData(Resin)]
    [InlineData(Fertilizer)]
    [InlineData(Shrub03H)]
    [InlineData(VolcanicRockTemp)]
    public void The_end_of_the_hold_puts_everything_into_the_backpack_and_leaves_nothing_to_collect(string type)
    {
        ScriptedPlayer session = new();
        LootContainer container = Spawn(session, type);
        ContainerItem[] held = [.. session.Raid.LootStates.Items(container.Index).OfType<ContainerItem>()];
        Assert.NotEmpty(held);
        int[] before = [.. held.Select(item => Carried(session, item))];
        (uint frame, double at) = LootTests.Reach(session, container);

        (frame, at) = Hold(session, container, frame, at);
        Assert.Equal((1, 1, 0), (session.Channels.LootSearches, session.Channels.LootOpens, session.Channels.CancelledSearches));
        Assert.Null(session.Member.Inventory.OpenLoot);
        Assert.Equal(held.Select((item, index) => before[index] + item.Amount), held.Select(item => Carried(session, item)));
        Assert.All(session.Raid.LootStates.Items(container.Index), Assert.Null);
        Assert.True(session.Raid.LootStates.IsSpent(container.Index));

        Assert.Equal((ulong)CurrentInteractionState.SuccessDisabled, LastState(session, container));

        // Another press starts nothing.
        session.Service(at += 2);
        Hold(session, container, frame, at);
        Assert.Equal(1, session.Channels.LootSearches);
        Assert.Null(session.Raid.LootStates.HoldOf(container.Index));
    }

    /// <summary>The berries stand on a bush the map has. Once they are gone, the plain bush is all anyone sees.</summary>
    [Fact]
    public void Harvested_berries_disappear_for_everyone_also_for_who_comes_later()
    {
        (ScriptedRaiders raiders, ScriptedPlayer other, LootContainer bush) = TwoAt(Candleberries);
        ScriptedPlayer first = raiders.First;
        ScriptedPlayer[] both = [first, other];
        Assert.True(bush.Class.HiddenOnceCollected);
        Assert.All(both, player => Assert.DoesNotContain(PropertyNames.Hidden, Opening(player, bush)));
        raiders.Press(first, bush.Interaction);
        raiders.Run(bush.Class.AlignmentSeconds + (bush.Class.HoldSeconds / 2));
        Assert.All(both, player => Assert.DoesNotContain(PropertyNames.Hidden, LootTests.State(bush, LastUpdate(player, bush))));

        raiders.Run(HoldSeconds(bush));
        Assert.True(first.Raid.LootStates.IsHidden(bush.Index));
        Assert.All(both, player => Assert.Equal(true, LootTests.State(bush, LastUpdate(player, bush))[PropertyNames.Hidden]));

        ScriptedPlayer late = raiders.Join(44);
        raiders.StandAt(late, bush.Prompt);
        for (int step = 0; step < 100 && !late.Channels.HasLoot(bush.Index); step++)
        {
            raiders.Run(0.5);
        }

        Assert.Equal(true, Opening(late, bush)[PropertyNames.Hidden]);
        raiders.Press(late, bush.Interaction);
        raiders.Run(HoldSeconds(bush));
        Assert.Equal((0, 0), (late.Channels.LootSearches, late.Channels.LootOpens));
        return;

        static Dictionary<string, object?> Opening(ScriptedPlayer player, LootContainer container) =>
            LootTests.Spawned(container, player.Sent.Last(bunch => LootTests.OpensLoot(player, bunch, container)));
    }

    /// <summary>A press can arrive just before another player has the berries. It must not bring the empty bush back.</summary>
    [Fact]
    public void Nobody_starts_on_berries_that_somebody_else_just_harvested()
    {
        (ScriptedRaiders raiders, ScriptedPlayer other, LootContainer bush) = TwoAt(Candleberries);
        ScriptedPlayer first = raiders.First;
        raiders.Press(first, bush.Interaction);
        for (int tick = 0; tick < 1000 && first.Channels.LootOpens == 0; tick++)
        {
            raiders.Press(other, bush.Interaction);
            raiders.Run(0.001);
        }

        Assert.Equal((1, 0), (first.Channels.LootOpens, other.Channels.LootSearches));
        Assert.Null(first.Raid.LootStates.HoldOf(bush.Index));
        raiders.Run(0.5);
        Assert.All((ScriptedPlayer[])[first, other], player => Assert.Equal(true, LootTests.State(bush, LastUpdate(player, bush))[PropertyNames.Hidden]));
    }

    /// <summary>Snow piles stay where they are and fill up again.</summary>
    [Theory]
    [InlineData(Snowpile, 3)]
    [InlineData(StormSnowpile, 10)]
    public void A_snow_pile_can_be_collected_again_after_a_while(string type, double seconds)
    {
        (ScriptedRaiders raiders, ScriptedPlayer other, LootContainer pile) = TwoAt(type);
        ScriptedPlayer first = raiders.First;
        LootStates states = first.Raid.LootStates;
        Assert.Equal((seconds, false), (pile.Class.ResetSeconds, pile.Class.HiddenOnceCollected));
        raiders.Press(first, pile.Interaction);
        raiders.Run(pile.Class.AlignmentSeconds + pile.Class.HoldSeconds + 0.5);
        Assert.Equal((true, false), (states.IsSpent(pile.Index), states.IsHidden(pile.Index)));
        Assert.All(states.Items(pile.Index), Assert.Null);
        Assert.Equal((ulong)CurrentInteractionState.SuccessDisabled, LastState(other, pile));

        raiders.Run(seconds + 1);
        Assert.False(states.IsSpent(pile.Index));
        Assert.InRange(states.Items(pile.Index).Count(item => item is not null), 1, 3);
        Assert.All((ScriptedPlayer[])[first, other], player => Assert.Equal((ulong)CurrentInteractionState.Idle, LastState(player, pile)));

        // Somebody has collected it before, which counts for the experience it gives.
        Assert.Equal((null, true), (states.OpenedAt(pile.Index), states.WasOpened(pile.Index)));
        raiders.Press(other, pile.Interaction);
        raiders.Run(HoldSeconds(pile));
        Assert.Equal((1, 1), (first.Channels.LootOpens, other.Channels.LootOpens));
    }

    /// <summary>An item no slot takes would keep the container full for the rest of the raid, whoever searches it.</summary>
    [Theory]
    [InlineData(Snowpile)]
    [InlineData(StormSnowpile)]
    [InlineData(Candleberries)]
    [InlineData(GreatMullein)]
    [InlineData(Agave)]
    [InlineData(MushroomCluster)]
    [InlineData(Moss)]
    [InlineData(MossRock)]
    [InlineData(Resin)]
    public void Everything_it_can_ever_hold_goes_into_a_backpack(string type)
    {
        LootContainerClass container = Class(type);
        string path = container.Container.Class;

        // A snow pile's class has no tag: the maps give each pile its loot type, on some maps only of one kind.
        string tag = LootSocketClasses.ContainerTag(TestGameData.Loot, path)
            ?? Assert.Single(TestGameData.Data.Maps.SelectMany(map => map.PlacedLoot).Where(placed => placed.Class == path).Select(placed => placed.LootType).OfType<string>().Distinct());
        LootContentRolls rolls = TestGameData.Raid.LootRolls;
        IReadOnlyList<ItemDefinition> items = TestGameData.Items.Definitions.PlainItems;
        ItemDefinition[] possible = rolls.TypePool(tag, path) is { } pool
            ? [.. pool.Entries.SelectMany(entry => entry.Select(items, items)).Distinct()]
            : [.. rolls.Candidates(tag)];
        IReadOnlyList<LootStack> drawn = rolls.Roll(tag, path, container.SlotCount, PointOfInterestLootValue.Unknown, new Random(1)).Stacks;

        Assert.NotEmpty(drawn);
        Assert.All(drawn, stack => Assert.Contains(stack.Item, possible));
        Assert.All(possible, item => Assert.Equal(1, new RaidInventory(TestGameData.Items, new PlayerLoadout(43, 0, []))
            .PickUp(new ContainerItem(checked((ushort)item.UsableIndex), Guid.NewGuid(), 1, 1))));
    }

    [Theory]
    [InlineData(AmmoBox)]
    [InlineData(AmmoBoxHighTier)]
    public void Raider_ammo_boxes_are_supported_and_roll_loot(string type)
    {
        LootContainerClass container = Class(type);
        string path = container.Container.Class;
        Assert.True(LootContainerSupport.IsSupported(path));
        string? tag = LootSocketClasses.ContainerTag(TestGameData.Loot, path);
        IReadOnlyList<LootStack> drawn = TestGameData.Raid.LootRolls.Roll(tag ?? string.Empty, path, container.SlotCount, PointOfInterestLootValue.Unknown, new Random(1)).Stacks;
        Assert.NotEmpty(drawn);
    }

    [Theory]
    [InlineData(AndroidLidA)]
    [InlineData(AndroidLidB)]
    [InlineData("/BP_SocketContainer_Cmr_CupboardCafe_01_Drawer_02_A.")]
    [InlineData("/BP_SocketContainer_LargeTicketBooth_Lid.")]
    [InlineData("/BP_SocketContainer_Coms_Console_03_A.")]
    [InlineData("/BP_SocketContainer_Coms_Servers_01_A.")]
    [InlineData("/BP_SocketContainer_Coms_Servers_02_A.")]
    [InlineData("/BP_SocketContainer_Antenaa_XL_01_Lid_01_A.")]
    [InlineData("/BP_SocketContainer_Antenaa_XL_01_Lid_02_A.")]
    [InlineData("/BP_SocketContainer_ArcPayload_01.")]
    [InlineData("/BP_Destroyed_Robot_01_TorsoLid_A.")]
    [InlineData("/BP_SocketContainer_Rsr_CartShelf_M_01_Drawer_01.")]
    [InlineData("/BP_SocketContainer_Rsr_CartShelf_M_01_Drawer_02.")]
    [InlineData("/BP_SocketContainer_Lockers_03_A.")]
    [InlineData("/BP_SocketContainer_Rsr_WeaponsRack_01_DoorLeft_A.")]
    [InlineData("/BP_SocketContainer_Rsr_WeaponsRack_01_DoorRight_A.")]
    [InlineData("/BP_SocketContainer_SM_Res_CupboardKitchen_Lid_01_175x100_A.")]
    [InlineData("/BP_SocketContainer_SM_Res_CupboardKitchen_Lid_01_300x100_A.")]
    public void World_object_containers_are_supported_and_roll_loot(string type)
    {
        LootContainerClass container = Class(type);
        string path = container.Container.Class;
        Assert.True(LootContainerSupport.IsSupported(path));
        string? tag = LootSocketClasses.ContainerTag(TestGameData.Loot, path);
        Assert.NotNull(tag);
        IReadOnlyList<LootStack> drawn = TestGameData.Raid.LootRolls.Roll(tag, path, container.SlotCount, PointOfInterestLootValue.Unknown, new Random(1)).Stacks;
        Assert.NotEmpty(drawn);
    }

    [Theory]
    [InlineData(AndroidLidA)]
    [InlineData(AndroidLidB)]
    public void Android_lids_open_their_loot_screen_after_search(string type)
    {
        ScriptedPlayer session = new();
        LootContainer container = Spawn(session, type);
        Assert.NotEmpty(container.Contents.Stacks);
        (uint frame, double at) = LootTests.Reach(session, container);
        Hold(session, container, frame, at);
        Assert.NotNull(session.Member.Inventory.OpenLoot);
        Assert.False(session.Raid.LootStates.IsSpent(container.Index));
    }

    [Theory]
    [InlineData(ClientReach, 1, 0)]
    [InlineData(Away, 0, 1)]
    public void The_end_of_the_hold_gives_only_a_player_who_is_still_there_the_contents(double distance, int opens, int cancelled)
    {
        ScriptedPlayer session = new();
        LootContainer container = Spawn(session, Snowpile);
        (uint frame, double at) = LootTests.Reach(session, container);
        session.Input(frame, frame + 3, container.Interaction, container.Interaction, container.Prompt);
        session.Service(at);

        // The client reports another place without a movement input.
        session.Input(frame + 3, frame + 6, focus: container.Interaction, position: container.Prompt with { X = container.Prompt.X + distance });
        session.Service(at + container.Class.AlignmentSeconds + container.Class.HoldSeconds + 0.1);

        Assert.Equal((1, opens, cancelled), (session.Channels.LootSearches, session.Channels.LootOpens, session.Channels.CancelledSearches));
        Assert.Equal(opens == 1, session.Raid.LootStates.IsSpent(container.Index));
        Assert.Null(session.Raid.LootStates.HoldOf(container.Index));
    }

    [Fact]
    public void Of_two_players_at_one_pile_only_the_first_gets_it()
    {
        (ScriptedRaiders raiders, ScriptedPlayer other, LootContainer pile) = TwoAt(Snowpile);
        ScriptedPlayer first = raiders.First;
        ContainerItem[] held = [.. first.Raid.LootStates.Items(pile.Index).OfType<ContainerItem>()];
        int[] before = [.. held.Select(item => Carried(first, item))];
        int[] others = [.. held.Select(item => Carried(other, item))];

        raiders.Press(first, pile.Interaction);
        raiders.Press(other, pile.Interaction);
        raiders.Run(HoldSeconds(pile));

        Assert.Equal((1, 0), (first.Channels.LootOpens, other.Channels.LootOpens));
        Assert.Equal(held.Select((item, index) => before[index] + item.Amount), held.Select(item => Carried(first, item)));
        Assert.Equal(others, held.Select(item => Carried(other, item)));
        Assert.True(first.Raid.LootStates.IsSpent(pile.Index));

        raiders.Press(other, pile.Interaction);
        raiders.Run(HoldSeconds(pile));
        Assert.Equal((0, 0), (other.Channels.LootSearches, other.Channels.LootOpens));
        Assert.Equal(others, held.Select(item => Carried(other, item)));
    }

    [Fact]
    public void What_one_player_leaves_goes_to_the_next()
    {
        (ScriptedRaiders raiders, ScriptedPlayer other, LootContainer bush) = TwoAt(Candleberries);
        ScriptedPlayer first = raiders.First;
        ContainerItem berries = Assert.Single(first.Raid.LootStates.Items(bush.Index).OfType<ContainerItem>());
        first.Raid.LootStates.Store(bush.Index, [berries with { Amount = 3 }]);
        int maximum = TestGameData.Items.MaxAmount(berries.AssetIndex);
        while (first.Member.Inventory.PickUp(berries with { Id = Guid.NewGuid(), Amount = maximum }) == maximum)
        {
        }

        Assert.True(first.Member.Inventory.Take(new HashSet<ushort> { berries.AssetIndex }, 1));
        int before = Carried(first, berries);

        raiders.Press(first, bush.Interaction);
        raiders.Run(HoldSeconds(bush));
        Assert.Equal((before + 1, 0), (Carried(first, berries), Carried(other, berries)));

        raiders.Press(other, bush.Interaction);
        raiders.Run(HoldSeconds(bush));
        Assert.Equal((before + 1, 2), (Carried(first, berries), Carried(other, berries)));
        Assert.True(first.Raid.LootStates.IsSpent(bush.Index));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Who_disconnects_or_goes_down_during_the_hold_leaves_the_pile_full_for_the_others(bool disconnects)
    {
        (ScriptedRaiders raiders, ScriptedPlayer other, LootContainer pile) = TwoAt(Snowpile);
        ScriptedPlayer first = raiders.First;
        ContainerItem?[] held = [.. first.Raid.LootStates.Items(pile.Index)];
        int[] before = [.. held.OfType<ContainerItem>().Select(item => Carried(other, item))];

        raiders.Press(other, pile.Interaction);
        raiders.Run(pile.Class.AlignmentSeconds + (pile.Class.HoldSeconds / 2));
        Assert.Equal(other.Principal.UserId, first.Raid.LootStates.HoldOf(pile.Index)?.Player);
        if (disconnects)
        {
            raiders.Disconnect(other);
        }
        else
        {
            Assert.True(other.Member.Vitals.Down());
        }

        raiders.Run(HoldSeconds(pile));
        Assert.Null(first.Raid.LootStates.HoldOf(pile.Index));
        Assert.Equal(0, other.Channels.LootOpens);
        Assert.Equal(held, first.Raid.LootStates.Items(pile.Index));
        Assert.Equal(before, held.OfType<ContainerItem>().Select(item => Carried(other, item)));

        raiders.Press(first, pile.Interaction);
        raiders.Run(HoldSeconds(pile));
        Assert.Equal(1, first.Channels.LootOpens);
        Assert.True(first.Raid.LootStates.IsSpent(pile.Index));
    }

    [Fact]
    public void What_does_not_fit_stays_for_a_next_search()
    {
        ScriptedPlayer session = new();
        LootContainer container = Spawn(session, Candleberries);
        ContainerItem berries = Assert.Single(session.Raid.LootStates.Items(container.Index).OfType<ContainerItem>());
        int maximum = TestGameData.Items.MaxAmount(berries.AssetIndex);
        session.Raid.LootStates.Store(container.Index, [berries with { Amount = 3 }]);
        (uint frame, double at) = LootTests.Reach(session, container);

        // A backpack of full stacks takes nothing.
        ContainerItem full = berries with { Amount = maximum };
        while (session.Member.Inventory.PickUp(full with { Id = Guid.NewGuid() }) == maximum)
        {
        }

        (frame, at) = Hold(session, container, frame, at);
        Assert.Equal((1, 0, 1), (session.Channels.LootSearches, session.Channels.LootOpens, session.Channels.CancelledSearches));
        Assert.Null(session.Raid.LootStates.OpenedAt(container.Index));
        Assert.Null(session.Raid.LootStates.HoldOf(container.Index));
        Assert.Equal(3, Assert.Single(session.Raid.LootStates.Items(container.Index).OfType<ContainerItem>()).Amount);

        // With room for one, two stay.
        Assert.True(session.Member.Inventory.Take(new HashSet<ushort> { berries.AssetIndex }, 1));
        session.Service(at += 2);
        Hold(session, container, frame, at);
        Assert.Equal((2, 1), (session.Channels.LootSearches, session.Channels.LootOpens));
        Assert.Equal(2, Assert.Single(session.Raid.LootStates.Items(container.Index).OfType<ContainerItem>()).Amount);
        Assert.Equal((false, false), (session.Raid.LootStates.IsSpent(container.Index), session.Raid.LootStates.IsHidden(container.Index)));
        Assert.Equal((ulong)CurrentInteractionState.SuccessIdle, LastState(session, container));
    }

    [Fact]
    public void Moving_before_the_end_of_the_hold_gives_nothing()
    {
        ScriptedPlayer session = new();
        LootContainer container = Spawn(session, Snowpile);
        (uint frame, double at) = LootTests.Reach(session, container);
        session.Input(frame, frame + 3, container.Interaction, container.Interaction, container.Prompt);
        session.Service(at);
        session.Input(frame + 3, frame + 6, focus: container.Interaction, position: container.Prompt, forward: 1);
        session.Service(at + container.Class.AlignmentSeconds + container.Class.HoldSeconds + 1);
        Assert.Equal((1, 0, 1), (session.Channels.LootSearches, session.Channels.LootOpens, session.Channels.CancelledSearches));
        Assert.False(session.Raid.LootStates.IsSpent(container.Index));
    }

    [Fact]
    public void Cold_snap_brings_snow_piles_and_candleberries()
    {
        RoundConfiguration coldSnap = TestGameData.Data.MapConditions["Frostbite"];
        RaidGameData data = TestGameData.Raid;
        LootSpawnRules rules = LootSpawnRules.Of(data.Map, data.LootSpawn.Under(coldSnap));
        LootCatalog regular = new ScriptedPlayer(lootRules: rules).Raid.Loot;
        Assert.DoesNotContain(regular.Containers, container => Is(container.Class, Snowpile) || Is(container.Class, Candleberries));

        LootCatalog snowy = new ScriptedPlayer(lootRules: rules, condition: coldSnap).Raid.Loot;
        LootContainer[] piles = [.. snowy.Containers.Where(container => Is(container.Class, Snowpile))];
        Assert.Equal(data.Map.PlacedLoot.Count(placed => placed.Class.Contains(Snowpile, StringComparison.Ordinal)), piles.Length);
        Assert.All(piles, pile => Assert.InRange(pile.Contents.Stacks.Count, 2, 3));

        LootContainer[] bushes = [.. snowy.Containers.Where(container => Is(container.Class, Candleberries))];
        Assert.NotEmpty(bushes);
        Assert.All(bushes, bush =>
        {
            LootStack berries = Assert.Single(bush.Contents.Stacks);
            Assert.Equal("DA_Item_Salvage_Event_Item_Candleberries", berries.Item.TechnicalName);
            Assert.InRange(berries.Amount, 1, 3);
        });
    }

    [Fact]
    public void Bird_city_has_more_nests_and_leaves_the_other_chances_alone()
    {
        LootSpawnSettings regular = TestGameData.Raid.LootSpawn;
        LootSpawnSettings birds = regular.Under(TestGameData.Data.MapConditions["BirdCity"]);
        Assert.True(birds.Chance(BirdNest) > regular.Chance(BirdNest));
        Assert.Equal(regular.Chance(CandleberriesTag), birds.Chance(CandleberriesTag));
        Assert.Same(regular, regular.Under(null));
        Assert.Same(regular, regular.Under(TestGameData.Data.MapConditions["Frostbite"]));
    }

    [Fact]
    public void A_bird_nest_holds_trinkets_of_nests_and_opens_its_loot_screen()
    {
        ScriptedPlayer session = new();
        LootContainer nest = Spawn(session, "/BP_SocketContainer_BirdNest_A.");
        Assert.Equal(BirdNest, nest.Tag);
        Assert.InRange(nest.Contents.Stacks.Count, 1, 3);
        Assert.All(nest.Contents.Stacks, stack => Assert.Contains("Item.Drop.Type.Salvage.Trinket.Birdnest", stack.Item.DropTags));
        (uint frame, double at) = LootTests.Reach(session, nest);
        Hold(session, nest, frame, at);
        Assert.NotNull(session.Member.Inventory.OpenLoot);
        Assert.False(session.Raid.LootStates.IsSpent(nest.Index));
    }

    private static bool Is(LootContainerClass type, string name) => type.Container.Class.Contains(name, StringComparison.Ordinal);

    private static LootContainerClass Class(string name) => TestGameData.Loot.ContainerClasses.Single(candidate => Is(candidate, name));

    // A container of a class, where the cabinet stands.
    private static LootContainer Spawn(ScriptedPlayer session, string name)
    {
        LootContainer cabinet = LootTests.Cabinet(session);
        return Assert.IsType<LootContainer>(session.Raid.Loot.Spawn(Class(name), cabinet.Location with { Z = cabinet.Location.Z + 100 }, cabinet.Rotation));
    }

    // Two players of one raid who stand at a container of a class and have it.
    private static (ScriptedRaiders Raiders, ScriptedPlayer Other, LootContainer Container) TwoAt(string name)
    {
        ScriptedRaiders raiders = new(new ScriptedPlayer());
        ScriptedPlayer other = raiders.Join(43);
        LootContainer container = Spawn(raiders.First, name);
        raiders.StandAt(raiders.First, container.Prompt);
        raiders.StandAt(other, container.Prompt);
        for (int step = 0; step < 100 && !(raiders.First.Channels.HasLoot(container.Index) && other.Channels.HasLoot(container.Index)); step++)
        {
            raiders.Run(0.5);
        }

        Assert.True(raiders.First.Channels.HasLoot(container.Index) && other.Channels.HasLoot(container.Index));
        return (raiders, other, container);
    }

    // Until a hold is over and the character is free for the next.
    private static double HoldSeconds(LootContainer container) =>
        container.Class.AlignmentSeconds + container.Class.HoldSeconds + PlayerChannels.BreachEndingSeconds + 0.5;

    private static int Carried(ScriptedPlayer session, ContainerItem item) => session.Member.Inventory.Carrying(new HashSet<ushort> { item.AssetIndex });

    // Presses a container, stays until its hold is over and lets the button go, or the next press counts as held; returns the
    // next frame and the time.
    private static (uint Frame, double At) Hold(ScriptedPlayer session, LootContainer container, uint frame, double at)
    {
        session.Input(frame, frame + 3, container.Interaction, container.Interaction, container.Prompt);
        session.Service(at);
        session.Input(frame + 3, frame + 6, focus: container.Interaction, position: container.Prompt);
        double ends = at + container.Class.AlignmentSeconds + container.Class.HoldSeconds + 0.1;
        session.Service(ends);
        session.Input(frame + 6, frame + 9, 0, container.Interaction, container.Prompt, request: PendulumInput.LastInteractionSuccessfulFlag);
        return (frame + 9, ends);
    }

    // The state of the container's interaction in the last bunch that shows it.
    private static object? LastState(ScriptedPlayer session, LootContainer container) =>
        LootTests.Search(container, LastUpdate(session, container))[PropertyNames.CurrentInteractionState];

    // The last bunch that shows a player a change of the container. Its channel serves other containers after it.
    private static ChannelBunch LastUpdate(ScriptedPlayer session, LootContainer container)
    {
        int opening = session.Sent.FindLastIndex(bunch => LootTests.OpensLoot(session, bunch, container));
        int channel = session.Sent[opening].Channel;
        return session.Sent.Skip(opening + 1).Where(bunch => bunch.Channel == channel).TakeWhile(bunch => bunch is { Opened: false, CloseReason: null }).Last();
    }
}
