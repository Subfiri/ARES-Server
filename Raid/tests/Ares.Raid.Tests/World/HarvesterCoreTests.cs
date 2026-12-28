using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>Players at the core of the Harvester, on a map that has one and through their connections.</summary>
public sealed class HarvesterCoreTests
{
    // More than enough bullets to destroy a weak point.
    private const int Shots = 100;

    [Fact]
    public void A_raid_without_the_condition_has_no_core()
    {
        ScriptedPlayer player = HarvesterTests.Player(condition: false);
        Assert.Null(player.Raid.HarvesterCore);
        Assert.Null(player.Raid.CoreLoot);
        Assert.Equal((0, 0, 0), (player.Raid.Channels.HarvesterCore.Count, player.Raid.Channels.HarvesterBoxes.Count, player.Raid.Channels.HarvesterWeakPoints.Count));
        Assert.Equal("", player.Channels.HarvesterCore);
    }

    [Fact]
    public void The_raid_has_a_power_cell_for_every_box()
    {
        ScriptedPlayer player = HarvesterTests.Player();
        HarvesterCoreStates core = player.Raid.HarvesterCore!;
        int cells = player.Raid.Carryables.All.Count(carryable => core.Design(0).Drop.Accepts.Any(carryable.Definition.Has));
        Assert.True(cells >= core.Boxes, $"{cells} power cells");
    }

    [Fact]
    public void A_box_takes_a_power_cell_only_while_its_hatch_is_open()
    {
        ScriptedRaiders raid = new(HarvesterTests.Player());
        ScriptedPlayer player = raid.First;
        HarvesterCoreStates core = player.Raid.HarvesterCore!;
        int cell = GiveCell(player);
        AtBox(raid, player, 0);
        raid.Press(player, Use(player, 0, HarvesterBoxUse.Drop));
        raid.Run(2);
        Assert.Equal((false, false), (core.Box(0).Loaded, player.Raid.Carryables.All[cell].Destroyed));

        OpenHatch(raid, player, 0);
        int popups = player.Member.Experience.PopupsEnd;
        raid.Press(player, Use(player, 0, HarvesterBoxUse.Drop));
        raid.Run(core.Design(0).Drop.Interaction.EndsAt(0) + 0.3);
        Assert.Equal((true, true, null), (core.Box(0).Loaded, player.Raid.Carryables.All[cell].Destroyed, player.Raid.Carryables.Hands(player.Member.Id).Object));
        Assert.Equal(popups + 1, player.Member.Experience.PopupsEnd);
        raid.Run(HarvesterCoreClasses.HatchSeconds + 0.3);
        Assert.Equal((HarvesterBoxState.Loaded, HarvesterCoreState.Stage1), (core.Box(0).Hatch, core.State));
    }

