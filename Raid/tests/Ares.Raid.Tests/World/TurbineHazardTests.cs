using Ares.Common.GameData;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Abilities.Hazards;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.Tests.World;

/// <summary>What a Turbine does to players: its mines, its lightning trails, its shock, its hot hull and its call to other ARCs.</summary>
public sealed class TurbineHazardTests(ITestOutputHelper output)
{
    private const double Floor = TurbineFight.Floor;
    private const ulong Target = TurbineFight.Target;

    private static ArcHazardSet Hazards => TestGameData.Data.ArcHazards.ByClass[Arcs.Turbine.Class.Class];

    [Fact]
    public void It_lays_thirty_mines_around_where_it_lands_before_it_comes_down()
    {
        TurbineFight fight = Landing();
        Vector3D at = fight.Pose.Location;
        Assert.Equal(1, fight.Starts(TurbineArc.MinesCapabilityId));
        Assert.Equal(30, fight.Mines.Count());
        double[] away = [.. fight.Mines.Select(mine => double.Hypot(mine.Location.X - at.X, mine.Location.Y - at.Y))];
        output.WriteLine($"mines lie {away.Min():0} to {away.Max():0} cm away");
        Assert.All(fight.Mines, mine => Assert.Equal(Floor, mine.Location.Z, 1.0));
        Assert.InRange(away.Min(), 300, 2500);
        Assert.InRange(away.Max(), 3000, 8000);

        // All around it, not on one side.
        int[] quarters = [.. fight.Mines.GroupBy(mine => (mine.Location.X > at.X, mine.Location.Y > at.Y)).Select(quarter => quarter.Count())];
        Assert.Equal(4, quarters.Length);
        Assert.All(quarters, count => Assert.InRange(count, 4, 11));
        Assert.Equal(30, fight.Arcs.Hazards.Select(mine => mine.Guid).Distinct().Count());
    }

    [Theory]
    [InlineData(250, 600, false)]
    [InlineData(600, 600, true)]
    [InlineData(600, 1300, false)]
    public void A_mine_blows_up_under_who_moves_fast_near_it(double speed, double distance, bool blows)
    {
        TurbineFight fight = Landing();
        ArcMineItem mine = Farthest(fight);
        Vector3D at = mine.Location;
        fight.Player(Target, at with { X = at.X + distance });
        fight.Put(Target, at with { X = at.X + distance }, new Vector3D(0, speed, 0));
        double start = fight.Now;
        fight.Until(() => mine.EndedAt is not null, 5, required: blows);
        Assert.Equal(blows, mine.EndedAt is not null);
        if (!blows)
        {
            Assert.DoesNotContain(fight.Blasts, blast => Near(blast.Origin, at));
            return;
        }

        // It fills up in less than a second and blows up one second later.
        Assert.InRange(fight.Now - start, 1, 2);
        ArcBlastLanding hit = fight.Blasts.First(blast => Near(blast.Origin, at));
        Assert.Equal(Target, hit.Player.Target);
        Assert.InRange(hit.Player.Share, 0.1, 1);
    }

    [Fact]
    public void A_mine_forgets_who_stops_in_time()
    {
        TurbineFight fight = Landing();
        ArcMineItem mine = Farthest(fight);
        Vector3D feet = mine.Location with { X = mine.Location.X + 800 };
        fight.Player(Target, feet);
        fight.Put(Target, feet, new Vector3D(0, 420, 0));
        fight.Until(() => mine.State == ArcMineState.High, 10);
        fight.Put(Target, feet);
        fight.Run(8);
        Assert.Null(mine.EndedAt);
        Assert.Equal(ArcMineState.Inactive, mine.State);
    }

    [Fact]
    public void A_mine_can_be_shot_and_the_rest_go_off_some_time_after_it_left()
    {
        TurbineFight fight = Landing();
        ArcMineItem shot = fight.Mines.First();
        Assert.Same(shot, fight.Arcs.MineOf(shot.Guid));
        fight.Arcs.MineOf(shot.Guid)!.Hit(6);
        fight.Run(0.5);
        Assert.Null(shot.EndedAt);
        fight.Arcs.MineOf(shot.Guid)!.Hit(6);
        fight.Run(0.1);
        Assert.NotNull(shot.EndedAt);
        Assert.Null(fight.Arcs.MineOf(shot.Guid));
        Assert.Equal(29, fight.Mines.Count());

        fight.Until(() => fight.Landing == ArcLandingState.TakingOff, 210);
        double left = fight.Now;
        fight.Run(19);
        Assert.Equal(29, fight.Mines.Count());
        fight.Until(() => !fight.Mines.Any(), 25);
        Assert.InRange(fight.Now - left, 30, 41);
    }

