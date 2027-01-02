using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;

namespace Ares.WalkTraining.Places;

/// <summary>
/// The made-up places every walk is measured at. They never change by themselves: a change makes every number measured
/// before it useless for comparing.
/// </summary>
public static class WalkPlaces
{
    // How far apart the corners of a curve are, in centimetres, and how wide and thick the ground is.
    private const double Corner = 50;
    private const double HalfWidth = 2000;
    private const double HalfThick = 200;

    // A push that shows: a Leaper goes about a metre aside from it, in centimetres per second.
    private const double HardPush = 450;

    // The rubble: the same stones every time.
    private const int Stones = 900;
    private const int StoneSeed = 7;
    private const double MostStone = 30;

    // The steps, up and down again: so high and so long, this many each way, and level ground so long in between, in centimetres.
    private const double StepHeight = 25;
    private const double StepLength = 150;
    private const int Steps = 5;
    private const double Landing = 600;

    /// <summary>All of them.</summary>
    public static IReadOnlyList<WalkPlace> All { get; } =
    [
        new("flat", Straight(0), 45),
        new("curve left", Curve(-1000), 30),
        new("curve right", Curve(1000), 30),
        Slope("up 10", 10, 0),
        Slope("up 20", 20, 0),
        Slope("down 10", -10, 0),
        Slope("down 20", -20, 0),
        Slope("across 10", 0, 10),
        Slope("across 20", 0, 20),
        Stairs(),
        Rubble(),
        new("push", Straight(0), 40) { Pushes = [new WalkPush(8, HardPush), new WalkPush(14, -HardPush), new WalkPush(20, HardPush), new WalkPush(26, -HardPush)] },
        new("ten minutes", Winding(), 600),
    ];

    /// <summary>Finds one by its name.</summary>
    /// <param name="name">The name, or a kind of ground and a level, such as <c>boulders 3</c> (<see cref="WalkGrounds"/>).</param>
    /// <returns>The place.</returns>
    /// <exception cref="ArgumentException">There is none of that name.</exception>
    public static WalkPlace Find(string name) =>
        All.FirstOrDefault(place => place.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? WalkGrounds.Find(name) ?? throw new ArgumentException($"There is no place '{name}'", nameof(name));

    private static Vector3D[] Straight(double rise) => [default, new(100000, 0, 100000 * rise)];

    // Around a circle, again and again; to the right for a positive radius.
    private static Vector3D[] Curve(double radius)
    {
        double turn = Corner / radius;
        return [.. Enumerable.Range(0, 1000).Select(corner => new Vector3D(radius * Math.Sin(corner * turn), radius * (1 - Math.Cos(corner * turn)), 0))];
    }

    // Long bends to both sides.
    private static Vector3D[] Winding() => [.. Enumerable.Range(0, 5000).Select(corner => new Vector3D(corner * Corner, 1500 * Math.Sin(corner * Corner / 2500), 0))];

    // One plane, tilted along the way or across it.
    private static WalkPlace Slope(string name, double up, double across)
    {
        Quaternion turn = ArcHoverMath.FromRotator(new Rotator(up, 0, across));
        return new WalkPlace(name, Straight(Math.Tan(up * Math.PI / 180)), 30) { Blocks = [WalkBlock.Below(default, turn, new Vector3D(20000, HalfWidth, HalfThick))] };
    }

    // Up and down the same steps, over and over.
    private static WalkPlace Stairs()
    {
        List<WalkBlock> blocks = [Floor()];
        const double Whole = (((2 * Steps) - 1) * StepLength) + Landing;
        for (double start = 800; start < 14000; start += Whole)
        {
            for (int step = 0; step < Steps; step++)
            {
                // Each step lies on the one below, and is as much shorter at both ends as that one is long.
                double half = ((((2 * (Steps - step)) - 1) * StepLength) / 2) + (step == Steps - 1 ? 100 : 0);
                double middle = start + (((2 * Steps) - 1) * StepLength / 2);
                blocks.Add(WalkBlock.Below(new Vector3D(middle, 0, (step + 1) * StepHeight), Quaternion.Identity, new Vector3D(half, 800, StepHeight / 2)));
            }
        }

        return new WalkPlace("steps", Straight(0), 40) { Blocks = blocks };
    }

    // Level ground full of flat stones that lie as they fell.
    private static WalkPlace Rubble()
    {
        Random random = new(StoneSeed);
        List<WalkBlock> blocks = [Floor()];
        for (int stone = 0; stone < Stones; stone++)
        {
            double height = MostStone * Math.Pow(random.NextDouble(), 2);
            Vector3D at = new(500 + (random.NextDouble() * 14000), (random.NextDouble() * 1400) - 700, height);
            Quaternion turn = ArcHoverMath.FromRotator(new Rotator(Aslant(), random.NextDouble() * 360, Aslant()));
            blocks.Add(WalkBlock.Below(at, turn, new Vector3D(20 + (random.NextDouble() * 60), 20 + (random.NextDouble() * 60), 30)));
        }

        return new WalkPlace("rubble", Straight(0), 40) { Blocks = blocks };

        double Aslant() => (random.NextDouble() * 24) - 12;
    }

    private static WalkBlock Floor() => WalkBlock.Below(default, Quaternion.Identity, new Vector3D(20000, HalfWidth, HalfThick));
}
