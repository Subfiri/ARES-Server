using System.Text.Json;
using Ares.Structs.Core.Geometry;
using Ares.WalkTraining.Places;
using Ares.WalkTraining.Recording;

namespace Ares.WalkTraining.Videos;

/// <summary>A clip of a recorded walk as the file that is drawn: lengths in centimetres, and moments that are evenly apart.</summary>
internal sealed record WalkScene
{
    // The video has to know a little of the walk before and after it, so that the camera moves evenly.
    private const double MarginSeconds = 3;

    private static readonly JsonSerializerOptions s_options = new(JsonSerializerDefaults.Web);

    /// <summary>What the video says it shows.</summary>
    public required string Title { get; init; }

    /// <summary>The name of the way of walking.</summary>
    public required string Walk { get; init; }

    /// <summary>The time between two moments.</summary>
    public required double StepSeconds { get; init; }

    /// <summary>The moment the video starts at.</summary>
    public required int From { get; init; }

    /// <summary>How much of the walk it shows.</summary>
    public required double Seconds { get; init; }

    /// <summary>How many times slower everything is.</summary>
    public required double Slower { get; init; }

    /// <summary>Where the camera is.</summary>
    public required WalkCamera Camera { get; init; }

    /// <summary>The box its body fits into, in the body's own space.</summary>
    public required Box Body { get; init; }

    /// <summary>The corners of the way it walks.</summary>
    public required IReadOnlyList<Vector3D> Way { get; init; }

    /// <summary>The boxes of the ground; none for level ground at height 0.</summary>
    public required IReadOnlyList<WalkBlock> Blocks { get; init; }

    /// <summary>The ground of a map around the walk; null for a made-up place.</summary>
    public required WalkRelief? Relief { get; init; }

    /// <summary>The pushes of the place.</summary>
    public required IReadOnlyList<Push> Pushes { get; init; }

    /// <summary>Whether a push moves it: not when it goes where it is told whatever happens.</summary>
    public required bool Pushable { get; init; }

    /// <summary>Where the parts of the ARC are, moment after moment.</summary>
    public required IReadOnlyList<Moment> Moments { get; init; }

    /// <summary>Cuts a clip out of a walk.</summary>
    /// <param name="clip">The clip.</param>
    /// <param name="subject">The ARC that walked.</param>
    /// <param name="candidate">The way of walking.</param>
    /// <param name="place">Where it walked.</param>
    /// <param name="recording">The walk.</param>
    /// <returns>The scene.</returns>
    public static WalkScene Of(WalkClip clip, WalkSubject subject, WalkCandidate candidate, WalkPlace place, WalkRecording recording)
    {
        int first = Math.Max(0, At(clip.From - MarginSeconds));
        int last = Math.Min(recording.Moments.Count, At(clip.From + clip.Seconds + MarginSeconds));
        return new WalkScene
        {
            Title = clip.Title,
            Walk = candidate.Name,
            StepSeconds = recording.StepSeconds,
            From = At(clip.From) - first,
            Seconds = clip.Seconds,
            Slower = clip.Slower,
            Camera = clip.Camera,
            Body = Around([.. subject.Walker.Shapes.Where(shape => shape.BodyPartId == subject.Walker.Bodies[0].PartId).SelectMany(static shape => shape.Points)]),
            Way = place.Way,
            Blocks = place.Blocks,
            Relief = place is { Blocks.Count: 0, World: { } world } ? WalkRelief.Around(world, place.Way) : null,
            Pushes = [.. place.Pushes.Select(push => new Push(At(push.At) - first, push.Right))],
            Pushable = candidate.DecisionsPerSecond > 0,
            Moments = [.. recording.Moments.Skip(first).Take(last - first).Select(Seen)],
        };

        int At(double seconds) => (int)Math.Round(seconds / recording.StepSeconds);
    }

    /// <summary>Writes the file.</summary>
    /// <param name="path">The file.</param>
    public void Save(string path)
    {
        using FileStream file = File.Create(path);
        JsonSerializer.Serialize(file, this, s_options);
    }

    private static Moment Seen(WalkMoment moment) => new(moment.Place.ToVector3D(), moment.Turn,
        [.. moment.Legs.Select(static leg => new Leg(leg.Pose.Hip.ToVector3D(), leg.Pose.Knee.ToVector3D(), leg.Pose.Foot.ToVector3D(), leg.Pose.Upper, leg.Pose.Lower, leg.Sole))]);

    private static Box Around(Vector3D[] points) => points.Length == 0
        ? new Box(new Vector3D(-75, -75, -60), new Vector3D(75, 75, 60))
        : new Box(new Vector3D(points.Min(static point => point.X), points.Min(static point => point.Y), points.Min(static point => point.Z)),
            new Vector3D(points.Max(static point => point.X), points.Max(static point => point.Y), points.Max(static point => point.Z)));

    /// <summary>A leg: where its hip, its knee and its foot are, how its two parts are turned, and how far its sole is over the ground.</summary>
    internal sealed record Leg(Vector3D Hip, Vector3D Knee, Vector3D Foot, Quaternion Upper, Quaternion Lower, double Sole);

    /// <summary>The ARC at a moment.</summary>
    internal sealed record Moment(Vector3D Place, Quaternion Turn, IReadOnlyList<Leg> Legs);

    /// <summary>A push: at which moment, and how hard to its right.</summary>
    internal readonly record struct Push(int At, double Right);

    /// <summary>A box by two of its corners.</summary>
    internal readonly record struct Box(Vector3D Least, Vector3D Most);
}
