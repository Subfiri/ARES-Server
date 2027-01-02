using System.Globalization;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Loot;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>Players searching the parts that broke off a large ARC that lives on.</summary>
public sealed partial class ArcWreckLootTests
{
    [Theory]
    [InlineData("leaper", "45", 45, 300)]
    [InlineData("queen", "30", 24, 900)]
    [InlineData("matriarch", "39", 33, 900)]
    [InlineData("bastion", "21", 17, 150)]
    public void A_leg_that_breaks_off_a_living_arc_is_searched_where_it_lies_and_once(string name, string breaks, int part, double length)
    {
        Scene scene = Living(name);
        (WorldArcs arcs, WorldArc arc) = (scene.Arcs, scene.Arc);
        int leg = IndexOf(arc, part);
        Assert.Empty(arcs.ShownParts(arc));
        Assert.NotNull(arcs.Break(arc, breaks));
        scene.Run(5);
        Assert.False(arcs.IsWreck(arc));
        Assert.Equal([leg], arcs.ShownParts(arc));
        Assert.Equal([new ArcDebrisContainer(ArcWreckLoot.ContainerId(arc.Index, part), part)], Service(arcs, arc).Containers);
        Assert.Empty(Service(arcs, arc).RemovedParts);

        // Both clients got its search alone, named as they name it, and it is at the middle of the leg as it lies for them.
        Vector3D lies = arcs.WreckLocation(arc, leg);
        Vector3D knee = ArcPartPoses.FromValue(arcs.State(arc)[arc.Class.PartPosesSlot!.Value].Value).Parts.Single(pose => pose.PartId == part).Location;
        Vector3D half = new(lies.X - knee.X, lies.Y - knee.Y, lies.Z - knee.Z);
        Assert.InRange(2 * ArcRoutes.Distance(lies, knee), length, length + 100);
        foreach (ScriptedPlayer player in scene.Players)
        {
            Assert.Equal([arc.PartInteraction(leg)], NamedSearches(arc, player));
            Assert.Equal([arc.PartInteraction(leg)], Searches(scene, player));
            Assert.InRange(ArcRoutes.Distance(lies, ShownPlace(scene, player, leg)), 0, 1.1);
        }

        // The prompt comes up all along it: they search it from its foot.
        (scene.Beside, scene.Offset) = (leg, half);
        Empty(scene, scene.First, leg);
        Assert.Equal([part], Service(arcs, arc).RemovedParts);
        Assert.Equal([part], ArcPartPoses.FromValue(arcs.State(arc)[arc.Class.PartPosesSlot!.Value].Value).Parts.Where(pose => pose.State == ArcPartPose.Gone).Select(pose => pose.PartId));
        scene.Press(scene.Second, arc.PartInteraction(leg));
        scene.Run(2);
        Assert.Null(scene.Second.Member.Inventory.OpenLoot);

        // The wreck has everything else: what was taken stays taken, also for a client that sees the ARC only now.
        Assert.False(arcs.WreckEmptied(arc));
        scene.Kill();
        Assert.True(arcs.WreckSearchable(arc));
        Assert.Null(arcs.ByWreckInteraction(arc.PartInteraction(leg)));
        Assert.Equal([part], ArcDebrisContainersOf(arcs.DeathState(arc), arc).RemovedParts);
        Assert.Equal([part], ArcDebrisContainersOf(arcs.OpenState(arc), arc).RemovedParts);
        ulong[] others = [.. Enumerable.Range(0, WorldArcs.SearchedParts(arc)).Where(index => index != leg).Select(arc.PartInteraction)];
        Assert.All(scene.Players, player => Assert.Equal(others, NamedSearches(arc, player)));
        Assert.All(scene.Players, player => Assert.Equal(others.Order(), Searches(scene, player).Order()));
        ScriptedPlayer third = scene.Join();

        // Each once; the names may go in several bunches, of which the smaller ones can go first.
        Assert.Equal(others, NamedSearches(arc, third).Order());
        Assert.Equal(others.Order(), Searches(scene, third).Order());
    }

