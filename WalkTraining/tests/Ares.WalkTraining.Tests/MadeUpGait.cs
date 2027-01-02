using Ares.Raid.World.Collision;
using Ares.WalkTraining.Measuring;

namespace Ares.WalkTraining.Tests;

/// <summary>A walk made of plain curves, so that every number about it is known: each foot stands, then goes to its next place.</summary>
internal sealed record MadeUpGait
{
    /// <summary>The time between two moments, in seconds.</summary>
    public const double StepSeconds = 1.0 / 30;

    // How far the body goes up and down around its height, in centimetres.
    private const double Bob = 5;

    /// <summary>How fast the body goes, in centimetres per second.</summary>
    public double Speed { get; init; } = 300;

    /// <summary>How long a cycle takes, in seconds.</summary>
    public double Cycle { get; init; } = 1.4;

    /// <summary>The share of it a foot stands.</summary>
    public double Standing { get; init; } = 0.6;

    /// <summary>How high a foot goes in between, in centimetres.</summary>
    public double Lift { get; init; } = 40;

    /// <summary>How fast a standing foot slides along, in centimetres per second.</summary>
    public double Slide { get; init; }

    /// <summary>When in the cycle each leg steps.</summary>
    public double[] Offsets { get; init; } = [0, 0.5, 0.25, 0.75];

    /// <summary>The walk.</summary>
    /// <param name="seconds">How long it goes on.</param>
    /// <returns>Its moments.</returns>
    public WalkSeries Walk(double seconds)
    {
        double[] times = [.. Enumerable.Range(0, (int)Math.Round(seconds / StepSeconds)).Select(static moment => moment * StepSeconds)];
        return new WalkSeries(StepSeconds)
        {
            Place = [.. times.Select(time => new Double3(Speed * time, 0, 150 + (Bob * Math.Sin(Turn(time)))))],
            Velocity = [.. times.Select(time => new Double3(Speed, 0, Bob * Math.Cos(Turn(time)) * 2 * Math.PI / Cycle))],
            Heading = [.. times.Select(static _ => new Double3(1, 0, 0))],
            Height = [.. times.Select(time => 150 + (Bob * Math.Sin(Turn(time))))],
            Pitch = [.. times.Select(static _ => 3.0)],
            Roll = [.. times.Select(static _ => 4.0)],
            YawRate = new double[times.Length],
            Off = new double[times.Length],
            Energy = [.. times.Select(time => 150 + (Bob * Math.Sin(Turn(time))))],
            Legs = [.. Offsets.Select((offset, leg) => Leg(times, leg, offset))],
        };
    }

    private double Turn(double time) => 2 * Math.PI * time / Cycle;

    private WalkLegSeries Leg(double[] times, int leg, double offset)
    {
        Double3[] feet = [.. times.Select(time => Foot((time / Cycle) - offset))];
        return new WalkLegSeries($"leg {leg}")
        {
            Foot = feet,
            Hip = [.. times.Select(time => new Double3(Speed * time, 0, 150))],
            Sole = [.. feet.Select(static foot => foot.Z)],
            Ahead = [.. feet.Zip(times, (foot, time) => foot.X - (Speed * time))],
            Angles = [.. WalkSeries.Joints.Select((_, joint) => times.Select(time => 10 * (joint + 1) * Math.Sin(Turn(time) - (2 * Math.PI * offset))).ToArray())],
        };
    }

    // Where a foot is after so many cycles: it stands for its share of each, and makes up for all of the way in the rest.
    private Double3 Foot(double cycles)
    {
        double whole = Math.Floor(cycles);
        double through = cycles - whole;
        double slid = Slide * Cycle * Math.Min(through, Standing);
        double swing = Math.Max(0, through - Standing) / (1 - Standing);
        double far = (Speed * Cycle) - (Slide * Cycle * Standing);
        return new Double3((whole * Speed * Cycle) + slid + (far * swing), 0, Lift * Math.Sin(Math.PI * swing));
    }
}
