using System.Collections.Immutable;
using System.Text.Json;

namespace Ares.WalkTraining.Learning;

/// <summary>What ARCs that learn to walk are told to do, and what happens to them. It may change while they learn.</summary>
public sealed record WalkExercise
{
    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web);

    /// <summary>How long one try takes, in seconds.</summary>
    public double Seconds { get; init; } = 20;

    /// <summary>After how long they are told something else, in seconds: between half of it and one and a half times as long.</summary>
    public double OrderSeconds { get; init; } = 7;

    /// <summary>The share of orders to stand.</summary>
    public double Standing { get; init; } = 0.1;

    /// <summary>The share of orders to turn on the spot.</summary>
    public double Turning { get; init; }

    /// <summary>The slowest they are told to go, in centimetres per second.</summary>
    public double Slowest { get; init; } = 200;

    /// <summary>The fastest.</summary>
    public double Fastest { get; init; } = 400;

    /// <summary>How sharply the ways over open ground turn at each corner at most, in degrees.</summary>
    public double Bends { get; init; } = 45;

    /// <summary>The hardest push, as how much faster they go from it, in centimetres per second; 0 for none.</summary>
    public double Push { get; init; }

    /// <summary>How long it takes until the next push, in seconds: between half of it and one and a half times as long.</summary>
    public double PushSeconds { get; init; } = 5;

    /// <summary>A try ends as a fall when its body is lower over its lowest foot than this share of its usual height. Who starts over soon learns more than who tries to get up.</summary>
    public double Lowest { get; init; } = 0.3;

    /// <summary>A try ends as a fall when its body leans farther than this, in degrees.</summary>
    public double Steepest { get; init; } = 60;

    /// <summary>A try also ends as a fall when it got nowhere for about so many seconds though it was told to go; 0 for never. Otherwise who meets something hard learns that standing there is safe.</summary>
    public double Patience { get; init; }

    /// <summary>How long a cycle of calm steps takes, in seconds: a stride is full when it gets a foot as far as the body is told to go in that time.</summary>
    public double StrideSeconds { get; init; } = 1.3;

    /// <summary>How often each kind of ground comes, against the others. What is not named never comes.</summary>
    public ImmutableDictionary<string, double> Grounds { get; init; } = ImmutableDictionary<string, double>.Empty;

    /// <summary>The share of tries on hard ground that are on any easier level than its own, so that it doesn't forget them. They don't change its level.</summary>
    public double Easier { get; init; }

    /// <summary>How likely it goes up a level after a try that got along. One that failed always takes it down, so the less likely, the more of its tries get along.</summary>
    public double Climbs { get; init; } = 1;

    /// <summary>The levels they had on each kind of ground when they stopped. Who starts on a kind gets one of them, or the easiest when there is none.</summary>
    public ImmutableDictionary<string, ImmutableArray<int>> Levels { get; init; } = ImmutableDictionary<string, ImmutableArray<int>>.Empty;

    /// <summary>Reads an exercise.</summary>
    /// <param name="json">The exercise as JSON.</param>
    /// <returns>The exercise.</returns>
    /// <exception cref="ArgumentException">There is none.</exception>
    public static WalkExercise Parse(string json) => JsonSerializer.Deserialize<WalkExercise>(json, s_json) ?? throw new ArgumentException("There is no exercise", nameof(json));
}
