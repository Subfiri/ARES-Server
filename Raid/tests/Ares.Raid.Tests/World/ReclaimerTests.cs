using System.Diagnostics;
using Ares.Raid.World.Enemies;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>What a Reclaimer does when raiders climb on it, breach it or shoot it, and how many of them come.</summary>
public sealed class ReclaimerTests(ITestOutputHelper output)
{
    private const double Floor = ReclaimerFight.Floor;
    private const long Raider = 7;
    private const byte EmergencyTakeoff = 1;
    private const byte Alert = 2;
    private const byte Takeoff = 3;
    private const byte Landing = 4;

    [Fact]
    public void Breached_on_the_ground_it_shields_itself_and_goes_up_to_the_ship()
    {
        ReclaimerFight fight = Standing();
        WorldArc arc = fight.Reclaimer;
        Assert.Equal(CurrentInteractionState.Idle, fight.Arcs.BreachView(arc)!.Value.State);
        Breach(fight);

        Assert.True(fight.Arcs.BreachedBy(arc, Raider));
        Assert.Equal(ArcDockingState.Waiting, fight.Docking);
        Assert.Equal(CurrentInteractionState.Disabled, fight.Arcs.BreachView(arc)!.Value.State);
        Assert.False(fight.Arcs.TryBreach(arc, Raider, fight.Now, fight.Now + 3));
        fight.Run(0.5);
        Assert.True(fight.Arcs.Shield(arc)!.Value.Up);

        double breached = fight.Now;
        fight.Until(() => fight.Pose.Location.Z > Floor + 300, 10);
        Assert.Equal((1, 0), (fight.Starts(EmergencyTakeoff), fight.Starts(Takeoff)));
        fight.Until(() => fight.Docking == ArcDockingState.Docked, 90);
        output.WriteLine($"docked {fight.Now - breached:0.0} s after the breach");
        Assert.InRange(fight.FromPlace, 0, 30);
        Assert.Equal(1, fight.Docks.Taken);

        // Twenty seconds after the breach its hatch can be forced again.
        fight.Until(() => fight.Now > breached + 21, 30, required: false);
        Assert.Equal(CurrentInteractionState.Idle, fight.Arcs.BreachView(arc)!.Value.State);
    }

    [Fact]
    public void Breached_at_the_ship_it_leaves()
    {
        ReclaimerFight fight = new();
        fight.Until(() => fight.Docking == ArcDockingState.Docked, 90);
        fight.Run(1);
        double docked = fight.Now;
        Breach(fight);
        fight.Until(() => fight.Docking == ArcDockingState.Landed, 10);

        // It never stays less than eight seconds.
        Assert.InRange(fight.Now - docked, 6.5, 8);
        Assert.Equal(0, fight.Docks.Taken);
        fight.Until(() => fight.Pose.Location.Z < ReclaimerFight.Ship.Z - 5000, 60);
    }

    [Fact]
    public void A_breach_ends_without_success_when_the_raider_lets_go_or_it_dies()
    {
        ReclaimerFight fight = Standing();
        WorldArc arc = fight.Reclaimer;
        Assert.True(fight.Arcs.TryBreach(arc, Raider, fight.Now, fight.Now + 3));
        Assert.Equal(new ArcBreachView(CurrentInteractionState.Ongoing, fight.Now), fight.Arcs.BreachView(arc));
        Assert.False(fight.Arcs.TryBreach(arc, Raider + 1, fight.Now, fight.Now + 3));
        fight.Run(1);
        fight.Arcs.ReleaseBreach(Raider);
        fight.Run(4);
        Assert.False(fight.Arcs.BreachedBy(arc, Raider));

        Assert.True(fight.Arcs.TryBreach(arc, Raider, fight.Now, fight.Now + 3));
        fight.Destroy();
        fight.Run(4);
        Assert.Equal((false, false), (fight.Arcs.HoldsBreach(arc, Raider), fight.Arcs.BreachedBy(arc, Raider)));
        Assert.Null(fight.Arcs.ByBreach(arc.BreachInteraction));
    }