    [Fact]
    public void A_leg_that_is_open_when_its_arc_dies_stays_open_and_keeps_what_is_left_in_it()
    {
        Scene scene = Living("leaper");
        (WorldArcs arcs, WorldArc arc) = (scene.Arcs, scene.Arc);
        const int Leg = 3;
        WreckPart part = new(arc.Index, Leg);
        Assert.NotNull(arcs.Break(arc, "45"));
        scene.Run(5);
        scene.Beside = Leg;
        scene.Press(scene.First, arc.PartInteraction(Leg));
        scene.RunUntil(() => scene.First.Member.Inventory.OpenLoot is not null, 2);
        IReadOnlyList<ContainerItem?> items = scene.Loot.Items(part);

        scene.Kill();
        Assert.Equal(42, scene.Loot.HolderOf(part));
        Assert.NotNull(scene.First.Member.Inventory.OpenLoot);

        // The clients have its search already; only the rest is new to them.
        Assert.All(scene.Players, player => Assert.DoesNotContain(arc.PartInteraction(Leg), NamedSearches(arc, player)));
        Assert.All(scene.Players, player => Assert.Equal(WorldArcs.SearchedParts(arc) - 1, NamedSearches(arc, player).Count));
        scene.Input(scene.First, request: MenuClosed);
        scene.Run(4 * Tick);
        Assert.Null(scene.First.Member.Inventory.OpenLoot);
        Assert.Equal(items.Select(item => item?.Id), scene.Loot.Items(part).Select(item => item?.Id));
        Assert.Equal((arc, Leg), arcs.ByWreckInteraction(arc.PartInteraction(Leg)));
        scene.Press(scene.Second, arc.PartInteraction(Leg));
        scene.RunUntil(() => scene.Second.Member.Inventory.OpenLoot is not null, 2);
        Assert.Equal(43, scene.Loot.HolderOf(part));
    }

    /// <summary>The client makes a search only for a part that broke itself.</summary>
    [Fact]
    public void The_armor_on_a_leg_that_fell_off_a_queen_is_searched_once_it_breaks_too()
    {
        Scene scene = Living("queen");
        (WorldArcs arcs, WorldArc arc) = (scene.Arcs, scene.Arc);
        int[] index = [IndexOf(arc, 24), IndexOf(arc, 29)];
        Assert.NotNull(arcs.Break(arc, "30"));
        scene.Run(5);
        Assert.Equal([index[0]], arcs.ShownParts(arc));
        Assert.Null(arcs.ByWreckInteraction(arc.PartInteraction(index[1])));
        Assert.NotNull(arcs.Break(arc, "29"));
        scene.Run(3);
        Assert.Equal(index.Order(), arcs.ShownParts(arc));
        Assert.All(scene.Players, player => Assert.Equal(index.Select(arc.PartInteraction).Order(), Searches(scene, player).Order()));
    }

    /// <summary>Large armor with nothing in it falls off like a leg, but there is no search for it.</summary>
    [Theory]
    [InlineData("queen")]
    [InlineData("matriarch")]
    [InlineData("bombardier")]
    public void Large_armor_with_nothing_in_it_is_never_searched(string name)
    {
        ArcClass type = Arcs.Find(name)!;
        if (TestGameData.Data.ArcWalkers.ByClass.GetValueOrDefault(type.Class.Class)?.Carried.Where(part => part.Empty).Select(part => part.PartId).ToArray() is not { Length: > 0 } empty)
        {
            Assert.Skip("The game data was extracted before it had such armor");
            return;
        }

        Scene scene = Living(name);
        (WorldArcs arcs, WorldArc arc) = (scene.Arcs, scene.Arc);
        Assert.Empty(empty.Intersect(Enumerable.Range(0, WorldArcs.SearchedParts(arc)).Select(index => arcs.SearchedPartId(arc, index))));
        Assert.NotNull(arcs.Break(arc, empty[0].ToString(CultureInfo.InvariantCulture)));
        scene.Run(3);
        Assert.False(arcs.IsWreck(arc));
        Assert.Empty(arcs.ShownParts(arc));
        Assert.All(scene.Players, player => Assert.Empty(Searches(scene, player)));

        scene.Kill();
        Assert.Empty(empty.Intersect(Service(arcs, arc).Containers.Select(container => container.PartId)));
    }

