using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Movement;

/// <summary>What an animation that moves the character does to it, one simulation step at a time.</summary>
public static class RootMotion
{
    /// <summary>The step on which an animation is over.</summary>
    /// <param name="clip">The animation.</param>
    /// <param name="most">Seconds after which something else ends it, or null when nothing does.</param>
    /// <returns>The step, counted from one.</returns>
    public static int LastStep(RootMotionClip clip, double? most = null)
    {
        ArgumentNullException.ThrowIfNull(clip);
        const double Rounding = 1e-6;
        double length = most is double limit && double.IsFinite(limit) ? Math.Min(clip.Length, limit) : clip.Length;
        if (!double.IsFinite(length) || length <= 0 || !double.IsFinite(clip.SampleRate) || clip.SampleRate <= 0)
        {
            return 1;
        }

        return Math.Max(1, (int)Math.Ceiling((length * clip.SampleRate) - Rounding));
    }

    /// <summary>The horizontal velocity of an animation's root motion on a step; an animation that is over stands still.</summary>
    /// <param name="clip">The animation, or null for none.</param>
    /// <param name="heading">Heading the animation is played along, in radians.</param>
    /// <param name="step">The step, counted from one.</param>
    /// <param name="seconds">Simulation step duration.</param>
    /// <returns>The world velocity.</returns>
    public static Vector3D Velocity(RootMotionClip? clip, double heading, int step, double seconds)
    {
        if (!double.IsFinite(seconds) || seconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(seconds));
        }

        if (!double.IsFinite(heading) || clip is not { Root.Count: > 0 })
        {
            return default;
        }

        HeavyLandingRootPoint to = clip.Root[Math.Clamp(step, 0, clip.Root.Count - 1)];
        HeavyLandingRootPoint from = clip.Root[Math.Clamp(step - 1, 0, clip.Root.Count - 1)];
        double right = (to.Right - (double)from.Right) / seconds;
        double forward = (to.Forward - (double)from.Forward) / seconds;
        (double sin, double cos) = Math.SinCos(heading);
        return new Vector3D((forward * cos) - (right * sin), (forward * sin) + (right * cos), 0);
    }
}