    [Fact]
    public void It_does_not_see_anyone_but_feels_who_stands_on_it_and_calls_the_others()
    {
        ReclaimerFight fight = Standing();
        Vector3D at = fight.Pose.Location;
        fight.Player(ReclaimerFight.Target, at with { X = at.X + 800, Z = Floor });
        fight.Run(5);
        Assert.Equal(ArcAiState.Idle, fight.Arcs.AiState(fight.Reclaimer).Alertness);
        Assert.Equal(0, fight.Starts(Alert));

        fight.Put(ReclaimerFight.Target, at with { Z = at.Z + 160 }, onMovingObject: true);
        fight.Until(() => fight.Arcs.AiState(fight.Reclaimer).Alertness == ArcAiState.Combat, 2);
        fight.Until(() => fight.Starts(Alert) == 1, 5);

        // It stays for half a minute, then takes off in a hurry and docks with who is still on it.
        double felt = fight.Now;
        fight.Until(() =>
        {
            Vector3D now = fight.Pose.Location;
            fight.Put(ReclaimerFight.Target, now with { Z = now.Z + 160 }, onMovingObject: true);
            return fight.Starts(EmergencyTakeoff) > 0;
        }, 60);
        output.WriteLine($"takes off {fight.Now - felt:0.0} s after it felt the raider");
        fight.Until(() => fight.Docking == ArcDockingState.Docked, 90);
    }

    [Fact]
    public void Two_that_felt_the_same_raider_do_not_keep_each_other_fighting()
    {
        ReclaimerFight fight = Standing();
        Vector3D at = fight.Pose.Location;
        WorldArc other = fight.Spawn(at with { Y = at.Y + 3000, Z = at.Z + 1000 });
        fight.Player(ReclaimerFight.Target, at with { Z = at.Z + 160 });
        fight.Run(1);
        Vector3D there = fight.Arcs.Pose(other).Location;
        fight.Put(ReclaimerFight.Target, there with { Z = there.Z + 50 });
        fight.Run(1);
        Assert.Equal((ArcAiState.Combat, ArcAiState.Combat), (fight.Arcs.AiState(fight.Reclaimer).Alertness, fight.Arcs.AiState(other).Alertness));

        fight.Put(ReclaimerFight.Target, at with { X = at.X - 50000 });
        double left = fight.Now;
        fight.Until(() => fight.Arcs.AiState(fight.Reclaimer).Alertness != ArcAiState.Combat && fight.Arcs.AiState(other).Alertness != ArcAiState.Combat, 60);
        output.WriteLine($"both are calm after {fight.Now - left:0.0} s");
    }

    [Fact]
    public void One_that_cannot_dock_gives_its_place_back()
    {
        ReclaimerFight fight = new(change: build => build.Hazards is { } hazards ? build with { Hazards = hazards with { Dock = null } } : build);
        fight.Until(() => fight.Docks.Taken == 1, 90);
        double took = fight.Now;
        fight.Until(() => fight.Docks.Taken == 0, 40);
        output.WriteLine($"it gives up after {fight.Now - took:0.0} s");
        Assert.Equal(ArcDockingState.Landed, fight.Docking);
        fight.Until(() => fight.Docks.Taken == 1, 20, required: false);
        Assert.Equal(0, fight.Docks.Taken);
    }

