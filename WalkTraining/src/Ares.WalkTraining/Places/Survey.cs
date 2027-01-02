using System.Globalization;
using System.Text;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;

namespace Ares.WalkTraining.Places;

/// <summary>How hard the ground of the game is where spawners send an ARC, over all its maps.</summary>
public sealed class Survey
{
    // What is shown: the middle, the worst tenth and the worst hundredth.
    private static readonly double[] s_shares = [0.5, 0.9, 0.99];

    private readonly IReadOnlyList<MapStretch> _stretches;
    private readonly IReadOnlyList<(string Map, IReadOnlyList<double> Slopes, double Step)> _allowed;

    // A wall hundreds of metres away is no harder than one at the end of what was looked at: only what is nearer than this counts, in centimetres.
    private const double Roomy = 3000;

    // How far ground to learn on is from ground walks are measured at, in centimetres.
    private const double Apart = 1500;

    private Survey(IReadOnlyList<MapStretch> stretches, IReadOnlyList<(string Map, IReadOnlyList<double> Slopes, double Step)> allowed) => (_stretches, _allowed) = (stretches, allowed);

    /// <summary>Measures all maps.</summary>
    /// <param name="subject">The ARC.</param>
    /// <param name="data">The game data.</param>
    /// <returns>The survey.</returns>
    public static Survey Of(WalkSubject subject, WalkData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        List<MapStretch> stretches = [];
        List<(string, IReadOnlyList<double>, double)> allowed = [];
        foreach (MapData map in data.Game.Maps)
        {
            IReadOnlyList<MapStretch> found = MapWalkPlaces.Survey(subject, data, map.WorldName);
            if (found.Count == 0)
            {
                continue;
            }

            stretches.AddRange(found);
            (IReadOnlyList<double> slopes, double step) = MapWalkPlaces.Allowed(subject, data, map.WorldName);
            allowed.Add((map.WorldName, slopes, step));
        }

        return new Survey(stretches, allowed);
    }

    /// <summary>What was measured.</summary>
    /// <returns>A line for each map and number.</returns>
    public string Table()
    {
        StringBuilder text = new();
        foreach (GroundMeasure measure in Enum.GetValues<GroundMeasure>())
        {
            _ = text.AppendLine(CultureInfo.InvariantCulture, $"{measure,-10}{"middle",10}{"worst 10%",10}{"worst 1%",10}{"most",10}");
            foreach (IGrouping<string, MapStretch> map in _stretches.GroupBy(static stretch => stretch.Map))
            {
                Line(map.Key, map);
            }

            Line("all", _stretches);
            continue;

            void Line(string name, IEnumerable<MapStretch> stretches)
            {
                double[] values = Sorted(stretches, measure);
                _ = text.AppendLine($"  {name,-24}" + string.Concat(s_shares.Append(1).Select(share => At(values, share).ToString("0", CultureInfo.InvariantCulture).PadLeft(10))) + $"{values.Length,10}");
            }
        }

        _ = text.AppendLine("What the ground the game lets it walk on allows: steepness of half, 90, 99 and 99.9 % of it (°), and the highest step (cm)");
        foreach ((string map, IReadOnlyList<double> slopes, double step) in _allowed)
        {
            _ = text.AppendLine(CultureInfo.InvariantCulture, $"  {map,-24}{string.Join(' ', slopes.Select(static slope => slope.ToString("0.0", CultureInfo.InvariantCulture)))}, {step:0}");
        }

        return text.ToString();
    }

    /// <summary>The hardest stretches, no more than a quarter of them from the same map.</summary>
    /// <param name="count">How many.</param>
    /// <returns>Them, with names.</returns>
    public IReadOnlyList<(string Name, MapStretch Stretch)> Hardest(int count)
    {
        MapStretch[] ordered = [.. _stretches.Where(static stretch => stretch.Spots.Count > 0).OrderByDescending(Hardness())];
        List<(string, MapStretch)> hardest = [];
        Dictionary<string, int> taken = [];
        foreach (MapStretch stretch in ordered)
        {
            int before = taken.GetValueOrDefault(stretch.Map);
            bool same = hardest.Any(one => one.Item2.Map == stretch.Map && Near(one.Item2, stretch));
            if (before >= Math.Max(1, (count + 2) / 4) || same || hardest.Count >= count)
            {
                continue;
            }

            taken[stretch.Map] = before + 1;
            hardest.Add(($"{stretch.Map} hard {before + 1}", stretch));
        }

        return hardest;
    }

