using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Movement;

/// <summary>What a ram ran into.</summary>
/// <param name="Arc">The ARC's index, or null for a player.</param>
/// <param name="Player">The player's target id; 0 for an ARC.</param>
/// <param name="Point">Where the ram hit it.</param>
/// <param name="Direction">Horizontal unit direction it is pushed in.</param>
public readonly record struct RamImpact(int? Arc, ulong Player, Vector3D Point, Vector3D Direction);

/// <summary>Where a tick of a ram looks for something to hit: a sphere moves ahead of the character.</summary>
/// <param name="Feet">The character's feet before the tick.</param>
/// <param name="Heading">Horizontal unit direction of the ram.</param>
/// <param name="Speed">The character's horizontal speed before the tick.</param>
/// <param name="Seconds">Simulation step duration.</param>
public readonly record struct RamSweep(Vector3D Feet, Vector3D Heading, double Speed, double Seconds)
{
    /// <summary>The character's centre.</summary>
    public Vector3D Centre => Feet with { Z = Feet.Z + PlayerStartCapsule.Group.HalfHeight };

    /// <summary>Where the sphere starts.</summary>
    public Vector3D From => Ahead(RamParameters.SweepOffset);

    /// <summary>Where the sphere ends.</summary>
    public Vector3D To => Ahead(RamParameters.SweepOffset + (Speed * RamParameters.SweepSeconds));

    /// <summary>Whether the ram reaches a point the sphere touched already on this tick.</summary>
    /// <param name="point">The point.</param>
    /// <returns>True when it does.</returns>
    public bool Reaches(Vector3D point)
    {
        double distance = Math.Sqrt(((point.X - Feet.X) * (point.X - Feet.X)) + ((point.Y - Feet.Y) * (point.Y - Feet.Y)));
        return distance - RamParameters.SweepOffset <= Math.Max(RamParameters.HitDistance, Speed * Seconds * RamParameters.HitTicks);
    }

    /// <summary>The way something the sphere touched is pushed: partly along the ram, partly away from where it was touched.</summary>
    /// <param name="normal">The unit normal of the touch, which points out of what was touched.</param>
    /// <returns>The horizontal unit direction.</returns>
    public Vector3D Push(Vector3D normal)
    {
        double x = Heading.X + ((-normal.X - Heading.X) * RamParameters.ImpactShare);
        double y = Heading.Y + ((-normal.Y - Heading.Y) * RamParameters.ImpactShare);
        double length = Math.Sqrt((x * x) + (y * y));
        return length > 1e-6 ? new Vector3D(x / length, y / length, 0) : Heading;
    }

    private Vector3D Ahead(double distance) => Centre with { X = Feet.X + (Heading.X * distance), Y = Feet.Y + (Heading.Y * distance) };
}

/// <summary>What a tick of ground movement reads to start or go on with a ram.</summary>
/// <param name="Pressed">Whether the skill button went down on the tick with nothing in the character's hands.</param>
/// <param name="Hits">Finds what a tick of the ram runs into; null finds nothing.</param>
public readonly record struct RamInput(bool Pressed, Func<RamSweep, RamImpact?>? Hits = null);

/// <summary>Persistent state of a ram.</summary>
/// <param name="Heading">Horizontal unit direction of the ram, fixed at the start.</param>
/// <param name="StartFrame">Input frame of the press.</param>
/// <param name="Weak">Whether it is a weak one: it took the last of the character's stamina, or began in the burst of a sprint.</param>
/// <param name="Exhausting">Whether it took the last of the character's stamina.</param>
public readonly record struct RamState(Vector3D Heading, uint StartFrame, bool Weak, bool Exhausting)
{
    /// <summary>Ticks a reaction takes over from the ram's animation in.</summary>
    public int BlendTicks { get; init; } = 1;

    /// <summary>Ram steps already taken; 0 on the tick of the press.</summary>
    public int Ticks { get; init; }

    /// <summary>Whether the last step ended the ram; the next tick starts to blend out of it.</summary>
    public bool Finished { get; init; }

    /// <summary>Ticks of the blend back to ground movement taken so far; 0 while it rams.</summary>
    public int ExitTicks { get; init; }

    /// <summary>What it ran into, or null.</summary>
    public RamImpact? Impact { get; init; }

    /// <summary>What it plays since it ran into something, or null before.</summary>
    public RamReaction? Reaction { get; init; }

    /// <summary>Steps of the reaction already taken; 0 on the tick that starts it.</summary>
    public int ReactionTicks { get; init; }

    /// <summary>Whether the character's path left the simulated one, after which its body continues from the client's reports.</summary>
    public bool Followed { get; init; }
}

/// <summary>A ram's start and its root-motion velocity (<see cref="RamParameters"/>).</summary>
public static class RamMovement
{
    /// <summary>Whether a character on its feet with this velocity is fast enough to ram.</summary>
    /// <param name="velocity">Its velocity.</param>
    /// <returns>True when it is.</returns>
    public static bool FastEnough(Vector3D velocity)
    {
        double speed = Speed(velocity);
        return double.IsFinite(speed) && speed >= RamParameters.LeastSpeed;
    }