    [Fact]
    public void A_player_who_comes_later_can_search_the_leg_of_a_living_arc_too()
    {
        Scene scene = Living("leaper");
        WorldArc arc = scene.Arc;
        Assert.NotNull(scene.Arcs.Break(arc, "45"));
        Assert.NotNull(scene.Arcs.Break(arc, "23"));
        scene.Run(5);
        scene.Beside = 1;
        Empty(scene, scene.First, 1);
        ScriptedPlayer third = scene.Join();
        Assert.False(scene.Arcs.IsWreck(arc));
        Assert.Equal([arc.PartInteraction(3)], Searches(scene, third));
        scene.Beside = 3;
        scene.Press(third, arc.PartInteraction(3));
        scene.RunUntil(() => third.Member.Inventory.OpenLoot is not null, 2);
        Assert.Equal(44, scene.Loot.HolderOf(new WreckPart(arc.Index, 3)));
    }

    [Fact]
    public void Parts_left_empty_before_the_death_count_for_the_wreck_that_goes()
    {
        ArcWreckLoot loot = new(Settings, 7);
        WreckPart[] parts = [new(0, 0), new(0, 1)];
        foreach (WreckPart part in parts)
        {
            loot.CameOff(part, Arcs.Leaper.EnemyType);
            Assert.NotEmpty(loot.Items(part));
            Assert.True(loot.TryHold(part, 42));
            loot.Open(part, 0);
            loot.Close(part, 42, [null], 20);
            Assert.True(loot.EmptiedBeforeDeath(part));
        }

        // Nothing goes while the ARC lives.
        Assert.False(loot.Emptied(0));
        Assert.Empty(loot.TakeRemovals(1000));
        loot.CameOff(parts[0], Arcs.Leaper.EnemyType);
        loot.Died(0, Arcs.Leaper.EnemyType, 1000, 2);
        Assert.True(loot.Emptied(0));
        Assert.False(loot.TryHold(parts[0], 42));
        Assert.Empty(loot.TakeRemovals(1029));
        Assert.Equal([0], loot.TakeRemovals(1030));
    }

    /// <summary>The client shows a prompt only where the server names its search interaction as the client does.</summary>
    [Fact]
    public void The_frame_and_the_thrusters_of_a_Rocketeer_s_wreck_are_searched_where_they_lie()
    {
        Scene scene = new(Arcs.Rocketeer);
        (WorldArcs arcs, WorldArc arc) = (scene.Arcs, scene.Arc);
        ChannelBunch naming = arcs.WreckExportBunch(arc);
        ObjectExports exports = ObjectExports.Read(new BitReader(naming.Payload, naming.PayloadBits)).Exports;
        Assert.Equal(
            [
                "C_HeavyDrone_Missile_C_Part_Frame_0", "C_HeavyDrone_Missile_C_Part_Thruster_17", "C_HeavyDrone_Missile_C_Part_Thruster_22",
                "C_HeavyDrone_Missile_C_Part_Thruster_27", "C_HeavyDrone_Missile_C_Part_Thruster_32",
            ],
            Enumerable.Range(0, WorldArcs.SearchedParts(arc)).Select(index => Assert.IsType<StableSubobjectExport>(exports.Records[arc.PartInteraction(index)]).Path));
        Assert.Equal([0, 17, 22, 27, 32], Service(arcs, arc).Containers.Select(container => container.PartId));

        // Once all of it lies still, the clients have each search where its part lies.
        scene.RunUntil(() => arcs.WreckAndPartsAtRest(arc), 30);
        scene.Run(1);
        Vector3D[] places = [.. Enumerable.Range(0, 5).Select(index => arcs.WreckLocation(arc, index))];
        Assert.All(places, (place, index) => Assert.All(places[..index], other => Assert.True(ArcRoutes.Distance(place, other) > 50)));
        Assert.All(scene.Players, player => Assert.All(places, (place, index) => Assert.InRange(ArcRoutes.Distance(place, ShownPlace(scene, player, index)), 0, 1.1)));

        arcs.DamageEvents.Take();
        scene.Beside = 2;
        Empty(scene, scene.First, 2);
        Assert.Equal([22], Service(arcs, arc).RemovedParts);
        ArcDamageLogEntry opened = Assert.Single(arcs.DamageEvents.Take(), entry => entry.Name == WorldArcs.WreckOpenedEventName);
        Assert.Contains($"arc #{arc.Index} {arc.Class.Name} part 22 ", opened.Entry, StringComparison.Ordinal);
        Assert.DoesNotContain("alive", opened.Entry, StringComparison.Ordinal);
        Assert.False(arcs.WreckEmptied(arc));
    }

