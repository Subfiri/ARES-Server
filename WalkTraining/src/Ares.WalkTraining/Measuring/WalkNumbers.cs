using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Enemies.Movement.Trained;
using Ares.WalkTraining.Recording;

namespace Ares.WalkTraining.Measuring;

/// <summary>The numbers that describe a walk. They come from where its parts are alone, so they mean the same however it is moved.</summary>
internal static class WalkNumbers
{
    // The time it gets to start walking, which doesn't count, and the least that has to be left to measure, in seconds.
    private const double StartSeconds = 5;
    private const double LeastSeconds = 6;

    // The cycle is looked for in pieces this long, in seconds, and in no more of them than this: nobody walks exactly evenly for minutes.
    private const double PieceSeconds = 6;
    private const int MostPieces = 10;

    // A foot stands while it is slower than this, in centimetres per second. It slides while its sole is this near to the ground, in centimetres.
    private const double StandingSpeed = 100;
    private const double OnGround = 3;

    // A foot that stands or swings for less than this only trembled, in seconds. The way it goes is where the body gets to from so long before to so long after.
    private const double LeastPhaseSeconds = 0.1;
    private const double WaySeconds = 0.5;

    // It is stuck while it gets less far than this in so long, in centimetres and seconds.
    private const double StuckDistance = 100;
    private const double StuckSeconds = 2;

    // How long after a push is looked at how far aside it went, in seconds.
    private const double PushSeconds = 0.5;

    private static readonly WalkMeasure s_fell = new("fell", "share", WalkTopic.Outcome, 0.1);
    private static readonly WalkMeasure s_arrived = new("arrived", "share", WalkTopic.Outcome, 0.1);

    /// <summary>Measures a walk.</summary>
    /// <param name="recording">The walk.</param>
    /// <param name="frame">The body of the ARC.</param>
    /// <returns>The numbers; only how it ended when it fell too early for the others.</returns>
    public static IReadOnlyDictionary<WalkMeasure, double> Of(WalkRecording recording, ArcWalkerFrame frame)
    {
        int from = (int)Math.Round(StartSeconds / recording.StepSeconds);
        int to = recording.Fell is { } fell ? (int)Math.Round(fell / recording.StepSeconds) : recording.Moments.Count;
        Dictionary<WalkMeasure, double> numbers = (to - from) * recording.StepSeconds < LeastSeconds ? [] : Of(WalkSeries.Of(recording, frame, from, to));
        numbers[s_fell] = recording.Fell is null ? 0 : 1;
        if (recording.Arrived is { } arrived)
        {
            numbers[s_arrived] = arrived ? 1 : 0;
        }

        if (recording.Pushes.Count > 0)
        {
            numbers[new WalkMeasure("aside after a push", "cm", WalkTopic.Outcome, 15)] = Aside(recording);
        }

        return numbers;
    }

    /// <summary>Measures a stretch of a walk.</summary>
    /// <param name="series">The stretch.</param>
    /// <returns>The numbers.</returns>
    public static Dictionary<WalkMeasure, double> Of(WalkSeries series)
    {
        Dictionary<WalkMeasure, double> numbers = [];
        AddPace(numbers, series);
        AddRhythm(numbers, series);
        AddFeet(numbers, series);
        AddBody(numbers, series);
        AddJoints(numbers, series);
        return numbers;
    }

