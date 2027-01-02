using System.Text.Json.Serialization;

namespace Ares.WalkTraining.Measuring;

/// <summary>What a number about a walk is about. Each topic counts the same in a score, however many numbers it has.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<WalkTopic>))]
public enum WalkTopic
{
    /// <summary>How fast it goes, and whether it keeps to its way.</summary>
    Pace,

    /// <summary>How long a cycle of its steps takes, and in what order its feet step.</summary>
    Rhythm,

    /// <summary>How its feet stand, lift and slide.</summary>
    Feet,

    /// <summary>How its body is carried.</summary>
    Body,

    /// <summary>How its joints turn.</summary>
    Joints,

    /// <summary>What the walk costs it.</summary>
    Effort,

    /// <summary>Whether it gets there.</summary>
    Outcome,
}

/// <summary>Something that is measured about a walk.</summary>
/// <param name="Name">What it is called.</param>
/// <param name="Unit">What it is measured in.</param>
/// <param name="Topic">What it is about.</param>
/// <param name="Fine">The smallest difference that matters to somebody who watches, in its unit. An estimate.</param>
public sealed record WalkMeasure(string Name, string Unit, WalkTopic Topic, double Fine)
{
    /// <summary>The same as <see cref="Fine"/>, as a share of the value it is compared with; the larger of the two counts.</summary>
    public double FineShare { get; init; }

    /// <summary>The leg it is about; null for the whole ARC.</summary>
    public string? Leg { get; init; }

    /// <summary>Whether it is a share of a cycle, where just below 1 is next to 0.</summary>
    public bool Cyclic { get; init; }

    /// <summary>How far one value is from another.</summary>
    /// <param name="value">The value.</param>
    /// <param name="from">The other one.</param>
    /// <returns>The way from the other one to it; the short way round in a cycle.</returns>
    public double Difference(double value, double from) => Cyclic ? Math.IEEERemainder(value - from, 1) : value - from;

    /// <summary>The average of values.</summary>
    /// <param name="values">The values, at least one.</param>
    /// <returns>The average; in a cycle the middle of where they lie on it.</returns>
    public double Average(IReadOnlyCollection<double> values)
    {
        if (!Cyclic)
        {
            return values.Average();
        }

        double turn = Math.Atan2(values.Average(static value => Math.Sin(2 * Math.PI * value)), values.Average(static value => Math.Cos(2 * Math.PI * value))) / (2 * Math.PI);
        return turn - Math.Floor(turn);
    }
}
