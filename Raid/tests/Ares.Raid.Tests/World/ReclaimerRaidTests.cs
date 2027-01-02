using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>Reclaimers in a raid: who brings them, what clients are told of them and how a player breaches one.</summary>
public sealed class ReclaimerRaidTests(ITestOutputHelper output)
{
    [Fact]
    public void They_come_to_the_ship_once_it_is_there()
    {
        SkipWithoutReclaimer();
        RaidGameData game = RealMaps.Game(GameNames.Maps.Dam);
        RoundConfiguration round = TestGameData.Data.MapConditions["Frigate"];
        Assert.SkipWhen(game.LacksReclaimers(round), "The game data was extracted before it had the places Reclaimers dock at");

        // The same seed gives the same place for the ship, above ground this time.
        Vector3D above = new ScriptedPlayer(gameData: game, condition: round).Raid.Frigate!.Pose.Location;
        ScriptedRaiders raid = new(new ScriptedPlayer(gameData: game, condition: round, collision: TurbineFight.Ground(above with { Z = above.Z - 7000 })) { Member = { Vanished = true } });
        WorldArcs arcs = raid.First.Raid.Arcs;
        Assert.Null(arcs.Docks);
        raid.RunTo(raid.First.Raid.Frigate!.LandsAt!.Value + 1);
        Assert.NotNull(arcs.Docks);
        Assert.DoesNotContain(arcs.All, arc => arc.Class == Arcs.Reclaimer);
        raid.Run(65);
        WorldArc[] came = [.. arcs.All.Where(arc => arc.Class == Arcs.Reclaimer)];
        Assert.InRange(came.Length, 1, 2);
        Vector3D ship = raid.First.Raid.Frigate!.Pose.Location;
        Assert.All(came, arc => Assert.Equal(17500, double.Hypot(arc.Location.X - ship.X, arc.Location.Y - ship.Y), 1.0));
        raid.Run(60);
        output.WriteLine($"{came.Length} came; the first is {arcs.DockingOf(came[0])}");
        Assert.InRange(arcs.Docks.Taken, 1, 5);
    }

    [Fact]
    public void A_raid_without_the_ship_has_none()
    {
        ScriptedRaiders raid = new(new ScriptedPlayer());
        raid.Run(65);
        Assert.Null(raid.First.Raid.Arcs.Docks);
        Assert.DoesNotContain(raid.First.Raid.Arcs.All, arc => arc.Class == Arcs.Reclaimer);
    }