    [Fact]
    public void Only_the_frame_of_a_Reclaimer_s_wreck_is_searched()
    {
        Assert.SkipUnless(TestGameData.Raid.ArcBuilds.ContainsKey(Arcs.Reclaimer), "The game data was extracted before it had the Reclaimer");
        Scene scene = new(Arcs.Reclaimer);
        ChannelBunch naming = scene.Arcs.WreckExportBunch(scene.Arc);
        ObjectExports exports = ObjectExports.Read(new BitReader(naming.Payload, naming.PayloadBits)).Exports;
        Assert.Equal(1, WorldArcs.SearchedParts(scene.Arc));
        Assert.Equal("C_Courier_C_Part_Frame_0", Assert.IsType<StableSubobjectExport>(exports.Records[scene.Arc.FrameInteraction]).Path);

        scene.Run(8);
        scene.Press(scene.First, scene.Arc.FrameInteraction);
        scene.RunUntil(() => scene.First.Member.Inventory.OpenLoot is not null, 5);
        Assert.NotNull(scene.First.Member.Inventory.OpenLoot);
    }

    [Fact]
    public void A_thruster_shot_off_a_living_Rocketeer_is_searched_where_it_fell()
    {
        Scene scene = new(Arcs.Rocketeer, dies: false);
        (WorldArcs arcs, WorldArc arc) = (scene.Arcs, scene.Arc);
        int thruster = IndexOf(arc, 27);
        Assert.NotNull(arcs.Break(arc, "27"));
        scene.Run(5);
        Assert.False(arcs.IsWreck(arc));
        Assert.Equal([thruster], arcs.ShownParts(arc));
        Vector3D lies = arcs.WreckLocation(arc, thruster);
        Assert.True(ArcRoutes.Distance(lies, arcs.Pose(arc).Location) > 50);
        Assert.All(scene.Players, player => Assert.InRange(ArcRoutes.Distance(lies, ShownPlace(scene, player, thruster)), 0, 1.1));

        arcs.DamageEvents.Take();
        scene.Beside = thruster;
        Empty(scene, scene.First, thruster);
        Assert.EndsWith("cause alive", Assert.Single(arcs.DamageEvents.Take(), entry => entry.Name == WorldArcs.WreckOpenedEventName).Entry, StringComparison.Ordinal);

        // Its wreck has the rest.
        scene.Kill();
        Assert.Equal([27], Service(arcs, arc).RemovedParts);
        Assert.False(arcs.WreckEmptied(arc));
    }

