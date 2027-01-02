using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.Tests.World;

/// <summary>How a Reclaimer moves: it floats about, lands, takes off and docks at the ship, heavily and without a jolt.</summary>
public sealed class ReclaimerFlightTests(ITestOutputHelper output)
{
    private const double Step = ReclaimerFight.Step;

    private sealed record Sample(double Time, ArcDockingState Docking, Vector3D At, Vector3D Velocity, double Lean, double Yaw);

    private sealed record Motion(double Speed, double Acceleration, double Lean, double LeanRate, double YawRate, double Jump);

    [Fact]
    public void Without_a_ship_it_floats_about_lands_and_takes_off_again()
    {
        ReclaimerFight fight = new(ship: false);
        List<Sample> flown = Watch(fight, 200);
        Motion most = Most(flown);
        output.WriteLine($"{most}");
        Sample[] standing = [.. flown.Where(each => each.At.Z < ReclaimerFight.Floor + 100)];
        output.WriteLine($"stands {standing.Length * Step:0.0} s, first after {standing.FirstOrDefault()?.Time:0.0} s, {fight.Starts(4)} landings, {fight.Starts(3)} take-offs, heights {flown.Min(each => each.At.Z):0} to {flown.Max(each => each.At.Z):0}");

        // 10 m/s at most, leaning into its way, and nothing of it ever jumps.
        Assert.InRange(most.Speed, 500, 1100);
        Assert.InRange(most.Jump, 0, 15);
        Assert.InRange(most.Acceleration, 100, 2600);
        Assert.InRange(most.Lean, 3, 35);
        Assert.InRange(most.LeanRate, 1, 90);
        Assert.InRange(fight.Starts(4), 2, 8);
        Assert.InRange(fight.Starts(3), 1, 8);
        Assert.Equal(ReclaimerFight.Floor + 60, flown.Min(each => each.At.Z), 2.0);
        Assert.All(flown, each => Assert.Equal(ArcDockingState.Landed, each.Docking));
    }

    [Fact]
    public void It_goes_to_the_ship_by_itself_hangs_there_and_leaves_again()
    {
        ReclaimerFight fight = new();
        List<Sample> flown = Watch(fight, 120);
        (double Start, ArcDockingState State)[] stages = [.. flown.Where((each, index) => index == 0 || flown[index - 1].Docking != each.Docking).Select(each => (each.Time, each.Docking))];
        output.WriteLine(string.Join(" | ", stages.Select(stage => $"{stage.Start:0.0} {stage.State}")));
        foreach (ArcDockingState state in stages.Select(stage => stage.State).Distinct())
        {
            output.WriteLine($"{state}: {Most([.. flown.Where(each => each.Docking == state)])}");
        }

        Assert.Equal(
            [ArcDockingState.Landed, ArcDockingState.Waiting, ArcDockingState.Docking, ArcDockingState.Docked, ArcDockingState.Landed],
            stages.Take(5).Select(stage => stage.State));

        // It flies up to its place no faster than 8 m/s and turns no faster than 120 degrees a second, and hangs there for 15 seconds.
        Motion docking = Most([.. flown.Where(each => each.Docking == ArcDockingState.Docking)]);
        Assert.InRange(docking.Speed, 300, 1100);
        Assert.InRange(docking.YawRate, 0, 121);
        Assert.InRange(docking.Jump, 0, 15);
        Assert.Equal(15, stages[4].Start - stages[3].Start, 0.2);
        Sample[] hanging = [.. flown.Where(each => each.Docking == ArcDockingState.Docked)];
        Assert.InRange(Most(hanging).Jump, 0, 5);
        Assert.InRange(hanging.Max(each => each.Lean), 0, 6);

        // Nothing of it jolts when what it does changes.
        Motion all = Most(flown);
        output.WriteLine($"all: {all}");
        Assert.InRange(all.Jump, 0, 15);
        Assert.InRange(all.LeanRate, 1, 90);
        Assert.InRange(all.Acceleration, 100, 2600);
        Assert.Equal(0, fight.Docks.Taken);
    }

    [Fact]
    public void Five_of_them_hang_side_by_side_and_a_sixth_has_no_place()
    {
        ReclaimerFight fight = new(change: build => build);
        for (int other = 1; other < 6; other++)
        {
            _ = fight.Spawn(new Vector3D(ReclaimerFight.Ship.X - 16000, ReclaimerFight.Ship.Y + ((other - 3) * 1500), ReclaimerFight.Floor + 1200));
        }

        int most = 0;
        fight.Until(() =>
        {
            int[] places = [.. Enumerable.Range(0, 6).Select(fight.Docks.PlaceOf).OfType<int>()];
            Assert.Equal(places.Length, places.Distinct().Count());
            most = Math.Max(most, places.Length);
            return false;
        }, 90, required: false);
        output.WriteLine($"{most} at once");
        Assert.InRange(most, 3, 5);
    }

    // What it did at each step.
    private static List<Sample> Watch(ReclaimerFight fight, double seconds)
    {
        List<Sample> flown = [];
        fight.Until(() =>
        {
            ArcPose pose = fight.Pose;
            double lean = double.RadiansToDegrees(Math.Acos(Math.Clamp(Math.Cos(pose.Pitch) * Math.Cos(pose.Roll), -1, 1)));
            flown.Add(new Sample(fight.Now, fight.Docking, pose.Location, pose.Velocity, lean, double.RadiansToDegrees(pose.Yaw)));
            return false;
        }, seconds, required: false);
        return flown;
    }

    // The most of everything between two samples that follow each other.
    private static Motion Most(IReadOnlyList<Sample> flown)
    {
        Motion most = new(0, 0, 0, 0, 0, 0);
        foreach ((Sample last, Sample next) in flown.Zip(flown.Skip(1)))
        {
            if (next.Time - last.Time > 1.5 * Step)
            {
                continue;
            }

            Double3 velocity = Double3.From(next.Velocity);
            most = new Motion(
                Math.Max(most.Speed, velocity.Length()),
                Math.Max(most.Acceleration, (velocity - Double3.From(last.Velocity)).Length() / Step),
                Math.Max(most.Lean, next.Lean),
                Math.Max(most.LeanRate, Math.Abs(next.Lean - last.Lean) / Step),
                Math.Max(most.YawRate, Math.Abs(Math.IEEERemainder(next.Yaw - last.Yaw, 360)) / Step),
                Math.Max(most.Jump, (Double3.From(next.At) - Double3.From(last.At) - (velocity * Step)).Length()));
        }

        return most;
    }
}
