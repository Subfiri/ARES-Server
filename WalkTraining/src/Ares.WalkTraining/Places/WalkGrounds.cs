using System.Globalization;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;

namespace Ares.WalkTraining.Places;

/// <summary>
/// Makes ground to walk over: kinds of ground, each from tame to harder than any ARC can cross. About the middle level is as
/// hard as the worst hundredth of the ground the game sends the Leaper over (<see cref="Survey"/>).
/// </summary>
public static class WalkGrounds
{
    /// <summary>How many levels each kind has.</summary>
    public const int Levels = 10;

    // The seeds of the grounds that walks are measured at start here; those ARCs learn on are far from them (WalkGroundPool).
    private const int FirstMeasured = 101;

    // How long the ground goes on before the way starts and after it ends, how wide it is to each side, and how thick, in centimetres.
    private const double Margin = 1200;
    private const double HalfWidth = 1000;
    private const double HalfThick = 200;

    // How long the ways are, and level ground at both ends of those that start and end on some, in centimetres.
    private const double Length = 3000;
    private const double Landing = 500;

    // It has as long as it takes at this speed, in centimetres per second, and a little to get going.
    private const double LeastSpeed = 100;
    private const double StartSeconds = 6;

    // The corners of a way over open ground: so many, and this far apart at least and at most, in centimetres.
    private const int Corners = 40;
    private const double ShortestPiece = 200;
    private const double LongestPiece = 800;

    private static readonly (string Name, Func<double, Random, (List<WalkBlock> Blocks, Vector3D[] Way)> Make)[] s_kinds =
    [
        ("slope up", static (hard, random) => Slope(random, Between(hard, 8, 45), 0, Between(hard, 5, 45))),
        ("slope down", static (hard, random) => Slope(random, -Between(hard, 8, 45), 0, Between(hard, 5, 45))),
        ("slope across", static (hard, random) => Slope(random, 0, (random.Next(2) == 0 ? 1 : -1) * Between(hard, 8, 45), Between(hard, 5, 45))),
        ("slope turns", static (hard, random) => TurnOnSlope(random, Between(hard, 8, 42), Between(hard, 3, 25))),
        ("ledges", Ledges),
        ("boulders", Boulders),
        ("ditches", Ditches),
        ("blocks", SteppingBlocks),
        ("slabs", Slabs),
        ("rubble", Rubble),
        (Pushed, static (hard, random) => Rubble(hard / 2, random)),
    ];

    // The kind with pushes: one every so many seconds, from either side, and so hard, in centimetres per second.
    private const string Pushed = "pushed";
    private const double PushSeconds = 4;
    private const double LeastPush = 150;
    private const double MostPush = 900;

    /// <summary>The kinds.</summary>
    public static IReadOnlyList<string> Kinds { get; } = [.. s_kinds.Select(static kind => kind.Name)];

    /// <summary>Makes ground.</summary>
    /// <param name="kind">Its kind.</param>
    /// <param name="level">How hard it is, from 0 on.</param>
    /// <param name="seed">Seed of everything random about it.</param>
    /// <returns>The place, whose way has an end.</returns>
    /// <exception cref="ArgumentException">There is no such kind.</exception>
    public static WalkPlace Make(string kind, int level, int seed)
    {
        int index = Array.FindIndex(s_kinds, known => known.Name == kind);
        if (index < 0)
        {
            throw new ArgumentException($"There is no ground '{kind}'", nameof(kind));
        }

        double hard = level / (Levels - 1.0);
        Random random = new((seed * s_kinds.Length) + index);
        (List<WalkBlock> blocks, Vector3D[] way) = s_kinds[index].Make(hard, random);
        double length = way.Zip(way.Skip(1), static (from, to) => (Double3.From(to) - Double3.From(from)).Length()).Sum();
        double seconds = StartSeconds + (length / LeastSpeed);
        WalkPush[] pushes = kind != Pushed ? [] :
            [.. Enumerable.Range(1, (int)(seconds / PushSeconds)).Select(push => new WalkPush(push * PushSeconds, (random.Next(2) == 0 ? 1 : -1) * Between(hard, LeastPush, MostPush)))];
        return new WalkPlace($"{kind} {level}", way, seconds) { Blocks = blocks, Pushes = pushes, Ends = true };
    }