    [Fact]
    public void Without_a_power_cell_an_open_box_takes_nothing_and_closes()
    {
        ScriptedRaiders raid = new(HarvesterTests.Player());
        ScriptedPlayer player = raid.First;
        HarvesterCoreStates core = player.Raid.HarvesterCore!;
        AtBox(raid, player, 0);
        OpenHatch(raid, player, 0);
        raid.Press(player, Use(player, 0, HarvesterBoxUse.Drop));
        raid.Run(core.Design(0).OpenSeconds + (2 * HarvesterCoreClasses.HatchSeconds));
        Assert.Equal(new HarvesterBoxView(HarvesterBoxState.Closed), core.Box(0));
        Assert.Contains("opened=1 cells=0 emptyHands=1", player.Channels.HarvesterCore, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("disconnects")]
    [InlineData("downed")]
    public void Who_stops_loading_a_box_leaves_it_to_the_others(string what)
    {
        ScriptedRaiders raid = new(HarvesterTests.Player());
        ScriptedPlayer player = raid.First;
        ScriptedPlayer other = raid.Join(43);
        other.Member.Vanished = true;
        HarvesterCoreStates core = player.Raid.HarvesterCore!;
        int kept = GiveCell(player);
        int used = GiveCell(other);
        AtBox(raid, player, 0);
        AtBox(raid, other, 0);
        OpenHatch(raid, player, 0);
        raid.Press(player, Use(player, 0, HarvesterBoxUse.Drop));
        Assert.Equal(player.Member.Id, core.Box(0).Hold?.Player);
        HarvesterTests.Stop(raid, player, what);
        raid.Run(0.2);
        Assert.Equal((null, false), (core.Box(0).Hold, core.Box(0).Loaded));

        // The hatch may have closed meanwhile.
        raid.Run(core.Design(0).OpenSeconds + (2 * HarvesterCoreClasses.HatchSeconds));
        Load(raid, other, 0);
        Assert.Equal((false, true), (player.Raid.Carryables.All[kept].Destroyed, player.Raid.Carryables.All[used].Destroyed));
    }

    [Fact]
    public void Who_disconnects_as_their_power_cell_goes_in_still_gets_the_experience()
    {
        ScriptedRaiders raid = new(HarvesterTests.Player());
        ScriptedPlayer player = raid.Join(43);
        player.Member.Vanished = true;
        GiveCell(player);
        AtBox(raid, player, 0);
        OpenHatch(raid, player, 0);
        int popups = player.Member.Experience.PopupsEnd;
        raid.Press(player, Use(player, 0, HarvesterBoxUse.Drop));
        ServeUntilFree(raid, raid.First, 0);
        Assert.Equal((true, popups), (player.Raid.HarvesterCore!.Box(0).Loaded, player.Member.Experience.PopupsEnd));

        raid.Disconnect(player);
        Assert.Equal(popups + 1, player.Member.Experience.PopupsEnd);
    }

    /// <summary>The first player's cell is gone before it is in, and the second one loads the box before the first one's connection notices.</summary>
    [Fact]
    public void Only_the_player_whose_power_cell_went_in_gets_the_experience()
    {
        ScriptedRaiders raid = new(HarvesterTests.Player());
        ScriptedPlayer player = raid.First;
        ScriptedPlayer other = raid.Join(43);
        other.Member.Vanished = true;
        HarvesterCoreStates core = player.Raid.HarvesterCore!;
        GiveCell(player);
        GiveCell(other);
        AtBox(raid, player, 0);
        AtBox(raid, other, 0);
        OpenHatch(raid, player, 0);
        (int popups, int others) = (player.Member.Experience.PopupsEnd, other.Member.Experience.PopupsEnd);
        raid.Press(player, Use(player, 0, HarvesterBoxUse.Drop));
        TakeCell(player);
        ServeUntilFree(raid, other, 0);
        Assert.False(core.Box(0).Loaded);
        raid.Press(other, Use(other, 0, HarvesterBoxUse.Drop));
        ServeUntilFree(raid, other, 0);
        Assert.True(core.Box(0).Loaded);

        raid.Run(0.5);
        Assert.Equal((popups, others + 1), (player.Member.Experience.PopupsEnd, other.Member.Experience.PopupsEnd));
    }

    [Theory]
    [InlineData("disconnects")]
    [InlineData("moves")]
    [InlineData("downed")]
    public void Who_stops_opening_a_hatch_leaves_it_closed(string what)
    {
        ScriptedRaiders raid = new(HarvesterTests.Player());
        ScriptedPlayer player = raid.First;
        ScriptedPlayer other = raid.Join(43);
        other.Member.Vanished = true;
        HarvesterCoreStates core = player.Raid.HarvesterCore!;
        AtBox(raid, player, 0);
        AtBox(raid, other, 0);
        raid.Press(player, Use(player, 0, HarvesterBoxUse.Hatch));
        raid.Run(0.5);
        Assert.Equal(player.Member.Id, core.Box(0).Hold?.Player);
        HarvesterTests.Stop(raid, player, what);
        raid.Run(core.Design(0).Button.EndsAt(0));
        Assert.Equal(new HarvesterBoxView(HarvesterBoxState.Closed), core.Box(0));
        OpenHatch(raid, other, 0);
    }

    [Fact]
    public void The_doors_are_open_while_the_core_vents()
    {
        ScriptedRaiders raid = new(HarvesterTests.Player());
        RaidWorld world = raid.First.Raid;
        int[] doors = [.. world.Doors.Doors.Select(door => door.Index).Where(door => world.DoorStates.Held(door) is not null)];
        raid.Run(1);
        Assert.All(doors, door => Assert.False(world.DoorStates.IsOpen(door)));
        RunUntil(raid, HarvesterCoreState.VentingPrep, 60);
        Assert.All(doors, door => Assert.False(world.DoorStates.IsOpen(door)));
        RunUntil(raid, HarvesterCoreState.Venting, 10);
        raid.Run(4);
        Assert.All(doors, door => Assert.True(world.DoorStates.IsOpen(door)));
        RunUntil(raid, HarvesterCoreState.Idle, 10);
        raid.Run(5);
        Assert.Equal((HarvesterCoreState.Idle, 1), (world.HarvesterCore!.State, world.HarvesterCore.Ventings));
        Assert.All(doors, door => Assert.Equal(DoorOpenState.Closed, world.DoorStates.Get(door).State.Open));
    }

    [Fact]
    public void The_venting_core_burns_who_is_at_it_until_they_leave_or_it_stops()
    {
        ScriptedRaiders raid = new(HarvesterTests.Player());
        ScriptedPlayer player = raid.First;
        ScriptedPlayer leaving = raid.Join(43);
        ScriptedPlayer outside = raid.Join(44);
        HarvesterHeat heat = Assert.Single(player.Raid.GameData.Map.Harvesters).Core.Heat;
        Vector3D inside = heat.Boxes[0].Center;
        Vector3D away = inside with { X = inside.X + 5000 };
        Assert.Equal((true, false), (player.Raid.CoreFire!.Reaches(inside), player.Raid.CoreFire.Reaches(away)));
        At(raid, player, inside);
        At(raid, leaving, inside);
        At(raid, outside, away);

        // The warning harms nobody.
        RunUntil(raid, HarvesterCoreState.VentingPrep, 60);
        raid.Run(1);
        Assert.Equal((false, false, false), (player.Member.Burning.IsBurning, leaving.Member.Burning.IsBurning, outside.Member.Burning.IsBurning));
        double health = Health(player);
        double untouched = Health(outside);

        RunUntil(raid, HarvesterCoreState.Venting, 10);
        raid.Run(1);
        Assert.Equal((true, true, false), (player.Member.Burning.IsBurning, leaving.Member.Burning.IsBurning, outside.Member.Burning.IsBurning));
        Assert.True(Health(player) < health);
        At(raid, leaving, away);
        Assert.Equal((HarvesterCoreState.Venting, true, false), (player.Raid.HarvesterCore!.State, player.Member.Burning.IsBurning, leaving.Member.Burning.IsBurning));

        RunUntil(raid, HarvesterCoreState.Idle, 10);
        raid.Run(0.2);
        Assert.False(player.Member.Burning.IsBurning);
        Assert.Equal(untouched, Health(outside));
    }

    [Fact]
    public void Shots_at_the_weak_points_open_the_core_and_whoever_searches_it_first_has_it()
    {
        ScriptedRaiders raid = new(HarvesterTests.Player());
        ScriptedPlayer player = raid.First;
        ScriptedPlayer other = raid.Join(43);
        other.Member.Vanished = true;
        HarvesterCoreStates core = player.Raid.HarvesterCore!;
        AtCore(raid, player, 0);
        AtCore(raid, other, 0);

        // The shutters are closed, and nobody can search the core.
        Shoot(player, 0, Shots);
        raid.Press(player, player.Raid.CoreCatalogs!.Core.Interaction(0));
        raid.Run(1);
        Assert.Equal((0, null), (core.Destroyed, player.Member.Inventory.OpenLoot));

        OpenCore(raid, player);
        Assert.Equal(core.WeakPoints, core.Destroyed);
        Assert.Contains("weakPoints=0 ", player.Channels.HarvesterCore, StringComparison.Ordinal);
        AssertLostWeakPoints(player);

        // The level brings the weak points back to a client that loads it again, or loads it later.
        string level = player.Raid.CoreCatalogs.Core.Cell;
        player.ReportVisible((level, false, false));
        raid.Run(1);
        player.Sent.Clear();
        ScriptedPlayer late = raid.Join(44);
        late.Member.Vanished = true;
        AtCore(raid, late, 0);
        AtCore(raid, player, 0);
        AssertLostWeakPoints(player);
        AssertLostWeakPoints(late);

        Search(raid, player, 0);
        Assert.Contains(player.Member.Inventory.LootItems, item => item is not null);
        raid.Press(other, other.Raid.CoreCatalogs!.Core.Interaction(0));
        raid.Run(1);
        Assert.Null(other.Member.Inventory.OpenLoot);
        raid.CloseMenu(player);
        raid.Run(0.5);
        Search(raid, other, 0);
    }

    [Fact]
    public void A_shot_counts_for_a_weak_point_only_when_it_lands_near_it()
    {
        ScriptedRaiders raid = new(HarvesterTests.Player());
        ScriptedPlayer player = raid.First;
        HarvesterCoreStates core = player.Raid.HarvesterCore!;
        LoadBoxes(raid, player);
        Shoot(player, 0, Shots, above: 1000);
        Assert.Equal(new HarvesterWeakPointView(Active: true, Destroyed: false), core.WeakPoint(0));
        Shoot(player, 0, Shots, above: 100);
        Assert.True(core.WeakPoint(0).Destroyed);
    }

    [Fact]
    public void A_player_with_a_power_cell_in_their_hands_cannot_search_the_core()
    {
        ScriptedRaiders raid = new(HarvesterTests.Player());
        ScriptedPlayer player = raid.First;
        OpenCore(raid, player);
        AtCore(raid, player, 0);
        GiveCell(player);
        raid.Press(player, player.Raid.CoreCatalogs!.Core.Interaction(0));
        raid.Run(1);
        Assert.Null(player.Member.Inventory.OpenLoot);
        Assert.StartsWith("Carrying", Assert.Single(player.Channels.RefusedInteractionRequests), StringComparison.Ordinal);

        TakeCell(player);
        raid.Run(1);
        Search(raid, player, 0);
    }

    [Theory]
    [InlineData("disconnects")]
    [InlineData("dead")]
    public void Who_disconnects_or_dies_at_the_open_core_leaves_only_what_they_did_not_take(string what)
    {
        ScriptedRaiders raid = new(HarvesterTests.Player());
        ScriptedPlayer player = raid.First;
        HarvesterCoreLoot loot = player.Raid.CoreLoot!;
        AtCore(raid, player, 0);
        OpenCore(raid, player);
        AtCore(raid, player, 0);
        Search(raid, player, 0);
        raid.Run(15);
        RaidInventory inventory = player.Member.Inventory;
        ContainerItem?[] items = [.. inventory.LootItems];
        int taken = Array.FindIndex(items, item => item is not null);
        int free = inventory.Containers[inventory.Backpack].Items.Index().First(slot => slot.Item is null).Index;
        Assert.True(inventory.Apply(RaidEndTests.Move(inventory.OpenLoot!.Value, (ushort)taken, inventory.Backpack, (ushort)free), out string? rejection), rejection);

        HarvesterTests.Stop(raid, player, what);
        raid.Run(1);
        Assert.Equal((null, null), (loot.Get(0).Player, inventory.OpenLoot));
        Assert.Equal(items.Select((item, slot) => slot == taken ? null : item?.Id), loot.Items(0).Select(item => item?.Id));
    }

    [Fact]
    public void A_player_who_comes_later_gets_the_core_as_it_is()
    {
        ScriptedRaiders raid = new(HarvesterTests.Player());
        ScriptedPlayer player = raid.First;
        RaidWorld world = player.Raid;
        GiveCell(player);
        AtBox(raid, player, 1);
        Load(raid, player, 1);
        raid.Run(HarvesterCoreClasses.HatchSeconds + 0.5);
        ScriptedPlayer late = raid.Join(43);
        AtCore(raid, late, 0);
        HarvesterCoreStates core = world.HarvesterCore!;
        HarvesterCoreCatalogs catalogs = world.CoreCatalogs!;
        ChannelBunch opened = Opened(late, world.Channels.HarvesterCore.Channel(0));
        SharedContainerState closed = new();
        Assert.Equal(catalogs.Core.OpenBunch(0, opened.Channel, opened.Sequence!.Value, new HarvesterCoreShown(core.View, closed, closed, closed)).Payload, opened.Payload);
        for (int box = 0; box < core.Boxes; box++)
        {
            ChannelBunch bunch = Opened(late, world.Channels.HarvesterBoxes.Channel(box));
            Assert.Equal(catalogs.Boxes.OpenBunch(box, bunch.Channel, bunch.Sequence!.Value, core.Box(box)).Payload, bunch.Payload);
        }

        for (int point = 0; point < core.WeakPoints; point++)
        {
            ChannelBunch bunch = Opened(late, world.Channels.HarvesterWeakPoints.Channel(point));
            Assert.Equal(catalogs.WeakPoints.OpenBunch(point, bunch.Channel, bunch.Sequence!.Value, core.WeakPoint(point)).Payload, bunch.Payload);
        }
    }

    // A client got every weak point once and lost it as destroyed.
    private static void AssertLostWeakPoints(ScriptedPlayer player) => Assert.All(Enumerable.Range(0, player.Raid.HarvesterCore!.WeakPoints), point =>
    {
        int channel = player.Raid.Channels.HarvesterWeakPoints.Channel(point);
        Assert.Single(player.Sent, bunch => bunch.Channel == channel && bunch.Opened);
        Assert.Single(player.Sent, bunch => bunch.Channel == channel && bunch.CloseReason == Bunches.Destroyed);
    });

    private static ChannelBunch Opened(ScriptedPlayer player, int channel) => Assert.Single(player.Sent, bunch => bunch.Channel == channel && bunch.Opened);

    // Puts a new power cell into a player's hands; its index.
    private static int GiveCell(ScriptedPlayer player)
    {
        CarryableDefinition cell = RealGameData.Data.Carryables.First(carryable => player.Raid.HarvesterCore!.Design(0).Drop.Accepts.Any(carryable.Has));
        WorldCarryable placed = player.Raid.Carryables.Place(cell.Class, player.Member.Spawn.Location, default, default, 0)!;
        Assert.True(player.Raid.Carryables.PickUp(placed.Index, player.Member.Id));
        return placed.Index;
    }

    // The power cell in a player's hands is gone.
    private static void TakeCell(ScriptedPlayer player) =>
        Assert.Contains(player.Raid.HarvesterCore!.Design(0).Drop.Accepts, tag => player.Raid.Carryables.Take(player.Member.Id, tag) is not null);

    private static double Health(ScriptedPlayer player) => player.Member.Vitals.Health + player.Member.Vitals.Shield.Health;

    private static ulong Use(ScriptedPlayer player, int box, HarvesterBoxUse use) => player.Raid.CoreCatalogs!.Boxes.Interaction(box, use);

    private static void AtBox(ScriptedRaiders raid, ScriptedPlayer player, int box) => At(raid, player, player.Raid.HarvesterCore!.Design(box).Location(HarvesterBoxUse.Drop));

    private static void AtCore(ScriptedRaiders raid, ScriptedPlayer player, int container) => At(raid, player, player.Raid.CoreLoot!.Design(container).Location);

    // Puts a player somewhere in the Harvester, with its level.
    private static void At(ScriptedRaiders raid, ScriptedPlayer player, Vector3D place)
    {
        raid.StandAt(player, place);
        player.ReportVisible((player.Raid.CoreCatalogs!.Core.Cell, true, false));
        raid.Run(1);
    }

    private static void OpenHatch(ScriptedRaiders raid, ScriptedPlayer player, int box)
    {
        HarvesterCoreStates core = player.Raid.HarvesterCore!;
        raid.Press(player, Use(player, box, HarvesterBoxUse.Hatch));
        raid.Run(core.Design(box).Button.EndsAt(0) + HarvesterCoreClasses.HatchSeconds + PlayerChannels.BreachEndingSeconds + 0.3);
        Assert.Equal(HarvesterBoxState.Open, core.Box(box).Hatch);
    }

    // A player who has a power cell and is at a box loads it.
    private static void Load(ScriptedRaiders raid, ScriptedPlayer player, int box)
    {
        OpenHatch(raid, player, box);
        raid.Press(player, Use(player, box, HarvesterBoxUse.Drop));
        raid.Run(player.Raid.HarvesterCore!.Design(box).Drop.Interaction.EndsAt(0) + PlayerChannels.BreachEndingSeconds + 0.3);
        Assert.True(player.Raid.HarvesterCore.Box(box).Loaded);
    }

    // Serves only one connection until nobody is at a box any more: those of the others do not know yet how that ended.
    private static void ServeUntilFree(ScriptedRaiders raid, ScriptedPlayer served, int box)
    {
        HarvesterCoreStates core = served.Raid.HarvesterCore!;
        for (int tick = 0; tick < 100 && core.Box(box).Hold is not null; tick++)
        {
            raid.ServeWithoutInput(served);
        }

        Assert.Null(core.Box(box).Hold);
    }

    // A player loads every box and waits until the shutters are open.
    private static void LoadBoxes(ScriptedRaiders raid, ScriptedPlayer player)
    {
        for (int box = 0; box < player.Raid.HarvesterCore!.Boxes; box++)
        {
            GiveCell(player);
            AtBox(raid, player, box);
            Load(raid, player, box);
        }

        RunUntil(raid, HarvesterCoreState.Stage3, 30);
    }

    // A player loads every box, shoots every weak point and waits until the core is open.
    private static void OpenCore(ScriptedRaiders raid, ScriptedPlayer player)
    {
        LoadBoxes(raid, player);
        for (int point = 0; point < player.Raid.HarvesterCore!.WeakPoints; point++)
        {
            Shoot(player, point, Shots);
            Assert.True(player.Raid.HarvesterCore.WeakPoint(point).Destroyed);
        }

        RunUntil(raid, HarvesterCoreState.Open, 10);
        raid.Run(0.5);
    }

    // The player's client says that bullets of the gun in their hands hit a weak point, this far above it.
    private static void Shoot(ScriptedPlayer player, int weakPoint, int shots, double above = 0)
    {
        ulong actor = player.Raid.CoreCatalogs!.WeakPoints.Actor(weakPoint);
        Vector3D from = player.Member.Motion!.Motion.Position;
        Vector3D at = player.Raid.HarvesterCore!.WeakPointDesign(weakPoint).Location;
        at = at with { Z = at.Z + above };
        HitResult hit = new() { BlockingHit = true, Location = at, ImpactPoint = at, TraceStart = from, TraceEnd = at, HitObject = ActorInstanceHandle.Of(actor) };
        BulletHit bullet = new BulletHit(player.Member.Id, "", 1, BulletHitTarget.World, actor, null, hit, 0, null, 0).FromHand(player.Raid);
        Assert.NotNull(bullet.Shot);
        for (int shot = 0; shot < shots; shot++)
        {
            player.Raid.BulletHits.Sink!.Hit(bullet);
        }
    }

    // A player at the open core looks into a container.
    private static void Search(ScriptedRaiders raid, ScriptedPlayer player, int container)
    {
        raid.Press(player, player.Raid.CoreCatalogs!.Core.Interaction(container));
        raid.Run(player.Raid.CoreLoot!.Design(container).AlignmentSeconds + 1);
        Assert.NotNull(player.Member.Inventory.OpenLoot);
    }

    private static void RunUntil(ScriptedRaiders raid, HarvesterCoreState state, double limit)
    {
        double end = raid.World + limit;
        while (raid.First.Raid.HarvesterCore!.State != state)
        {
            Assert.True(raid.World < end, $"the core is {raid.First.Raid.HarvesterCore.State}, not {state}");
            raid.Run(0.1);
        }
    }
}
