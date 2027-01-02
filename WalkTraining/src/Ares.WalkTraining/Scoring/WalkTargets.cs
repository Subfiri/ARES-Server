using System.Text.Json;
using Ares.WalkTraining.Measuring;

namespace Ares.WalkTraining.Scoring;

/// <summary>What a number should be.</summary>
/// <param name="Measure">What is measured.</param>
/// <param name="Value">What it should be.</param>
/// <param name="Spread">How far single walks may lie around that.</param>
public sealed record WalkTarget(WalkMeasure Measure, double Value, double Spread)
{
    /// <summary>The distance that counts as one: the spread of single walks, and no less than what somebody who watches would notice.</summary>
    public double Unit
    {
        get
        {
            double fine = Math.Max(Measure.Fine, Measure.FineShare * Math.Abs(Value));
            return Math.Sqrt((Spread * Spread) + (fine * fine));
        }
    }
}

/// <summary>What the numbers of a walk should be at each place: a file that can be read, written by hand or by measuring another walk.</summary>
/// <param name="Name">What they describe.</param>
/// <param name="Places">The numbers at each place, by its name. A place or a number that is left out doesn't count.</param>
public sealed record WalkTargets(string Name, IReadOnlyDictionary<string, IReadOnlyList<WalkTarget>> Places)
{
    private static readonly JsonSerializerOptions s_options = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>Takes the numbers of walks as what others should be like.</summary>
    /// <param name="name">What they describe.</param>
    /// <param name="runs">The walks: several at each place, with different seeds.</param>
    /// <returns>The targets.</returns>
    public static WalkTargets From(string name, IEnumerable<WalkRun> runs) => new(name, runs.GroupBy(static run => run.Place).ToDictionary(
        static place => place.Key,
        static IReadOnlyList<WalkTarget> (place) =>
        [
            .. from run in place
               from number in run.Numbers
               group number.Value by number.Key into values
               let value = values.Key.Average([.. values])
               select new WalkTarget(values.Key, value, Math.Sqrt(values.Sum(other => Math.Pow(values.Key.Difference(other, value), 2)) / Math.Max(1, values.Count() - 1))),
        ]));

    /// <summary>Reads a file.</summary>
    /// <param name="path">The file.</param>
    /// <returns>The targets.</returns>
    /// <exception cref="JsonException">It holds none.</exception>
    public static WalkTargets Load(string path)
    {
        using FileStream file = File.OpenRead(path);
        return JsonSerializer.Deserialize<WalkTargets>(file, s_options) ?? throw new JsonException($"{path} holds no targets");
    }

    /// <summary>Writes a file.</summary>
    /// <param name="path">The file.</param>
    public void Save(string path)
    {
        using FileStream file = File.Create(path);
        JsonSerializer.Serialize(file, this, s_options);
    }
}