    [Fact]
    public void Its_mines_go_off_after_it_was_destroyed()
    {
        TurbineFight fight = Landing();
        Assert.True(fight.Arcs.Kill(fight.Turbine));
        fight.Run(19);
        Assert.Equal(30, fight.Mines.Count());
        fight.Run(22);
        Assert.Empty(fight.Mines);
    }

    [Fact]
    public void It_throws_a_pod_whose_seekers_leave_lightning_that_strikes_who_stands_still()
    {
        TurbineFight fight = new();
        ArcTrailStrike strike = Hazards.Strike!;
        Vector3D feet = TurbineFight.Start with { X = TurbineFight.Start.X + 6000, Z = Floor };
        fight.Player(Target, feet, fights: true);
        fight.Until(() => fight.Arcs.Hazards.OfType<ArcPodItem>().Any(), 15);
        double thrown = fight.Now;
        ArcPodItem pod = fight.Arcs.Hazards.OfType<ArcPodItem>().First();
        Assert.Equal(1, fight.Starts(TurbineArc.StrikeCapabilityId));

        fight.Until(() => pod.EndedAt is not null, 3);
        Assert.Equal(strike.BurstSeconds, fight.Now - thrown, 0.1);
        ArcSeekerItem[] seekers = [.. fight.Arcs.Hazards.OfType<ArcSeekerItem>()];
        Assert.Equal(strike.Seekers, seekers.Length);

        // They never turn on the spot: each goes on nearly the way it went, and the trails end around the target.
        Dictionary<ArcSeekerItem, Vector3D> ways = seekers.ToDictionary(seeker => seeker, seeker => seeker.Velocity);
        double sharpest = 0;
        fight.Until(() =>
        {
            foreach (ArcSeekerItem seeker in seekers.Where(seeker => seeker.Flies))
            {
                sharpest = Math.Max(sharpest, Angle(ways[seeker], seeker.Velocity));
                ways[seeker] = seeker.Velocity;
            }

            return Array.TrueForAll(seekers, seeker => seeker.IgnitedAt is not null);
        }, 3);
        double lit = fight.Now;
        Assert.Equal(strike.BurstSeconds + strike.Seeker.IgnitionSeconds, lit - thrown, 0.15);
        double[] ends = [.. seekers.Select(seeker => ArcRoutes.Distance(seeker.Trail[^1], feet))];
        output.WriteLine($"sharpest turn {sharpest:0.0} degrees a frame; trails end {string.Join(", ", ends.Select(end => $"{end:0}"))} cm away after {string.Join(", ", seekers.Select(seeker => seeker.Trail.Count))} points");
        Assert.All(seekers, seeker => Assert.InRange(seeker.Trail.Count, 5, strike.Seeker.MaxPoints + 1));

        fight.Until(() => Array.TrueForAll(seekers, seeker => seeker.EndedAt is not null), 2);
        output.WriteLine($"{fight.Blasts.Count} strikes: {string.Join(", ", fight.Blasts.Select(blast => $"{blast.Player.Share:0.00}"))}");
        Assert.InRange(ends.Min(), 0, 500);
        Assert.NotEmpty(fight.Blasts);
        Assert.InRange(fight.Blasts.Count, 1, strike.Seekers);
        Assert.All(fight.Blasts, blast => Assert.Equal(Target, blast.Player.Target));
        Assert.All(fight.Blasts, blast => Assert.NotEmpty(blast.Stun));
    }

    [Fact]
    public void It_throws_no_pod_at_who_is_right_below_it()
    {
        TurbineFight fight = new(build => build, height: 1000);
        fight.Player(Target, TurbineFight.Start with { X = TurbineFight.Start.X + 600, Z = Floor }, fights: true);
        fight.Until(() =>
        {
            Vector3D at = fight.Pose.Location;
            fight.Put(Target, new Vector3D(at.X + 600, at.Y, at.Z - 900));
            return false;
        }, 10, required: false);
        Assert.Equal(0, fight.Starts(TurbineArc.StrikeCapabilityId));
    }