    private static void AddPace(Dictionary<WalkMeasure, double> numbers, WalkSeries series)
    {
        double[] speeds = [.. series.Velocity.Select(static velocity => Level(velocity))];
        numbers[new WalkMeasure("speed", "cm/s", WalkTopic.Pace, 10)] = speeds.Average();
        numbers[new WalkMeasure("speed, up and down", "cm/s", WalkTopic.Pace, 5)] = Spread(speeds);
        numbers[new WalkMeasure("off its way", "cm", WalkTopic.Pace, 15)] = series.Off.Average();
        int within = (int)Math.Round(StuckSeconds / series.StepSeconds);
        int stuck = Enumerable.Range(0, series.Count - within).Count(moment => Level(series.Place[moment + within] - series.Place[moment]) < StuckDistance);
        numbers[new WalkMeasure("stuck", "share", WalkTopic.Outcome, 0.05)] = (double)stuck / (series.Count - within);

        // What its joints put into it: only what adds energy counts, as what brakes gives none back.
        double climbed = series.Energy.Zip(series.Energy.Skip(1), static (before, after) => Math.Max(0, after - before)).Sum();
        double far = series.Place.Zip(series.Place.Skip(1), static (before, after) => Level(after - before)).Sum();
        numbers[new WalkMeasure("work for its weight and way", "", WalkTopic.Effort, 0.02) { FineShare = 0.1 }] = climbed / Math.Max(far, 1);
    }

    private static void AddRhythm(Dictionary<WalkMeasure, double> numbers, WalkSeries series)
    {
        int length = (int)Math.Round(PieceSeconds / series.StepSeconds);
        int pieces = Math.Min(MostPieces, series.Count / length);
        List<StepCycle> cycles = [];
        List<double>[] offsets = [.. series.Legs.Select(static _ => new List<double>())];
        for (int piece = 0; piece < pieces; piece++)
        {
            // Spread evenly over the whole stretch.
            Range range = new(piece * (series.Count / pieces), (piece * (series.Count / pieces)) + length);
            StepCycle cycle = StepCycle.Find([.. series.Legs.SelectMany(static leg => leg.Angles.Skip(1)).Select(angles => angles[range])], series.StepSeconds);
            cycles.Add(cycle);
            if (cycle.Seconds <= 0)
            {
                continue;
            }

            double[] peaks = [.. series.Legs.Select(leg => StepCycle.Peak(leg.Ahead[range], series.StepSeconds, cycle.Seconds))];
            for (int leg = 0; leg < peaks.Length; leg++)
            {
                offsets[leg].Add(peaks[leg] - peaks[0]);
            }
        }

        numbers[new WalkMeasure("step cycle", "s", WalkTopic.Rhythm, 0.05)] = Middle([.. cycles.Select(static cycle => cycle.Seconds)]);
        numbers[new WalkMeasure("evenness of the cycle", "share", WalkTopic.Rhythm, 0.05)] = cycles.Average(static cycle => cycle.Regular);
        foreach ((int index, WalkLegSeries leg) in series.Legs.Index().Skip(1).Where(leg => offsets[leg.Index].Count > 0))
        {
            WalkMeasure measure = new($"{leg.Name} steps after {series.Legs[0].Name}", "cycle", WalkTopic.Rhythm, 0.04) { Leg = leg.Name, Cyclic = true };
            numbers[measure] = measure.Average(offsets[index]);
        }
    }

    private static void AddFeet(Dictionary<WalkMeasure, double> numbers, WalkSeries series)
    {
        int count = series.Count - 1;
        int[] standing = new int[count];
        foreach (WalkLegSeries leg in series.Legs)
        {
            double[] speeds = [.. leg.Foot.Zip(leg.Foot.Skip(1), (before, after) => Level(after - before) / series.StepSeconds)];
            for (int moment = 0; moment < count; moment++)
            {
                standing[moment] += speeds[moment] < StandingSpeed ? 1 : 0;
            }

            AddStrides(numbers, series, leg, speeds);
            double[] sliding = [.. speeds.Where((_, moment) => leg.Sole[moment] < OnGround && leg.Sole[moment + 1] < OnGround)];
            double[] stands = [.. leg.Sole.Skip(1).Where((_, moment) => speeds[moment] < StandingSpeed)];
            numbers[new WalkMeasure($"{leg.Name} foot stands", "share", WalkTopic.Feet, 0.04) { Leg = leg.Name }] = speeds.Count(static speed => speed < StandingSpeed) / (double)count;
            numbers[new WalkMeasure($"{leg.Name} foot lifts", "cm", WalkTopic.Feet, 4) { FineShare = 0.1, Leg = leg.Name }] = Percentile(leg.Sole, 0.95);
            numbers[new WalkMeasure($"{leg.Name} foot slides", "cm/s", WalkTopic.Feet, 10) { FineShare = 0.1, Leg = leg.Name }] = sliding.Length == 0 ? 0 : sliding.Average();
            numbers[new WalkMeasure($"{leg.Name} sole over ground when it stands", "cm", WalkTopic.Feet, 3) { Leg = leg.Name }] = stands.Length == 0 ? 0 : Middle(stands);
        }

        numbers[new WalkMeasure("feet that stand", "", WalkTopic.Feet, 0.1)] = standing.Average();
        numbers[new WalkMeasure("exactly half the feet stand", "share", WalkTopic.Feet, 0.05)] = standing.Count(feet => 2 * feet == series.Legs.Length) / (double)count;
    }