    [Fact]
    public void An_operator_spawns_one_and_clients_get_it()
    {
        SkipWithoutReclaimer();
        ScriptedPlayer session = new();
        session.Possess();
        (_, double at) = session.Settle(30, 100);
        Assert.Equal(Arcs.Reclaimer, Arcs.Find("reclaimer"));
        Assert.Equal(AdminRefusal.None, session.Channels.SpawnArc(Arcs.Reclaimer, out WorldArc? arc));
        for (int step = 0; step < 10; step++)
        {
            session.Service(at += 0.1);
        }

        Assert.True(session.Channels.HasArc(arc!.Index));
        Assert.Empty(session.Channels.ArcFailures);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_player_breaches_one_that_stands_on_the_ground(bool moves)
    {
        SkipWithoutReclaimer();
        Vector3D at = new ScriptedPlayer().Member.Spawn.Location;
        ScriptedRaiders raid = new(new ScriptedPlayer(collision: TurbineFight.Ground(at)) { Member = { Vanished = true } });
        ScriptedPlayer player = raid.First;
        WorldArcs arcs = player.Raid.Arcs;
        WorldArc arc = arcs.Spawn(Arcs.Reclaimer, at with { Z = at.Z + 1000 }, default)!;
        for (int second = 0; second < 90 && (arcs.Pose(arc).Location.Z > at.Z + 100 || arcs.Pose(arc).Velocity != default); second++)
        {
            raid.Run(1);
        }

        raid.StandAt(player, arcs.BreachPlace(arc));
        raid.Run(1);
        Assert.True(player.Channels.HasArc(arc.Index));
        StableSubobjectExport named = Assert.Single(player.Sent.Where(bunch => bunch.PackageExports).SelectMany(bunch => Exports(bunch).Records.Values).OfType<StableSubobjectExport>(),
            export => export.Guid == arc.BreachInteraction);
        Assert.Equal((ArcDockingClass.BreachComponent, arc.Guid), (named.Path, named.OuterGuid));
        Assert.Equal(1, Told(player, arcs, arc, CurrentInteractionState.Idle));

        raid.Press(player, arc.BreachInteraction);
        raid.Run(1);
        Assert.True(arcs.HoldsBreach(arc, player.Member.Id));
        if (moves)
        {
            raid.Move(player);
            raid.Run(4);
            Assert.False(arcs.BreachedBy(arc, player.Member.Id));
            Assert.Equal(ArcDockingState.Landed, arcs.DockingOf(arc));
            return;
        }

        raid.Run(3.5);
        Assert.True(arcs.BreachedBy(arc, player.Member.Id));
        Assert.Equal(ArcDockingState.Waiting, arcs.DockingOf(arc));
        Assert.Equal(1, Told(player, arcs, arc, CurrentInteractionState.Disabled));
    }

    /// <summary>The ARC steers to its place without regard to what is in between, so nothing may be.</summary>
    [RealDataFact]
    public void Nothing_of_the_real_ship_is_in_the_way_to_its_places()
    {
        FrigateArrival frigate = RealGameData.Data.MapConditions["Frigate"].Frigate!;
        Assert.SkipWhen(frigate.Docks is null, "The game data was extracted before it had the places ARCs dock at");
        MapCollision ship = MapCollisionLoader.LoadArrivals(RealGameData.Directory!, out string? problem) ?? throw new InvalidOperationException(problem);
        CollisionWorld world = new(new CollisionTrees(ArrivalCollisionTests.Ground(), ship), arrivals: [new Arrival(frigate.Level, default, new Rotator(0, 0, 0), () => true)]);
        Double3 entry = Double3.From(frigate.Docks.Entry.Translation);
        foreach ((int index, Transform point) in frigate.Docks.Points.Index())
        {
            Double3 place = Double3.From(point.Translation);
            Double3 behind = place + ArcHoverMath.Rotate(point.Rotation, new Double3(-1500, 0, 300));
            CollisionHit? inward = Sweep(behind, place);
            CollisionHit? outward = Sweep(behind, entry);
            output.WriteLine($"place {index}: in {inward?.Point} out {outward?.Point}");
            Assert.Null(outward);

            // It hangs right at the ship: what it touches is at its very place.
            Assert.True(inward is null || (Double3.From(inward.Value.Point) - place).Length() < 300);
        }

        return;

        CollisionHit? Sweep(Double3 from, Double3 to) =>
            world.SweepSphere((from + Up(150)).ToVector3D(), (to + Up(150)).ToVector3D(), 200, GameCollisionChannels.Minion, CollisionComplexity.Simple);

        static Double3 Up(double height) => new(0, 0, height);
    }

    private static void SkipWithoutReclaimer() =>
        Assert.SkipUnless(TestGameData.Raid.ArcBuilds.ContainsKey(Arcs.Reclaimer), "The game data was extracted before it had the Reclaimer");

    private static ObjectExports Exports(ChannelBunch bunch) => ObjectExports.Read(new BitReader(bunch.Payload, bunch.PayloadBits)).Exports;

    // How often a client was told that the interaction is in a state.
    private static int Told(ScriptedPlayer player, WorldArcs arcs, WorldArc arc, CurrentInteractionState state) =>
        player.Sent.Count(bunch => arcs.BreachBunch(arc, bunch.Channel, new ArcBreachView(state, null)) is var told && told.PayloadBits == bunch.PayloadBits && told.Payload.SequenceEqual(bunch.Payload));
}
