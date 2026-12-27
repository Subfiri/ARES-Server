using Ares.Common.GameData;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Movement;

/// <summary>
/// An interaction the interact node can play: its container (one with an alignment) in the node's supported list, where
/// the character lines up with it and its hold. The node then plays the container's animations as root-motion clips.
/// </summary>
/// <param name="Index">The container's index in <see cref="MovementTuning.InteractNodeContainers"/>.</param>
/// <param name="Container">The container.</param>
/// <param name="FirstClip">Clip id of the container's first animation.</param>
/// <param name="Point">World location of the interaction's alignment, or null when unknown.</param>
/// <param name="ComponentYaw">World yaw of the interaction, in radians.</param>
/// <param name="AlignmentSeconds">Time the character takes to line up before the hold starts.</param>
/// <param name="HoldSeconds">The hold's duration, which the pre-exit clip counts back from.</param>
/// <param name="Restages">Whether a restaged interaction has ended successfully (a loot search, once its container opens).</param>
public sealed record InteractNodeSource(int Index, InteractNodeContainer Container, ulong FirstClip, Vector3D? Point, double ComponentYaw, double AlignmentSeconds,
    double HoldSeconds, bool Restages)
{
    /// <summary>
    /// Whether the node keeps the character once the interaction succeeded, in the pose its way out ends with, until another
    /// interaction starts (<c>bUnendingInteraction</c>: the seat of an extraction capsule).
    /// </summary>
    public bool Unending { get; private init; }

    /// <summary>Whether the character lines up with the interaction off the ground too (<c>bAllowFloatingAlignment</c>).</summary>
    public bool Floating { get; private init; }

    /// <summary>The interact node's source of an interaction, or null when its container does not enter the node.</summary>
    /// <param name="data">The game data.</param>
    /// <param name="container">Object or package path of the interaction's animation container, or null for none.</param>
    /// <param name="point">World location of the interaction's alignment, or null when unknown.</param>
    /// <param name="componentYaw">World yaw of the interaction, in radians.</param>
    /// <param name="alignmentSeconds">Time the character takes to line up before the hold starts.</param>
    /// <param name="holdSeconds">The hold's duration.</param>
    /// <param name="restages">Whether a restaged interaction has ended successfully.</param>
    /// <returns>The source, or null.</returns>
    public static InteractNodeSource? Of(GameDataSet data, string? container, Vector3D? point, double componentYaw, double alignmentSeconds, double holdSeconds,
        bool restages)
    {
        ArgumentNullException.ThrowIfNull(data);
        int index = container is null ? -1 : data.Movement.InteractNodeIndex(container);
        if (index < 0 || data.Movement.InteractNodeContainers[index] is not { Alignment: not InteractionAlignment.None } supported)
        {
            return null;
        }

        ulong first = data.Movement.InteractClipId(index);
        InteractionAnimationContainer? movement = data.Movement.FindInteractionAnimation(supported.Path);
        return new InteractNodeSource(index, supported, first, point, componentYaw, alignmentSeconds, holdSeconds, restages)
        {
            Unending = movement?.Unending == true,
            Floating = movement?.AllowsFloatingAlignment == true,
        };
    }
}

/// <summary>
/// The interaction an interact node plays, from where the character started it: its source, the node's first tick, and
/// the character's location and capsule half height then, which the animations' validations measure.
/// </summary>
/// <param name="Source">The interaction.</param>
/// <param name="Start">The node's first tick.</param>
/// <param name="Position">The character's location on the first tick.</param>
/// <param name="HalfHeight">The character's capsule half height on the first tick.</param>
public sealed record InteractNode(InteractNodeSource Source, uint Start, Vector3D Position, double HalfHeight)
{
    private const double ChestHeight = 40;
    private const double HeadHeight = 60;
    private const double KneeHeight = 35;


    /// <summary>
    /// The warp target's yaw relative to the interaction, in radians: the look-at yaw for a look-at alignment, half a turn for a
    /// component alignment, whose character faces the component, else none.
    /// </summary>
    public double WarpYaw => Source.Container.Alignment switch
    {
        InteractionAlignment.LookAtAlignment or InteractionAlignment.LookAtMatrixComponentUp => AlignmentYaw - Source.ComponentYaw,
        InteractionAlignment.ComponentAlignment => double.DegreesToRadians(PawnInteractNodeState.FacingWarpYaw),
        _ => 0,
    };

    // The yaw the character lines up to: towards the interaction for a look-at alignment, else the interaction's own.
    private double AlignmentYaw => Source is { Point: { } point, Container.Alignment: InteractionAlignment.LookAtAlignment or InteractionAlignment.LookAtMatrixComponentUp }
        ? Math.Atan2(point.Y - Position.Y, point.X - Position.X)
        : Source.ComponentYaw;

    /// <summary>The first animation of a type that the interaction's elapsed time and validations allow (<c>FindAnimationIndexToPlay</c>), or -1.</summary>
    /// <param name="type">The animation type.</param>
    /// <param name="elapsed">Seconds the interaction has lasted.</param>
    /// <returns>Its index in the container.</returns>
    public int Find(InteractionAnimationType type, double elapsed)
    {
        IReadOnlyList<InteractNodeAnimation> animations = Source.Container.Animations;
        for (int index = 0; index < animations.Count; index++)
        {
            InteractNodeAnimation animation = animations[index];
            if (animation.Type == type && elapsed >= animation.TimeThreshold && animation.Validations.All(Valid))
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Whether a clip has played far enough for the node to take it as finished: its exit window opened, or it is about to end.</summary>
    /// <param name="index">The clip's animation index.</param>
    /// <param name="ticks">Ticks since the clip started.</param>
    /// <param name="first">Whether it is the node's first clip, which runs one tick ahead.</param>
    /// <returns>True once finished.</returns>
    public bool Finished(int index, uint ticks, bool first)
    {
        InteractNodeAnimation animation = Source.Container.Animations[index];
        double played = ticks + (first ? 1 : 0);
        const double TicksPerSecond = (double)PawnBlackboard.TimePerSecond / PawnBlackboard.TimePerTick;
        return (animation.ExitWindow is { } window && played >= Math.Round(window * TicksPerSecond))
            || (animation.Length is { } length && played + PawnInteractNodeState.ClipEndTicks >= Math.Round(length * TicksPerSecond));
    }

    // Whether a validation holds for the character where it started.
    private bool Valid(InteractionValidation validation)
    {
        if (Source.Point is not { } point)
        {
            return false;
        }

        return validation switch
        {
            InteractionValidation.SideRight => Ahead(point),
            InteractionValidation.SideLeft => !Ahead(point),
            InteractionValidation.Above => point.Z > Position.Z,
            InteractionValidation.AboveChest => point.Z > Position.Z + ChestHeight,
            InteractionValidation.Below => point.Z <= Position.Z,
            InteractionValidation.BelowCharacterKneeHeight => point.Z < Position.Z - HalfHeight + KneeHeight,
            InteractionValidation.AboveHead => point.Z > Position.Z + HeadHeight,
            _ => false,
        };
    }

    // Whether the character is in front of the alignment (along its forward axis).
    private bool Ahead(Vector3D point)
    {
        double yaw = AlignmentYaw;
        return ((Position.X - point.X) * Math.Cos(yaw)) + ((Position.Y - point.Y) * Math.Sin(yaw)) > 0;
    }
}