    // From where a foot comes down to where it comes down next, and how far in front of its hip and behind it a stand starts and ends, along the way it goes.
    private static void AddStrides(Dictionary<WalkMeasure, double> numbers, WalkSeries series, WalkLegSeries leg, double[] speeds)
    {
        List<(int From, int To)> stands = Stands(speeds, (int)Math.Round(LeastPhaseSeconds / series.StepSeconds));
        int around = (int)Math.Round(WaySeconds / series.StepSeconds);

        // How the walk starts and ends says nothing about a stride.
        double[] leaves = [.. stands.Where(stand => stand.To < speeds.Length).Select(stand => -Ahead(stand.To))];
        int[] landings = [.. stands.Select(static stand => stand.From).Where(static from => from > 0)];
        double[] lands = [.. landings.Select(Ahead)];
        double[] strides = [.. landings.Zip(landings.Skip(1), (from, to) => Along(leg.Foot[to] - leg.Foot[from], from, to))];
        numbers[new WalkMeasure($"{leg.Name} foot strides", "cm", WalkTopic.Feet, 20) { FineShare = 0.05, Leg = leg.Name }] = strides.Length == 0 ? 0 : Middle(strides);
        numbers[new WalkMeasure($"{leg.Name} foot lands ahead of its hip", "cm", WalkTopic.Feet, 15) { Leg = leg.Name }] = lands.Length == 0 ? 0 : Middle(lands);
        numbers[new WalkMeasure($"{leg.Name} foot leaves behind its hip", "cm", WalkTopic.Feet, 15) { Leg = leg.Name }] = leaves.Length == 0 ? 0 : Middle(leaves);
        return;

        double Ahead(int moment) => Along(leg.Foot[moment] - leg.Hip[moment], Math.Max(0, moment - around), Math.Min(series.Count - 1, moment + around));

        double Along(Double3 far, int from, int to) => Double3.Dot(far, ArcHoverMath.SafeNormal2D(series.Place[to] - series.Place[from]));
    }

    // When a foot stands, from the first moment to the one after the last: without the moments it only trembled.
    private static List<(int From, int To)> Stands(double[] speeds, int least)
    {
        List<(int From, int To)> stands = [];
        for (int moment = 0; moment < speeds.Length; moment++)
        {
            if (speeds[moment] >= StandingSpeed)
            {
                continue;
            }

            if (stands.Count > 0 && moment - stands[^1].To < least)
            {
                stands[^1] = (stands[^1].From, moment + 1);
            }
            else
            {
                stands.Add((moment, moment + 1));
            }
        }

        _ = stands.RemoveAll(stand => stand.To - stand.From < least);
        return stands;
    }

