using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Movement;

/// <summary>The death animation the death node plays.</summary>
/// <param name="Animation">Index of the animation in <see cref="DeathAnimationTable.Clips"/>, or -1 without one.</param>
/// <param name="Heading">The fixed heading the animation's root motion plays along, in radians.</param>
/// <param name="Ticks">Steps of the animation already taken.</param>
public readonly record struct DeathClipState(int Animation, double Heading, int Ticks = 0);

/// <summary>Result of one death-node step.</summary>
/// <param name="State">The animation after the step.</param>
/// <param name="Velocity">Horizontal root-motion velocity of the step; the body solver owns the vertical.</param>
/// <param name="Finished">Whether the animation raised its finished state on this step.</param>
public readonly record struct DeathClipStep(DeathClipState State, Vector3D Velocity, bool Finished);

/// <summary>
/// The death node's animation: its root motion along the fixed heading, one animation frame per tick, until it finishes
/// <see cref="DeathMovementParameters.ClipFinishLeadFrames"/> frames before its end. A node without an animation (no
/// death animation database) holds the character and finishes after
/// <see cref="DeathMovementParameters.FallbackClipFrames"/> frames.
/// </summary>
public static class DeathMovement
{
    /// <summary>The step on which an animation finishes.</summary>
    /// <param name="clip">The animation, or null without one.</param>
    /// <returns>The step, counted from one.</returns>
    public static int FinishStep(DeathAnimationClip? clip)
    {
        int frames = clip is null || !double.IsFinite(clip.Length) || !double.IsFinite(clip.SampleRate) || clip.Length <= 0 || clip.SampleRate <= 0
            ? DeathMovementParameters.FallbackClipFrames
            : (int)Math.Clamp(Math.Round(clip.Length * clip.SampleRate), 1, int.MaxValue);
        return Math.Max(1, frames - DeathMovementParameters.ClipFinishLeadFrames);
    }

    /// <summary>Advances the death node's animation by one simulation tick.</summary>
    /// <param name="clip">The animation, or null without one.</param>
    /// <param name="state">The animation's state.</param>
    /// <param name="seconds">Simulation step duration.</param>
    /// <returns>The root-motion velocity and whether the animation finished; it holds still once finished.</returns>
    public static DeathClipStep Step(DeathAnimationClip? clip, DeathClipState state, double seconds)
    {
        if (!double.IsFinite(seconds) || seconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(seconds));
        }

        int tick = state.Ticks + 1;
        int finish = FinishStep(clip);
        DeathClipState next = state with { Ticks = Math.Min(tick, finish) };
        if (!double.IsFinite(state.Heading) || clip is null || clip.Root.Count == 0 || tick > finish)
        {
            return new DeathClipStep(next, default, tick == finish);
        }

        HeavyLandingRootPoint to = Root(clip, tick);
        HeavyLandingRootPoint from = Root(clip, tick - 1);
        double right = (to.Right - (double)from.Right) / seconds;
        double forward = (to.Forward - (double)from.Forward) / seconds;
        double cos = Math.Cos(state.Heading);
        double sin = Math.Sin(state.Heading);
        return new DeathClipStep(next, new Vector3D((forward * cos) - (right * sin), (forward * sin) + (right * cos), 0), tick == finish);
    }

    private static HeavyLandingRootPoint Root(DeathAnimationClip clip, int frame) => clip.Root[Math.Clamp(frame, 0, clip.Root.Count - 1)];
}
