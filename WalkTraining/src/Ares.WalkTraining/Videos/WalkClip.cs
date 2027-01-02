using Ares.WalkTraining.Places;

namespace Ares.WalkTraining.Videos;

/// <summary>Where the camera of a clip is: it goes along with the ARC, always the same way from it.</summary>
/// <param name="Ahead">How far ahead of it, in metres.</param>
/// <param name="Right">How far to its right.</param>
/// <param name="Up">How far above the ground.</param>
/// <param name="Lens">The focal length, in millimetres; longer shows less.</param>
/// <param name="Turns">Whether it turns with the ARC in a curve.</param>
public readonly record struct WalkCamera(double Ahead, double Right, double Up, double Lens, bool Turns = false);

/// <summary>A piece of a walk that is made into a video.</summary>
/// <param name="Name">The name of the file.</param>
/// <param name="Title">What the video says it shows.</param>
/// <param name="Place">The name of the place.</param>
/// <param name="From">When it starts, in seconds of the walk.</param>
/// <param name="Seconds">How much of the walk it shows.</param>
/// <param name="Camera">Where the camera is.</param>
public sealed record WalkClip(string Name, string Title, string Place, double From, double Seconds, WalkCamera Camera)
{
    private static readonly WalkCamera s_side = new(0, 13, 2.6, 38);
    private static readonly WalkCamera s_corner = new(8.5, 9.5, 4.5, 38);

    /// <summary>How many times slower than in the walk everything is.</summary>
    public double Slower { get; private init; } = 1;

    /// <summary>The same clips of every walk, so that two of them can be compared.</summary>
    public static IReadOnlyList<WalkClip> All { get; } =
    [
        new("flat-side", "Level ground", "flat", 8, 20, s_side),
        new("flat-side-slow", "Level ground, a quarter of the speed", "flat", 8, 5, s_side) { Slower = 4 },
        new("flat-front", "Level ground, from the front", "flat", 8, 18, new WalkCamera(14, 0, 2.6, 38)),
        new("curve", "A curve to the left", "curve left", 6, 20, new WalkCamera(8.5, 9.5, 4.5, 38, Turns: true)),
        new("slope", "Up a slope of 20 degrees", "up 20", 6, 20, s_side),
        new("rubble", "Rubble", "rubble", 6, 20, s_corner),
        new("push", "Pushed from the side", "push", 6, 20, s_corner),
        new("boulders", "Over boulders as high as its body", "boulders 3", 1, 12, s_corner),
        new("steep", "Up a steep slope with bumps", "slope up 6", 1, 14, new WalkCamera(-2, 15, 4.5, 32)),
    ];

    /// <summary>A clip of a stretch of a map, for <see cref="WalkVideos.Make(WalkClip, IReadOnlyList{WalkCandidate}, WalkPlace)"/>.</summary>
    /// <param name="place">The stretch.</param>
    /// <returns>The clip.</returns>
    public static WalkClip Of(WalkPlace place)
    {
        ArgumentNullException.ThrowIfNull(place);
        return new WalkClip(place.Name.Replace(' ', '-'), "A stretch of a map", place.Name, 1, 20, new WalkCamera(7, 8, 8.5, 34, Turns: true));
    }
}