    private static void AddBody(Dictionary<WalkMeasure, double> numbers, WalkSeries series)
    {
        numbers[new WalkMeasure("body over its lowest foot", "cm", WalkTopic.Body, 4)] = series.Height.Average();
        numbers[new WalkMeasure("body over its lowest foot, up and down", "cm", WalkTopic.Body, 1.5)] = Spread(series.Height);
        numbers[new WalkMeasure("speed upward", "cm/s", WalkTopic.Body, 5)] = Spread([.. series.Velocity.Select(static velocity => velocity.Z)]);
        numbers[new WalkMeasure("tilt", "°", WalkTopic.Body, 0.7)] = series.Pitch.Zip(series.Roll, static (pitch, roll) => Tilt(pitch, roll)).Average();
        numbers[new WalkMeasure("pitch", "°", WalkTopic.Body, 0.7)] = series.Pitch.Average();
        numbers[new WalkMeasure("pitch, back and forth", "°", WalkTopic.Body, 0.5)] = Spread(series.Pitch);
        numbers[new WalkMeasure("roll", "°", WalkTopic.Body, 0.7)] = series.Roll.Average();
        numbers[new WalkMeasure("roll, back and forth", "°", WalkTopic.Body, 0.5)] = Spread(series.Roll);
        numbers[new WalkMeasure("turning, back and forth", "°/s", WalkTopic.Body, 2)] = Spread(series.YawRate);
    }

    private static void AddJoints(Dictionary<WalkMeasure, double> numbers, WalkSeries series)
    {
        foreach (WalkLegSeries leg in series.Legs)
        {
            foreach ((string joint, double[] angles) in WalkSeries.Joints.Zip(leg.Angles))
            {
                double[] speeds = Change(angles, series.StepSeconds);
                string name = $"{leg.Name} {joint}";
                numbers[new WalkMeasure($"{name} middle", "°", WalkTopic.Joints, 3) { Leg = leg.Name }] = Middle(angles);
                numbers[new WalkMeasure($"{name} range", "°", WalkTopic.Joints, 3) { FineShare = 0.1, Leg = leg.Name }] = Percentile(angles, 0.95) - Percentile(angles, 0.05);
                numbers[new WalkMeasure($"{name} speed", "°/s", WalkTopic.Joints, 5) { FineShare = 0.1, Leg = leg.Name }] = Size(speeds);
                numbers[new WalkMeasure($"{name} jerk", "°/s³", WalkTopic.Joints, 1000) { FineShare = 0.15, Leg = leg.Name }] =
                    Size(Change(Change(speeds, series.StepSeconds), series.StepSeconds));
            }
        }
    }

    // How far it went the way it was pushed in the time after that, on average.
    private static double Aside(WalkRecording recording)
    {
        int after = (int)Math.Round(PushSeconds / recording.StepSeconds);
        double[] ways =
        [
            .. from push in recording.Pushes
               let at = (int)Math.Round(push.At / recording.StepSeconds)
               where at > 0 && at + after <= recording.Moments.Count
               let before = recording.Moments[at - 1]
               let right = Double3.Cross(ArcHoverMath.Up, ArcHoverMath.SafeNormal2D(ArcHoverMath.Rotate(before.Turn, new Double3(1, 0, 0))))
               select Double3.Dot(recording.Moments[at + after - 1].Place - before.Place, right) * Math.Sign(push.Right),
        ];
        return ways.Length == 0 ? 0 : ways.Average();
    }

    private static double Level(Double3 way) => Math.Sqrt((way.X * way.X) + (way.Y * way.Y));

    private static double Tilt(double pitch, double roll)
    {
        (double ahead, double right) = (Math.Sin(pitch * Math.PI / 180), Math.Sin(roll * Math.PI / 180));
        return Math.Acos(Math.Sqrt(Math.Max(0, 1 - (ahead * ahead) - (right * right)))) * 180 / Math.PI;
    }

    private static double Spread(double[] values)
    {
        double average = values.Average();
        return Math.Sqrt(values.Average(value => (value - average) * (value - average)));
    }

    private static double Size(double[] values) => Math.Sqrt(values.Average(static value => value * value));

    private static double[] Change(double[] values, double seconds) => [.. values.Zip(values.Skip(1), (before, after) => (after - before) / seconds)];

    private static double Middle(double[] values) => Percentile(values, 0.5);

    private static double Percentile(double[] values, double share)
    {
        double[] sorted = [.. values.Order()];
        double at = share * (sorted.Length - 1);
        int below = (int)at;
        return below + 1 < sorted.Length ? sorted[below] + ((sorted[below + 1] - sorted[below]) * (at - below)) : sorted[below];
    }
}