    [Fact]
    public void Standing_it_pushes_away_who_is_near_again_and_again()
    {
        TurbineFight fight = Landing();
        Vector3D at = fight.Pose.Location;
        fight.Player(Target, at with { X = at.X + 1500, Z = Floor });
        fight.Player(TurbineFight.Other, at with { X = at.X + 2500, Z = Floor });
        double start = fight.Now;
        fight.Until(() => fight.Throws.Count > 0, 15);

        // A second after it landed it starts its warning of ten seconds, and it is ready for one more.
        Assert.Equal(12, fight.Now - start, 0.2);
        ArcThrowLanding push = Assert.Single(fight.Throws);
        Assert.Equal(Target, push.Target);
        Assert.True(push.Push.Direction.X > 0);

        // It rests ten seconds after that and starts over.
        fight.Until(() => fight.Throws.Count > 1, 23);
        Assert.Empty(fight.Burns);
    }

    [Fact]
    public void Its_hull_burns_who_stands_on_it_and_it_leaves_in_a_hurry()
    {
        TurbineFight fight = Landing();
        Vector3D top = fight.Pose.Location with { Z = fight.Pose.Location.Z + 450 };
        fight.Player(Target, top);
        fight.Put(Target, top, onMovingObject: true);
        double start = fight.Now;
        fight.Until(() => fight.Burns.Count > 0, 5);
        Assert.Equal(3, fight.Now - start, 0.2);
        fight.Until(() => fight.Landing == ArcLandingState.TakingOff, 15);
        Assert.Equal(1, fight.Starts(TurbineArc.EmergencyTakeoffCapabilityId));
        Assert.Equal(0, fight.Starts(TurbineArc.TakeoffCapabilityId));
    }

    [Fact]
    public void It_tells_other_arcs_from_far_away_whom_it_knows_of()
    {
        TurbineFight fight = new();
        WorldArc wasp = fight.Arcs.Spawn(Arcs.Wasp, TurbineFight.Start with { X = TurbineFight.Start.X - 20000, Z = Floor + 1000 }, default)!;
        fight.Player(Target, TurbineFight.Start with { X = TurbineFight.Start.X + 5000, Z = Floor }, fights: true);
        fight.Run(6);
        Assert.InRange(fight.Starts(TurbineArc.AlertCapabilityId), 1, 3);
        Assert.Contains(fight.Arcs.AlertnessEvents, entry => entry.Arc == wasp.Index && entry.Change.To == ArcAiState.Alert);
    }

    [Fact]
    public void Without_its_head_it_throws_nothing()
    {
        TurbineFight fight = new();
        Assert.NotNull(fight.Arcs.Break(fight.Turbine, fight.Arcs.Health(fight.Turbine)!.Model.Parts[TurbineArc.HeadPartId].Bone));
        fight.Player(Target, TurbineFight.Start with { X = TurbineFight.Start.X + 6000, Z = Floor }, fights: true);
        fight.Run(10);
        Assert.Equal(0, fight.Starts(TurbineArc.StrikeCapabilityId));
    }

    // A Turbine that has just come down.
    private static TurbineFight Landing()
    {
        TurbineFight fight = new();
        fight.Until(() => fight.Landing == ArcLandingState.Landed, 150);
        return fight;
    }

    private static ArcMineItem Farthest(TurbineFight fight) => fight.Mines.MaxBy(mine => ArcRoutes.Distance(mine.Location, fight.Pose.Location))!;

    private static bool Near(Vector3D place, Vector3D other) => ArcRoutes.Distance(place, other) < 20;

    private static double Angle(Vector3D from, Vector3D to)
    {
        double lengths = ArcRoutes.Distance(from, default) * ArcRoutes.Distance(to, default);
        return lengths <= 0 ? 0 : double.RadiansToDegrees(Math.Acos(Math.Clamp(((from.X * to.X) + (from.Y * to.Y) + (from.Z * to.Z)) / lengths, -1, 1)));
    }
}
