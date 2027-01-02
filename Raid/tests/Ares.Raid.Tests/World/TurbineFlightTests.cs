using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.Tests.World;

/// <summary>How a Turbine moves: it drifts high up, slowly and heavily, lands on its legs, stands, and takes off again.</summary>
public sealed class TurbineFlightTests(ITestOutputHelper output)
{
    private const double Step = TurbineFight.Step;

    private sealed record Sample(double Time, ArcLandingState Landing, Vector3D At, Vector3D Velocity, double Lean, double Yaw);

    private sealed record Motion(double Along, double Climb, double Acceleration, double Lean, double LeanRate, double YawRate, double Jump);

    [Fact]
    public void It_drifts_high_above_the_ground_and_sways_heavily()
    {
        List<Sample> flown = Watch(new TurbineFight(), 19);
        Motion most = Most(flown);
        output.WriteLine($"{most}");

        // 2.5 m/s, no harder than its thruster pushes, and it never jumps anywhere.
        Assert.InRange(most.Along, 200, 251);
        Assert.InRange(most.Acceleration, 50, 401);
        Assert.InRange(most.Jump, 0, 5);

        // It leans into its way, by a few degrees and softly, and never stands stiffly.
        Assert.InRange(most.Lean, 3, 20);
        Assert.InRange(most.LeanRate, 1, 40);
        Assert.InRange(flown.Select(each => each.Lean).Distinct().Count(), flown.Count / 2, flown.Count);
        Assert.InRange(most.YawRate, 5, 18);
        Assert.All(flown, each => Assert.InRange(each.At.Z - TurbineFight.Floor, 1900, 3100));
    }

    [Fact]
    public void Left_alone_it_lands_stands_for_three_minutes_and_takes_off_again()
    {
        TurbineFight fight = new();
        List<Sample> flown = Watch(fight, 290);
        (double Start, ArcLandingState State)[] stages = Stages(flown);
        output.WriteLine(string.Join(" | ", stages.Select(stage => $"{stage.Start:0.0} {stage.State}")));
        foreach (ArcLandingState state in stages.Select(stage => stage.State).Distinct())
        {
            output.WriteLine($"{state}: {Most([.. flown.Where(each => each.Landing == state)])}");
        }

        Assert.Equal(
            [ArcLandingState.InAir, ArcLandingState.Descending, ArcLandingState.NearlyLanded, ArcLandingState.Landed, ArcLandingState.TakingOff, ArcLandingState.InAir],
            stages.Take(6).Select(stage => stage.State));
        Assert.InRange(stages[1].Start, 20, 120);
        Assert.Equal(2, stages[3].Start - stages[2].Start, 0.1);

        // The warning of its take-off comes on top of the three minutes.
        Assert.InRange(stages[4].Start - stages[3].Start, 180, 205);
        Sample[] standing = [.. flown.Where(each => each.Landing == ArcLandingState.Landed)];
        Assert.All(standing, each => Assert.Equal(TurbineFight.Floor + 500, each.At.Z, 1.0));
        Assert.Single(standing.Select(each => each.At).Distinct());

        // It comes down and goes up without a jolt: nothing of it moves further in a step than its speed takes it.
        Motion all = Most(flown);
        Assert.InRange(all.Jump, 0, 15);
        Assert.InRange(all.LeanRate, 0, 60);
        Sample[] sinking = [.. flown.Where(each => each.Landing == ArcLandingState.Descending)];
        Assert.InRange(sinking.Min(each => each.Velocity.Z), -900, -200);
        Sample up = flown.First(each => each.Time >= stages[5].Start);
        Assert.InRange(up.At.Z - TurbineFight.Floor, 2700, 3600);
    }

    [Fact]
    public void It_comes_into_the_raid_far_above_and_sinks_to_where_it_drifts()
    {
        TurbineFight fight = new(height: 8000);
        List<Sample> flown = Watch(fight, 60);
        Assert.InRange(Most([.. flown.Where(each => each.Landing == ArcLandingState.InAir)]).Climb, 200, 301);
        Assert.InRange(fight.Pose.Location.Z - TurbineFight.Floor, 0, 3100);
    }

    [Fact]
    public void In_a_fight_it_stays_in_the_air_and_floats_toward_its_target()
    {
        TurbineFight fight = new();
        Vector3D far = TurbineFight.Start with { X = TurbineFight.Start.X + 12000, Z = TurbineFight.Floor };
        fight.Player(TurbineFight.Target, far, fights: true);
        double before = Level(fight.Pose.Location, far);
        List<Sample> flown = Watch(fight, 60);
        Assert.All(flown, each => Assert.Equal(ArcLandingState.InAir, each.Landing));
        Assert.InRange(before - Level(fight.Pose.Location, far), 2000, 14000);
    }