    [Fact]
    public void One_that_something_holds_up_on_its_way_to_the_ship_gives_up()
    {
        // A wall higher than the ship stands between them.
        ReclaimerFight fight = new(wall: true);
        fight.Until(() => fight.Starts(Landing) > 0, 120);
        output.WriteLine($"lands after {fight.Now:0.0} s");
        Assert.Equal(0, fight.Docks.Taken);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Destroyed_it_falls_to_the_ground_and_from_the_ship_away_from_it(bool docked)
    {
        ReclaimerFight fight = new();
        fight.Until(() => docked ? fight.Docking == ArcDockingState.Docked : fight.Now >= 3, 90);
        Vector3D died = fight.Pose.Location;
        Assert.True(fight.Arcs.Kill(fight.Reclaimer));
        Assert.Equal(0, fight.Docks.Taken);
        fight.Until(() => fight.Arcs.WreckAndPartsAtRest(fight.Reclaimer), 40);
        Vector3D rests = fight.Arcs.WreckLocation(fight.Reclaimer, 0);
        output.WriteLine($"falls {died.X - rests.X:0} cm astern and lies {rests.Z - Floor:0} cm up");
        Assert.InRange(rests.Z - Floor, -60, 400);
        if (docked)
        {
            Assert.InRange(died.X - rests.X, 2000, 8000);
        }
    }

    [Fact]
    public void It_dies_of_a_few_rounds_into_its_frame()
    {
        ReclaimerFight fight = Standing();
        int shots = 0;
        for (; !fight.Arcs.IsWreck(fight.Reclaimer) && shots < 200; shots++)
        {
            fight.Shoot(0);
        }

        output.WriteLine($"{shots} rounds");
        Assert.InRange(shots, 5, 60);
    }

    [Fact]
    public void One_comes_every_half_minute_until_there_are_fifteen_and_never_right_before_a_raider()
    {
        ReclaimerFight fight = new();
        Vector3D ship = ReclaimerFight.Ship;
        Vector3D raider = ship with { X = ship.X + 17500, Z = Floor };
        fight.Player(ReclaimerFight.Target, raider);
        int before = 1;
        List<double> came = [];
        fight.Until(() =>
        {
            fight.Arcs.BringFerries(Arcs.Reclaimer, fight.Now, 5);
            if (fight.Arcs.LivingFerries == before)
            {
                return false;
            }

            before++;
            came.Add(fight.Now);
            Vector3D place = fight.Arcs.All[^1].Location;
            Assert.Equal(17500, double.Hypot(place.X - ship.X, place.Y - ship.Y), 1.0);
            Assert.InRange(double.Hypot(place.X - raider.X, place.Y - raider.Y), 7400, 40000);
            return false;
        }, 600, required: false);
        Assert.Equal(14, came.Count);
        Assert.Equal(15, fight.Arcs.LivingFerries);
        Assert.All(came.Zip(came.Skip(1)), pair => Assert.InRange(pair.Second - pair.First, 29.9, 60.1));

        Assert.True(fight.Arcs.Kill(fight.Reclaimer));
        fight.Until(() =>
        {
            fight.Arcs.BringFerries(Arcs.Reclaimer, fight.Now, 5);
            return fight.Arcs.All.Count == 16;
        }, 61);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(15)]
    public void Many_of_them_cost_little(int count)
    {
        ReclaimerFight fight = new();
        for (int other = 1; other < count; other++)
        {
            double way = Math.Tau * other / count;
            _ = fight.Spawn(new Vector3D(ReclaimerFight.Ship.X + (17500 * Math.Cos(way)), ReclaimerFight.Ship.Y + (17500 * Math.Sin(way)), Floor + 1200));
        }

        fight.Run(10);
        long start = Stopwatch.GetTimestamp();
        fight.Run(60);
        double perTick = Stopwatch.GetElapsedTime(start).TotalMilliseconds / (60 / ReclaimerFight.Step);
        output.WriteLine($"{count}: {perTick:0.000} ms per tick");
        Assert.InRange(perTick, 0, 5);
    }

    // One that stands on the ground, with the ship there.
    private static ReclaimerFight Standing()
    {
        ReclaimerFight fight = new(ship: false);
        fight.Until(() => fight.Pose is { Velocity: { X: 0, Y: 0, Z: 0 }, Location.Z: < Floor + 100 }, 120);
        fight.Arcs.Docks = fight.Docks;
        return fight;
    }

    private static void Breach(ReclaimerFight fight)
    {
        Assert.True(fight.Arcs.TryBreach(fight.Reclaimer, Raider, fight.Now, fight.Now + 3));
        fight.Until(() => !fight.Arcs.HoldsBreach(fight.Reclaimer, Raider), 3.1);
    }
}
