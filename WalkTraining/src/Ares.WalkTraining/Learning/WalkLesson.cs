using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Text.Json;
using Ares.Common.GameData;
using Ares.Raid.World.Enemies.Movement.Trained;

namespace Ares.WalkTraining.Learning;

/// <summary>
/// What is fixed while a walk is learned: how large its network is and how strong the joints are. One network learns to walk
/// and to stand, so it is used for both. Everything here is a choice of ours; where a number comes from is said at each.
/// </summary>
public sealed record WalkLesson
{
    // What counts as one for the network, in centimetres and seconds. Only the scale of what it reads, so that most of it is between -1 and 1.
    private const double BodyLength = 500;
    private const double BodySpeed = 500;
    private const double PartSpeed = 1000;
    private const double FootHeight = 100;
    private const double TurnSpeed = 90;

    // It faces where it goes when it is this near to it, in degrees.
    private const double Facing = 5;

    // It looks around itself this far, from where it will be in so many seconds.
    private const double SightLengths = 2;
    private const double SightLead = 0.25;

    // No network that is worth running on a server is larger than this, and no file is read that says it is.
    private const int MostValues = 4096;
    private const int MostLayers = 8;

    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>How many values each layer gives that looks at one point of the ground at a time.</summary>
    public ImmutableArray<int> PointLayers { get; init; } = [32, 64];

    /// <summary>How many values each layer after those gives, without the last one that gives the actions.</summary>
    public ImmutableArray<int> Layers { get; init; } = [512, 256, 128];

    /// <summary>How many points of the ground it remembers.</summary>
    public int Points { get; init; } = 64;

    /// <summary>How many new points it looks at in each step of the physics: it knows the ground around it anew three times a second.</summary>
    public int Rays { get; init; } = 6;

    /// <summary>How often it decides in a second. Legged robots that learned to walk decide 20 to 50 times a second; a body this large moves slower.</summary>
    public double DecisionsPerSecond { get; init; } = 15;

    /// <summary>
    /// How hard a joint pulls to where it is to be. A spring that swings 4 times a second under its load, as the joints of legged
    /// robots do. The physics counts it for the weight of the leg, and the load of a standing leg turns about 50 times as hard.
    /// </summary>
    public double Stiffness { get; init; } = 30000;

    /// <summary>How hard it brakes: so that the same spring does not swing on.</summary>
    public double Damping { get; init; } = 2500;

    /// <summary>The most a joint gives in a step of the physics: twice what holds the weight on two legs, with the feet two metres aside.</summary>
    public double MostForce { get; init; } = 6.5e6;

    /// <summary>How much of what a joint can turn an action of one is.</summary>
    public double Range { get; init; } = 1;

    /// <summary>How long a joint takes to get where a decision wants it, in seconds: a little longer than until the next decision, so that it moves without a stop.</summary>
    public double Seconds { get; init; } = 0.1;

    /// <summary>What counts as one of the speed it is told, in centimetres per second: a little more than the fastest the recipes here ask for.</summary>
    public double MostSpeed { get; init; } = 400;

    /// <summary>Reads a lesson.</summary>
    /// <param name="json">The lesson as JSON.</param>
    /// <returns>The lesson.</returns>
    /// <exception cref="ArgumentException">It has a value that makes no sense.</exception>
    public static WalkLesson Parse(string json)
    {
        WalkLesson lesson = JsonSerializer.Deserialize<WalkLesson>(json, s_json) ?? throw new ArgumentException("There is no lesson", nameof(json));
        return lesson.IsSound() ? lesson : throw new ArgumentException("The lesson has a value out of range", nameof(json));
    }