    [Fact]
    public void Hurt_in_a_fight_it_goes_faster_and_away_from_who_hurt_it()
    {
        TurbineFight fight = new();
        Vector3D near = TurbineFight.Start with { X = TurbineFight.Start.X + 4000, Z = TurbineFight.Floor };
        fight.Player(TurbineFight.Target, near, fights: true);
        fight.Run(2);
        double before = Level(fight.Pose.Location, near);
        List<Sample> flown = [];
        for (int shot = 0; shot < 30; shot++)
        {
            fight.Shoot(11);
            flown.AddRange(Watch(fight, 1));
        }

        Motion most = Most(flown);
        output.WriteLine($"{most}; {before:0} to {Level(fight.Pose.Location, near):0}");
        Assert.InRange(most.Along, 400, 451);
        Assert.InRange(most.Acceleration, 50, 401);
        Assert.True(Level(fight.Pose.Location, near) > before + 1500);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Attacked_on_the_ground_it_takes_off_early(bool touched)
    {
        TurbineFight fight = new();
        fight.Until(() => fight.Landing == ArcLandingState.Landed, 150);
        fight.Run(3);
        double start = fight.Now;
        if (touched)
        {
            Vector3D top = fight.Pose.Location;
            fight.Player(TurbineFight.Target, top with { Z = top.Z + 450 });
            fight.Put(TurbineFight.Target, top with { Z = top.Z + 450 }, onMovingObject: true);
        }
        else
        {
            fight.Hurt(0, 1000);
        }

        fight.Until(() => fight.Landing == ArcLandingState.TakingOff, 20);

        // After its three seconds of warning.
        Assert.InRange(fight.Now - start, 2.9, 14);
    }

    [Fact]
    public void Destroyed_it_falls_out_of_the_sky_and_comes_to_rest()
    {
        TurbineFight fight = new();
        fight.Run(5);
        Assert.True(fight.Arcs.Kill(fight.Turbine));
        List<Sample> fallen = Watch(fight, 20);
        output.WriteLine($"{Most(fallen)}; rests {fight.Pose.Location.Z - TurbineFight.Floor:0} cm up");
        Assert.True(fight.Arcs.IsWreck(fight.Turbine));
        Assert.True(fight.Arcs.WreckAtRest(fight.Turbine));
        Assert.InRange(fight.Pose.Location.Z - TurbineFight.Floor, -50, 700);
    }

    private static List<Sample> Watch(TurbineFight fight, double seconds)
    {
        List<Sample> flown = [];
        fight.Until(() =>
        {
            ArcPose pose = fight.Pose;
            double lean = double.RadiansToDegrees(Math.Acos(Math.Clamp(Math.Cos(pose.Pitch) * Math.Cos(pose.Roll), -1, 1)));
            flown.Add(new Sample(fight.Now, fight.Landing, pose.Location, pose.Velocity, lean, double.RadiansToDegrees(pose.Yaw)));
            return false;
        }, seconds, required: false);
        return flown;
    }

    private static (double Start, ArcLandingState State)[] Stages(List<Sample> flown) =>
        [.. flown.Where((each, index) => index == 0 || flown[index - 1].Landing != each.Landing).Select(each => (each.Time, each.Landing))];

    // The most of everything between two samples that follow each other.
    private static Motion Most(List<Sample> flown)
    {
        Motion most = new(0, 0, 0, 0, 0, 0, 0);
        foreach ((Sample last, Sample next) in flown.Zip(flown.Skip(1)))
        {
            if (next.Time - last.Time > 1.5 * Step)
            {
                continue;
            }

            Double3 velocity = Double3.From(next.Velocity);
            Double3 change = velocity - Double3.From(last.Velocity);
            Double3 moved = Double3.From(next.At) - Double3.From(last.At) - (velocity * Step);
            most = new Motion(
                Math.Max(most.Along, double.Hypot(next.Velocity.X, next.Velocity.Y)),
                Math.Max(most.Climb, Math.Abs(next.Velocity.Z)),
                Math.Max(most.Acceleration, change.Length() / Step),
                Math.Max(most.Lean, next.Lean),
                Math.Max(most.LeanRate, Math.Abs(next.Lean - last.Lean) / Step),
                Math.Max(most.YawRate, Math.Abs(Math.IEEERemainder(next.Yaw - last.Yaw, 360)) / Step),
                Math.Max(most.Jump, moved.Length()));
        }

        return most;
    }

    private static double Level(Vector3D from, Vector3D to) => double.Hypot(from.X - to.X, from.Y - to.Y);
}