    // The worst tenth of each number of a stretch, against the worst hundredth of all ground. Gaps count by their depth alone.
    private Func<MapStretch, double> Hardness()
    {
        double[] worst = [.. Enum.GetValues<GroundMeasure>().Select(measure => Math.Max(At(Sorted(_stretches, measure), 0.99), 1e-9))];
        return stretch => Enum.GetValues<GroundMeasure>().Where(static measure => measure != GroundMeasure.Gap)
            .Average(measure => Math.Min(1.5, Math.Max(0, At(Sorted([stretch], measure), 0.9)) / worst[(int)measure]));
    }

    /// <summary>All stretches to learn on, there and back, from the easiest to the hardest. None touches the ground walks are measured at.</summary>
    /// <param name="measured">How many of the hardest stretches walks are measured at.</param>
    /// <param name="others">Other ways walks are measured at, by their map.</param>
    /// <returns>Them.</returns>
    public IReadOnlyList<MapStretch> ToLearn(int measured, IReadOnlyList<(string Map, IReadOnlyList<Vector3D> Way)> others)
    {
        ArgumentNullException.ThrowIfNull(others);
        (string Map, IReadOnlyList<Vector3D> Way)[] taken = [.. Hardest(measured).Select(static one => (one.Stretch.Map, one.Stretch.Way)), .. others];
        Func<MapStretch, double> hardness = Hardness();
        return
        [
            .. _stretches.Where(stretch => stretch.Spots.Count > 0 && !taken.Any(one => one.Map == stretch.Map && Touch(one.Way, stretch.Way))).OrderBy(hardness)
                .SelectMany(static stretch => (MapStretch[])[stretch, stretch with { Way = [.. stretch.Way.Reverse()] }]),
        ];
    }

    private static bool Touch(IReadOnlyList<Vector3D> one, IReadOnlyList<Vector3D> other)
    {
        Vector3D[] spots = [.. Spots(other)];
        return Spots(one).Any(here => spots.Any(there => Math.Pow(here.X - there.X, 2) + Math.Pow(here.Y - there.Y, 2) < Apart * Apart));
    }

    // Places along a way, no further from each other than half of what has to be between two ways.
    private static IEnumerable<Vector3D> Spots(IReadOnlyList<Vector3D> way)
    {
        foreach ((Vector3D from, Vector3D to) in way.Zip(way.Skip(1)))
        {
            Double3 along = Double3.From(to) - Double3.From(from);
            int parts = 1 + (int)(along.Length() / (Apart / 2));
            for (int part = 0; part <= parts; part++)
            {
                yield return (Double3.From(from) + (along * ((double)part / parts))).ToVector3D();
            }
        }
    }

    private static bool Near(MapStretch one, MapStretch other)
    {
        (Vector3D here, Vector3D there) = (one.Way[one.Way.Count / 2], other.Way[other.Way.Count / 2]);
        return Math.Pow(here.X - there.X, 2) + Math.Pow(here.Y - there.Y, 2) < Math.Pow(4000, 2);
    }

    // From the easiest to the hardest. Room is turned around, so that more of it is always harder: how much is missing.
    private static double[] Sorted(IEnumerable<MapStretch> stretches, GroundMeasure measure) =>
        [.. stretches.SelectMany(static stretch => stretch.Spots).Select(spot => measure == GroundMeasure.Room ? Roomy - spot.Values[(int)measure] : spot.Values[(int)measure]).Order()];

    private static double At(double[] sorted, double share) => sorted.Length == 0 ? 0 : sorted[(int)Math.Round(share * (sorted.Length - 1))];
}