    /// <summary>The client shows a prompt only where the server names its search interaction as the client does.</summary>
    [Theory]
    [InlineData("surveyor", "C_RollBot_01_Blockout_Normal_C_Part_Armor_", 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12)]
    [InlineData("skulker", "C_Meerkat_C_Part_ArmBase_", SkulkerArc.ArmPartId)]
    [InlineData("comet", "C_Rollbot_Boom_C_Part_Core - Optional_", CometArc.CorePartId)]
    public void The_other_parts_of_a_smaller_arc_s_wreck_are_searched_under_the_names_the_client_gives_them(string name, string prefix, params int[] parts)
    {
        Scene scene = new(Arcs.Find(name)!);
        (WorldArcs arcs, WorldArc arc) = (scene.Arcs, scene.Arc);
        ChannelBunch naming = arcs.WreckExportBunch(arc);
        ObjectExports exports = ObjectExports.Read(new BitReader(naming.Payload, naming.PayloadBits)).Exports;
        Assert.Equal(parts.Select(part => prefix + part.ToString(CultureInfo.InvariantCulture)),
            Enumerable.Range(1, parts.Length).Select(index => Assert.IsType<StableSubobjectExport>(exports.Records[arc.PartInteraction(index)]).Path));
        Assert.Equal([arcs.SearchedPartId(arc), .. parts], Service(arcs, arc).Containers.Select(container => container.PartId));

        // Each has contents of its own.
        scene.RunUntil(() => arcs.WreckAndPartsAtRest(arc), 30);
        RaidInventory inventory = scene.First.Member.Inventory;
        foreach (int index in Enumerable.Range(0, parts.Length + 1))
        {
            scene.Beside = index;
            scene.Press(scene.First, arc.PartInteraction(index));
            scene.RunUntil(() => inventory.OpenLoot is not null, 2);
            Assert.Equal((uint)ArcWreckLoot.ContainerId(arc.Index, arcs.SearchedPartId(arc, index)) ^ 0x80000000UL, OpenContainerId(inventory));
            Assert.Contains(inventory.LootItems, item => item is not null);
            scene.Input(scene.First, request: MenuClosed);
            scene.Run(1);
            Assert.Null(inventory.OpenLoot);
        }
    }

    [Fact]
    public void Armor_shot_off_a_living_Surveyor_is_searched_where_it_fell_and_the_rest_on_its_wreck()
    {
        Scene scene = new(Arcs.Surveyor, dies: false);
        (WorldArcs arcs, WorldArc arc) = (scene.Arcs, scene.Arc);
        int plate = IndexOf(arc, 3);
        Assert.NotNull(arcs.Break(arc, "3"));
        scene.Run(5);
        Assert.False(arcs.IsWreck(arc));
        Assert.Equal([plate], arcs.ShownParts(arc));
        Vector3D lies = arcs.WreckLocation(arc, plate);
        ArcPieceBody body = arc.Class.Pieces.Single(piece => piece.PartId == 3).Body!;
        Assert.All(scene.Players, player => Assert.InRange(ArcRoutes.Distance(lies, ShownPlace(scene, player, plate)), 0, 1.1));
        scene.Beside = plate;
        Empty(scene, scene.First, plate);

        // It stays where it fell, and empty, when the ball dies; its other armor stays on the ball, each part in a place of its own.
        scene.Kill();
        scene.RunUntil(() => arcs.WreckAndPartsAtRest(arc), 30);
        scene.Run(1);
        Assert.Equal(lies, arcs.WreckLocation(arc, plate));
        Assert.Equal([3], Service(arcs, arc).RemovedParts);
        int[] others = [.. Enumerable.Range(1, 12).Where(index => index != plate)];
        Vector3D middle = arcs.WreckLocation(arc);
        double away = double.Hypot(body.Center.Y, body.Center.Z);
        Vector3D[] places = [.. others.Select(index => arcs.WreckLocation(arc, index))];
        Assert.All(places, place => Assert.InRange(ArcRoutes.Distance(place, middle), away - 5, away + 1));
        Assert.All(places, (place, index) => Assert.All(places[..index], other => Assert.True(ArcRoutes.Distance(place, other) > 1)));
        Assert.All(others, index => Assert.Equal(arc.Class.Pieces.Single(piece => piece.PartId == index).Body!.Center, arcs.WreckSearchPoint(arc, index)));

        // Also for a player who comes only now.
        ScriptedPlayer third = scene.Join();
        Assert.Equal([arc.PartInteraction(0), .. others.Select(arc.PartInteraction)], Searches(scene, third).Order());
        Assert.All(scene.Players, player => Assert.All(others, index => Assert.InRange(ArcRoutes.Distance(arcs.WreckLocation(arc, index), ShownPlace(scene, player, index)), 0, 1.1)));
        scene.Beside = 7;
        scene.Press(third, arc.PartInteraction(7));
        scene.RunUntil(() => third.Member.Inventory.OpenLoot is not null, 2);
        Assert.Equal(44, scene.Loot.HolderOf(new WreckPart(arc.Index, 7)));
    }