    /// <summary>Makes one of the grounds that walks are measured at: the same ones every time, and none that ARCs learn on.</summary>
    /// <param name="kind">Its kind.</param>
    /// <param name="level">Its level.</param>
    /// <param name="ground">Which of those of the level.</param>
    /// <returns>The place, with its ground built.</returns>
    public static WalkPlace Measured(string kind, int level, int ground = 0)
    {
        WalkPlace place = Make(kind, level, FirstMeasured + (level * 100) + ground);
        return place with { World = place.Ground() };
    }

    /// <summary>Finds the first of the measured grounds of a kind and level.</summary>
    /// <param name="name">The kind and the level, such as <c>boulders 3</c>.</param>
    /// <returns>The place, or null when there is no such one.</returns>
    internal static WalkPlace? Find(string name)
    {
        int end = name.LastIndexOf(' ');
        return end > 0 && Kinds.Contains(name[..end]) && int.TryParse(name[(end + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out int level) && level < Levels
            ? Measured(name[..end], level)
            : null;
    }

    /// <summary>Makes a way over level ground without an end.</summary>
    /// <param name="bends">How sharply it turns at each corner at most, in degrees.</param>
    /// <param name="random">Where it turns.</param>
    /// <returns>The place.</returns>
    internal static WalkPlace Open(double bends, Random random)
    {
        Vector3D[] way = new Vector3D[Corners];
        double yaw = random.NextDouble() * 2 * Math.PI;
        for (int corner = 1; corner < way.Length; corner++)
        {
            double length = Between(random.NextDouble(), ShortestPiece, LongestPiece);
            way[corner] = new Vector3D(way[corner - 1].X + (length * Math.Cos(yaw)), way[corner - 1].Y + (length * Math.Sin(yaw)), 0);
            yaw += Around(random, bends) * Math.PI / 180;
        }

        return new WalkPlace("open", way, 0);
    }

    // A tilted plane with stones in it that stick out up to so high.
    private static (List<WalkBlock> Blocks, Vector3D[] Way) Slope(Random random, double up, double across, double bump)
    {
        Quaternion turn = ArcHoverMath.FromRotator(new Rotator(up, 0, across));
        List<WalkBlock> blocks = Bumpy(random, turn, bump, Length, HalfWidth);
        return (blocks, [default, new Vector3D(Length, 0, Length * Math.Tan(up * Math.PI / 180))]);
    }

    // The same, with a way that goes up, turns on the slope and leads back down beside it.
    private static (List<WalkBlock> Blocks, Vector3D[] Way) TurnOnSlope(Random random, double steep, double bump)
    {
        const double Leg = 1000;
        const double Beside = 500;
        Quaternion turn = ArcHoverMath.FromRotator(new Rotator(steep, 0, 0));
        int side = random.Next(2) == 0 ? 1 : -1;
        Double3[] corners = [default, new(Leg, 0, 0), new(Leg, side * Beside, 0), new(0, side * Beside, 0), new(0, side * 2 * Beside, 0), new(Leg, side * 2 * Beside, 0)];
        return (Bumpy(random, turn, bump, Leg, HalfWidth * 2), [.. corners.Select(corner => ArcHoverMath.Rotate(turn, corner).ToVector3D())]);
    }

    // Platforms, one after the other, higher or lower than the one before by about the height of the level.
    private static (List<WalkBlock> Blocks, Vector3D[] Way) Ledges(double hard, Random random)
    {
        double height = Between(hard, 15, 400);
        List<WalkBlock> blocks = [];
        List<Vector3D> way = [default];
        (double at, double z) = (-Margin, 0);
        double end = Landing;
        while (true)
        {
            blocks.Add(WalkBlock.Below(new Vector3D((at + end) / 2, 0, z), Quaternion.Identity, new Vector3D((end - at) / 2, HalfWidth, HalfThick * 3)));
            way.Add(new Vector3D(Math.Min(end, Length) - 50, 0, z));
            if (end >= Length)
            {
                return (blocks, [.. way]);
            }

            // Up and down by turns, now and then twice the same way.
            z += height * Between(random.NextDouble(), 0.75, 1.1) * (z > 0 ^ random.Next(5) == 0 ? -1 : 1);
            way.Add(new Vector3D(end + 50, 0, z));
            at = end;
            end += Between(random.NextDouble(), 350, 700);
            end = end > Length - Landing ? Length + Margin : end;
        }
    }

    // Big stones close together, all over the way: there is no way around them.
    private static (List<WalkBlock> Blocks, Vector3D[] Way) Boulders(double hard, Random random)
    {
        double height = Between(hard, 20, 450);
        List<WalkBlock> blocks = [Floor()];
        for (double at = Landing; at < Length - Landing; at += Between(random.NextDouble(), 140, 260))
        {
            for (double aside = -HalfWidth * 0.6; aside < HalfWidth * 0.6; aside += Between(random.NextDouble(), 170, 320))
            {
                double high = height * Between(random.NextDouble(), 0.45, 1);
                Quaternion turn = ArcHoverMath.FromRotator(new Rotator(Around(random, 25), random.NextDouble() * 360, Around(random, 25)));
                Vector3D half = new(Between(random.NextDouble(), 60, 130), Between(random.NextDouble(), 60, 130), Math.Max(40, high * 0.7));
                blocks.Add(WalkBlock.Below(new Vector3D(at + Around(random, 60), aside + Around(random, 40), high), turn, half));
            }
        }

        return (blocks, Straight());
    }

    // Level ground with ditches across the way, whose walls stand upright.
    private static (List<WalkBlock> Blocks, Vector3D[] Way) Ditches(double hard, Random random)
    {
        (double wide, double deep) = (Between(hard, 40, 700), Between(hard, 25, 500));
        List<WalkBlock> blocks = [];
        double at = -Margin;
        double end = Landing;
        while (true)
        {
            blocks.Add(WalkBlock.Below(new Vector3D((at + end) / 2, 0, 0), Quaternion.Identity, new Vector3D((end - at) / 2, HalfWidth, HalfThick)));
            if (end >= Length)
            {
                return (blocks, Straight());
            }

            double gap = wide * Between(random.NextDouble(), 0.7, 1.1);
            blocks.Add(WalkBlock.Below(new Vector3D(end + (gap / 2), 0, -deep * Between(random.NextDouble(), 0.7, 1.1)), Quaternion.Identity, new Vector3D((gap / 2) + 10, HalfWidth, HalfThick)));
            at = end + gap;
            end = at + Between(random.NextDouble(), 350, 700);
            end = end > Length - Landing ? Length + Margin : end;
        }
    }

    // Blocks with flat tops over a pit: wide ones close together at first, then narrower ones, farther apart and of more different heights.
    private static (List<WalkBlock> Blocks, Vector3D[] Way) SteppingBlocks(double hard, Random random)
    {
        (double size, double gap, double apart, double pit) = (Between(hard, 260, 110), Between(hard, 15, 260), Between(hard, 8, 120), Between(hard, 60, 400));
        List<WalkBlock> blocks = [WalkBlock.Below(new Vector3D(Length / 2, 0, -pit), Quaternion.Identity, new Vector3D((Length / 2) + Margin, HalfWidth, HalfThick)), End(-Margin, Landing), End(Length - Landing, Length + Margin)];
        for (double at = Landing + gap + (size / 2); at < Length - Landing - (size / 2); at += size + gap)
        {
            for (double aside = -HalfWidth * 0.7; aside < HalfWidth * 0.7; aside += size + gap)
            {
                Vector3D top = new(at + Around(random, gap / 3), aside + Around(random, gap / 3), Around(random, apart));
                blocks.Add(WalkBlock.Below(top, ArcHoverMath.FromRotator(new Rotator(0, Around(random, 20), 0)), new Vector3D(size / 2, size / 2, HalfThick)));
            }
        }

        return (blocks, Straight());

        static WalkBlock End(double from, double to) => WalkBlock.Below(new Vector3D((from + to) / 2, 0, 0), Quaternion.Identity, new Vector3D((to - from) / 2, HalfWidth, HalfThick));
    }

    // A heap of slabs, as a building leaves that fell down: they lie on each other as they fell, higher to the middle of the way.
    private static (List<WalkBlock> Blocks, Vector3D[] Way) Slabs(double hard, Random random)
    {
        (double tilt, double heap) = (Between(hard, 6, 55), Between(hard, 20, 700));
        List<WalkBlock> blocks = [Floor()];
        for (double at = Landing; at < Length - Landing; at += Between(random.NextDouble(), 110, 190))
        {
            double under = heap * Math.Sin(Math.PI * (at - Landing) / (Length - (2 * Landing)));
            for (double aside = -HalfWidth * 0.6; aside < HalfWidth * 0.6; aside += Between(random.NextDouble(), 200, 340))
            {
                Quaternion turn = ArcHoverMath.FromRotator(new Rotator(Around(random, tilt), random.NextDouble() * 360, Around(random, tilt)));
                Vector3D half = new(Between(random.NextDouble(), 120, 240), Between(random.NextDouble(), 80, 160), Between(random.NextDouble(), 12, 25));
                blocks.Add(WalkBlock.Below(new Vector3D(at + Around(random, 50), aside + Around(random, 50), under + Between(random.NextDouble(), 10, 40)), turn, half));
            }

            // What lies under them, so that nothing falls through between two.
            blocks.Add(WalkBlock.Below(new Vector3D(at, 0, under - (heap * 0.1)), Quaternion.Identity, new Vector3D(100, HalfWidth * 0.7, HalfThick)));
        }

        return (blocks, [default, new Vector3D(Landing, 0, 0), new Vector3D(Length / 2, 0, heap), new Vector3D(Length - Landing, 0, 0), new Vector3D(Length, 0, 0)]);
    }

    // Level ground full of stones that lie as they fell.
    private static (List<WalkBlock> Blocks, Vector3D[] Way) Rubble(double hard, Random random)
    {
        double height = Between(hard, 15, 350);
        List<WalkBlock> blocks = [Floor()];
        for (int stone = 0; stone < 220; stone++)
        {
            double high = height * Math.Pow(random.NextDouble(), 1.5);
            Vector3D at = new(Landing + (random.NextDouble() * (Length - (1.5 * Landing))), Around(random, HalfWidth * 0.6), high);
            Quaternion turn = ArcHoverMath.FromRotator(new Rotator(Around(random, 20), random.NextDouble() * 360, Around(random, 20)));
            blocks.Add(WalkBlock.Below(at, turn, new Vector3D(Between(random.NextDouble(), 20, 90), Between(random.NextDouble(), 20, 90), Math.Max(30, high * 0.7))));
        }

        return (blocks, Straight());
    }

    // A tilted plane with flat stones in it, which stick out of it by up to so much.
    private static List<WalkBlock> Bumpy(Random random, Quaternion turn, double bump, double length, double halfWidth)
    {
        List<WalkBlock> blocks = [WalkBlock.Below(ArcHoverMath.Rotate(turn, new Double3(length, 0, 0)).ToVector3D(), turn, new Vector3D((length * 1.5) + Margin, halfWidth + Margin, HalfThick))];
        double area = (length * 1.5) * (halfWidth * 1.2);
        for (int stone = 0; stone < area / 20000; stone++)
        {
            Double3 at = new(random.NextDouble() * length * 1.5, Around(random, halfWidth * 0.6), bump * Math.Pow(random.NextDouble(), 1.5));
            Quaternion lies = ArcHoverMath.Multiply(turn, ArcHoverMath.FromRotator(new Rotator(Around(random, 12), random.NextDouble() * 360, Around(random, 12))));
            blocks.Add(WalkBlock.Below(ArcHoverMath.Rotate(turn, at).ToVector3D(), lies, new Vector3D(Between(random.NextDouble(), 25, 100), Between(random.NextDouble(), 25, 100), 30 + bump)));
        }

        return blocks;
    }

    private static Vector3D[] Straight() => [default, new(Length, 0, 0)];

    private static WalkBlock Floor() => WalkBlock.Below(new Vector3D(Length / 2, 0, 0), Quaternion.Identity, new Vector3D((Length / 2) + Margin, HalfWidth, HalfThick));

    private static double Between(double share, double from, double to) => from + ((to - from) * share);

    private static double Around(Random random, double most) => ((2 * random.NextDouble()) - 1) * most;
}