    /// <summary>Loads a walk that was learned: the lesson, and next to it the weights as plain numbers.</summary>
    /// <param name="subject">The ARC that learned it.</param>
    /// <param name="file">The lesson's file; the weights are in the file of the same name that ends in <c>.weights</c>.</param>
    /// <returns>The ways of walking.</returns>
    /// <exception cref="ArgumentException">The lesson makes no sense, or the weights are not as many as its network has, or no numbers.</exception>
    public static ArcTrainedGaits Load(WalkSubject subject, string file)
    {
        ArgumentNullException.ThrowIfNull(subject);
        ArcTrainedWalk walk = Parse(File.ReadAllText(file)).Walk(subject, ArcTrainedGait.Walk);
        string weightsFile = Path.ChangeExtension(file, ".weights");
        float[] weights = new float[walk.WeightCount()];
        using FileStream stream = File.OpenRead(weightsFile);
        if (stream.Length != (long)weights.Length * sizeof(float))
        {
            throw new ArgumentException($"{weightsFile} has {stream.Length} bytes, but the network has {weights.Length} weights of 4 bytes", nameof(file));
        }

        stream.ReadExactly(MemoryMarshal.AsBytes(weights.AsSpan()));
        return weights.All(float.IsFinite) ? Gaits(subject, walk, weights) : throw new ArgumentException($"{weightsFile} holds something that is no number", nameof(file));
    }

    /// <summary>The ways of walking before anything was learned: every weight is 0, so every joint stays as it is at rest.</summary>
    /// <param name="subject">The ARC.</param>
    /// <returns>The ways of walking.</returns>
    public ArcTrainedGaits Unlearned(WalkSubject subject)
    {
        ArcTrainedWalk walk = Walk(subject, ArcTrainedGait.Walk);
        return Gaits(subject, walk, new float[walk.WeightCount()]);
    }

    /// <summary>The way of walking as a raid reads it.</summary>
    /// <param name="subject">The ARC that learns it.</param>
    /// <param name="gait">When it walks that way.</param>
    /// <returns>The way of walking.</returns>
    public ArcTrainedWalk Walk(WalkSubject subject, ArcTrainedGait gait)
    {
        ArgumentNullException.ThrowIfNull(subject);
        int limbs = subject.Frame.Limbs.Length;
        ArcTrainedWalk walk = new(
            $"ares_{subject.Arc.Name.ToLowerInvariant()}", subject.Arc.Class.Class, gait, Maimed: false, PointLayers, Layers.Add(limbs * ArcLimb.Speeds), Features: 1, BodyLength, DecisionsPerSecond,
            new ArcWalkAhead(Least: BodyLength, Most: BodyLength, Arrival: null),
            [new ArcMotionSense(BodySpeed, PartSpeed, FootHeight, Touches: true, Missing: 0), new ArcPaceSense(MostSpeed, Way: true, Facing: false), new ArcTurnPaceSense(TurnSpeed, Facing), new ArcActionSense()],
            new ArcWalkSight(Points, Rays, BodyLength * SightLengths, SightLengths, SightLead,
                [new ArcWalkCone(default, default, -180, 180, 95, 175), new ArcWalkCone(default, default, -50, 50, 92, 150)]),
            new ArcWalkDrives(Stiffness, Damping, MostForce, Range, Mirrored: true, Seconds, Twist: 0));
        return walk with { Features = ArcWalkSenses.Count(walk, limbs) };
    }

    private static ArcTrainedGaits Gaits(WalkSubject subject, ArcTrainedWalk walk, float[] weights)
    {
        ArcWalkNetwork network = new(walk, weights);
        return ArcTrainedGaits.Of(subject.Walker, [new ArcTrainedStep(walk, network), new ArcTrainedStep(walk with { Gait = ArcTrainedGait.Stand }, network)])
            ?? throw new ArgumentException($"The walk does not fit the body of the {subject.Arc.Name}", nameof(subject));
    }

    private bool IsSound() =>
        !PointLayers.IsDefaultOrEmpty && !Layers.IsDefaultOrEmpty && PointLayers.Length <= MostLayers && Layers.Length <= MostLayers
        && PointLayers.Concat(Layers).Append(Points).Append(Rays).All(static count => count is > 0 and <= MostValues)
        && DecisionsPerSecond is >= 1 and <= 30 && Stiffness is > 0 and < 1e9 && Damping is > 0 and < 1e9 && MostForce is > 0 and < 1e12
        && Range is > 0 and <= 10 && Seconds is > 0.01 and < 10 && MostSpeed is > 0 and < 10000;
}