    private static Scene Living(string name)
    {
        ArcClass type = Arcs.Find(name)!;
        if (!TestGameData.Data.ArcWalkers.ByClass.ContainsKey(type.Class.Class))
        {
            Assert.Skip($"The game data was extracted before it had the {name}");
        }

        return new Scene(type, dies: false);
    }

    // Which of an ARC's searched parts one is, the first being its core or head.
    private static int IndexOf(WorldArc arc, int part) => arc.Class.OtherSearchedParts.ToList().IndexOf(part) + 1;

    // A player opens a part, takes everything and closes it.
    private static void Empty(Scene scene, ScriptedPlayer player, int part)
    {
        RaidInventory inventory = player.Member.Inventory;
        scene.Press(player, scene.Arc.PartInteraction(part));
        scene.RunUntil(() => inventory.OpenLoot is not null, 2);
        int id = ArcWreckLoot.ContainerId(scene.Arc.Index, scene.Arcs.SearchedPartId(scene.Arc, part));
        Assert.Equal((uint)id ^ 0x80000000UL, OpenContainerId(inventory));
        int stacks = inventory.LootItems.Count(item => item is not null);
        scene.RunUntil(() => Shown(inventory) == stacks, 20);
        for (ushort slot = 0; slot < stacks; slot++)
        {
            scene.Input(player, inventory: RaidEndTests.Move(id, slot, inventory.Backpack, Free(inventory)));
            scene.Run(Tick);
        }

        scene.Input(player, request: MenuClosed);
        scene.Run(1);
        Assert.Null(inventory.OpenLoot);
        Assert.True(scene.Loot.Emptied(new WreckPart(scene.Arc.Index, part)));
    }

    // The search interactions of an ARC a client was given names for, in order.
    private static List<ulong> NamedSearches(WorldArc arc, ScriptedPlayer player) =>
    [
        .. player.Sent.Where(bunch => bunch.PackageExports)
            .SelectMany(bunch => ObjectExports.Read(new BitReader(bunch.Payload, bunch.PayloadBits)).Exports.Records)
            .Where(record => record.Value is StableSubobjectExport && record.Key != arc.ItemContainer && InteractionsOf(arc).Contains(record.Key)).Select(record => record.Key),
    ];

    // The search interactions of an ARC a client was sent anything of.
    private static List<ulong> Searches(Scene scene, ScriptedPlayer player) =>
        [.. Blocks(scene, player).Select(block => block.Guid).Where(InteractionsOf(scene.Arc).Contains).Distinct()];

    private static List<ulong> InteractionsOf(WorldArc arc) => [.. Enumerable.Range(0, WorldArcs.SearchedParts(arc)).Select(arc.PartInteraction)];

    // Where a client has the search interaction of a part last.
    private static Vector3D ShownPlace(Scene scene, ScriptedPlayer player, int part) => Blocks(scene, player)
        .Where(block => block.Guid == scene.Arc.PartInteraction(part))
        .Select(block => Decoded(scene, block))
        .Where(values => values.ContainsKey(PropertyNames.RelativeLocation)).Select(values => (Vector3D)values[PropertyNames.RelativeLocation]!).Last();
}
