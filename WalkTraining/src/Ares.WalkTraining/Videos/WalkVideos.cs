using System.Diagnostics;
using System.Globalization;
using Ares.WalkTraining.Places;
using Ares.WalkTraining.Recording;

namespace Ares.WalkTraining.Videos;

/// <summary>Makes videos of ways of walking next to each other: the same clip of each, at the same moment, drawn by Blender and put together by ffmpeg.</summary>
/// <param name="subject">The ARC.</param>
/// <param name="folder">Where the videos go.</param>
public sealed class WalkVideos(WalkSubject subject, string folder)
{
    // The seed of every walk in a video.
    private const int Seed = 1;

    /// <summary>The Blender program.</summary>
    public string Blender { get; init; } = "blender";

    /// <summary>The ffmpeg program.</summary>
    public string Ffmpeg { get; init; } = "ffmpeg";

    /// <summary>How many threads both may use.</summary>
    public int Threads { get; init; } = 8;

    /// <summary>The script that draws a scene.</summary>
    public string Script { get; init; } = OwnScript;

    /// <summary>The script that comes with this, which draws plain shapes.</summary>
    public static string OwnScript => Path.Combine(AppContext.BaseDirectory, "render_walk.py");

    /// <summary>Makes a video.</summary>
    /// <param name="clip">What it shows.</param>
    /// <param name="candidates">The ways of walking, from left to right.</param>
    /// <returns>The file.</returns>
    /// <exception cref="InvalidOperationException">Blender or ffmpeg failed.</exception>
    public string Make(WalkClip clip, IReadOnlyList<WalkCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(clip);
        return Make(clip, candidates, WalkPlaces.Find(clip.Place));
    }

    /// <summary>Makes a video of a place that is not one of the made-up ones.</summary>
    /// <param name="clip">What it shows.</param>
    /// <param name="candidates">The ways of walking, from left to right.</param>
    /// <param name="place">The place.</param>
    /// <returns>The file.</returns>
    /// <exception cref="InvalidOperationException">Blender or ffmpeg failed.</exception>
    public string Make(WalkClip clip, IReadOnlyList<WalkCandidate> candidates, WalkPlace place)
    {
        ArgumentNullException.ThrowIfNull(clip);
        ArgumentNullException.ThrowIfNull(candidates);
        string work = Path.Combine(folder, "work", clip.Name);
        Directory.CreateDirectory(work);
        WalkRecorder recorder = new(subject);
        List<string> inputs = [];
        foreach ((int index, WalkCandidate candidate) in candidates.Index())
        {
            string scene = Path.Combine(work, $"{index}.json");
            string frames = Path.Combine(work, $"{index}");
            WalkScene.Of(clip, subject, candidate, place, recorder.Record(candidate, place, Seed)).Save(scene);
            if (Directory.Exists(frames))
            {
                Directory.Delete(frames, recursive: true);
            }

            Run(Blender, ["-b", "--factory-startup", "-t", Number(Threads), "--python-exit-code", "1", "-P", Script, "--", scene, frames, Number(index)]);
            inputs.AddRange(["-framerate", "30", "-i", Path.Combine(frames, "%05d.png")]);
        }

        string video = Path.Combine(folder, clip.Name + ".mp4");
        string together = candidates.Count == 1 ? "[0:v]" : string.Concat(candidates.Select(static (_, index) => $"[{index}:v]")) + $"hstack=inputs={candidates.Count}[all];[all]";
        Run(Ffmpeg, ["-hide_banner", "-loglevel", "error", "-y", .. inputs, "-filter_complex", together + "format=yuv420p[out]", "-map", "[out]",
            "-c:v", "libx264", "-preset", "slow", "-crf", "19", "-threads", Number(Threads), "-movflags", "+faststart", video]);
        return video;
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static void Run(string program, IEnumerable<string> arguments)
    {
        using Process process = Process.Start(new ProcessStartInfo(program, arguments) { RedirectStandardOutput = true, RedirectStandardError = true })
            ?? throw new InvalidOperationException($"{program} did not start");
        Task<string> errors = process.StandardError.ReadToEndAsync();
        string said = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode == 0)
        {
            return;
        }

        string all = said + errors.Result;
        throw new InvalidOperationException($"{program} failed ({process.ExitCode}): {all[Math.Max(0, all.Length - 2000)..]}");
    }
}