    /// <summary>Starts a ram along the character's velocity.</summary>
    /// <param name="sequence">The ram's metrics.</param>
    /// <param name="velocity">The velocity on the tick of the press.</param>
    /// <param name="frame">Input frame of the press.</param>
    /// <param name="stamina">The character's stamina before the ram's cost.</param>
    /// <param name="bursting">Whether the character is in the burst of a sprint.</param>
    /// <returns>The ram before its first step.</returns>
    public static RamState Begin(RamSequence sequence, Vector3D velocity, uint frame, double stamina, bool bursting)
    {
        ArgumentNullException.ThrowIfNull(sequence);
        double speed = Speed(velocity);
        if (!double.IsFinite(speed) || speed <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(velocity));
        }
        bool exhausting = stamina < RamParameters.StaminaCost;
        double blend = Math.Max(sequence.ReactionBlendSeconds, RamParameters.LeastReactionBlendSeconds);
        return new RamState(new Vector3D(velocity.X / speed, velocity.Y / speed, 0), frame, exhausting || bursting, exhausting)
        {
            BlendTicks = Math.Max(1, (int)Math.Round(blend / PawnBlackboard.TickSeconds)),
        };
    }

    /// <summary>
    /// Advances a ram by one simulation tick. The first thing it hits, or a wall, starts a reaction, whose animation then takes
    /// over from the ram's; whichever plays last ends the ram.
    /// </summary>
    /// <param name="sequence">The ram's metrics.</param>
    /// <param name="ram">The ram.</param>
    /// <param name="feet">The character's feet before the tick.</param>
    /// <param name="previous">Its velocity before the tick.</param>
    /// <param name="againstWall">Whether it runs into something too high to step onto.</param>
    /// <param name="hits">Finds what the tick runs into, or null to find nothing.</param>
    /// <param name="seconds">Simulation step duration.</param>
    /// <returns>The ram after the step, and the step's horizontal velocity.</returns>
    public static (RamState Ram, Vector3D Velocity) Step(RamSequence sequence, RamState ram, Vector3D feet, Vector3D previous, bool againstWall,
        Func<RamSweep, RamImpact?>? hits, double seconds)
    {
        ArgumentNullException.ThrowIfNull(sequence);
        RamState next = ram with { Ticks = ram.Ticks + 1, ReactionTicks = ram.Reaction is null ? 0 : ram.ReactionTicks + 1 };
        Vector3D velocity = Velocity(sequence, next, seconds);
        if (ram.Finished)
        {
            // The first tick of the blend out of it, which the animation still moves.
            return (next, velocity);
        }

        if (ram.Reaction is { } reaction)
        {
            return (next with { Finished = next.ReactionTicks >= RootMotion.LastStep(sequence.Reactions[(int)reaction]) }, velocity);
        }

        RamImpact? impact = hits?.Invoke(new RamSweep(feet, ram.Heading, Speed(previous), seconds));
        RamReaction? started = impact is not null ? RamReaction.Success
            : !againstWall ? null
            : ram.Exhausting ? RamReaction.FailBig
            : RamReaction.FailSmall;
        // A wall stops the character at once; someone in its way does not.
        velocity = started is null or RamReaction.Success ? velocity : default;
        return (next with { Impact = impact, Reaction = started, Finished = started is null && next.Ticks >= RootMotion.LastStep(sequence.Clip) }, velocity);
    }

    /// <summary>
    /// A ram whose path left the client's. When the client's character stands, it ran into somebody the raid did not see in its
    /// way: it plays the same reaction, but nobody is pushed.
    /// </summary>
    /// <param name="ram">The ram after the step.</param>
    /// <param name="stands">Whether the client's character hardly moved on it.</param>
    /// <returns>The ram, which follows the client's reports from now on.</returns>
    public static RamState Follow(RamState ram, bool stands) => stands && ram.Reaction is null
        ? ram with { Followed = true, Finished = false, Reaction = RamReaction.Success, ReactionTicks = ram.BlendTicks }
        : ram with { Followed = true };

    /// <summary>The horizontal velocity of the step a ram took last.</summary>
    /// <param name="sequence">The ram's metrics.</param>
    /// <param name="ram">The ram after the step.</param>
    /// <param name="seconds">Simulation step duration.</param>
    /// <returns>The world velocity.</returns>
    public static Vector3D Velocity(RamSequence sequence, RamState ram, double seconds)
    {
        ArgumentNullException.ThrowIfNull(sequence);
        double heading = Math.Atan2(ram.Heading.Y, ram.Heading.X);
        Vector3D own = RootMotion.Velocity(sequence.Clip, heading, ram.Ticks, seconds);
        own = new Vector3D(own.X * sequence.Scale, own.Y * sequence.Scale, 0);
        if (ram.Reaction is not { } reaction)
        {
            return own;
        }

        Vector3D reacting = RootMotion.Velocity(sequence.Reactions[(int)reaction], heading, ram.ReactionTicks, seconds);
        double share = Math.Min(1, ram.ReactionTicks / (double)ram.BlendTicks);
        return new Vector3D(own.X + ((reacting.X - own.X) * share), own.Y + ((reacting.Y - own.Y) * share), 0);
    }

    private static double Speed(Vector3D velocity) => Math.Sqrt((velocity.X * velocity.X) + (velocity.Y * velocity.Y));
}
