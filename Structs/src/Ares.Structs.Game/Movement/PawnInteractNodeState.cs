namespace Ares.Structs.Game.Movement;

/// <summary>
/// The blackboard variables of the interact node, which plays an aligned interaction (<see cref="InteractNodeContainer"/>)
/// as root-motion clips: the node's own variable and one per clip node it plays. A transition from ground movement adds
/// the node and its first clip; each later clip starts with a transition from the clip before it inside the node, and a
/// transition back to ground movement ends them all.
/// </summary>
public static class PawnInteractNodeState
{
    /// <summary>Descriptor of the interact node's variable.</summary>
    public const int DescriptorId = 63;

    /// <summary>Descriptor of an interaction clip node's variable.</summary>
    public const int ClipDescriptorId = 62;

    /// <summary>Field of the node holding the rotation of the clips' warp target, relative to the interaction.</summary>
    public const int WarpRotationField = 0;

    /// <summary>Field of the node holding the X of the warp target's location relative to the interaction; Y and Z follow.</summary>
    public const int WarpLocationXField = 2;

    /// <summary>Unknown field of the node; the client stores <see cref="UnknownField8Value"/> in every interaction.</summary>
    public const int UnknownField8 = 8;

    /// <summary>Value of <see cref="UnknownField8"/> in every interaction.</summary>
    public const ulong UnknownField8Value = CharacterGraphLayout.IdBias + (ulong)CharacterGraphNode.Interact;

    /// <summary>Field holding the node's start: <see cref="PawnSlideState.TimeBias"/> plus the simulation time of its first tick.</summary>
    public const int StartTimeField = 9;

    /// <summary>Field holding the node's flags.</summary>
    public const int FlagsField = 10;

    /// <summary>Flag of an interaction that a downed character started: it keeps the character in the node, which would go down again otherwise.</summary>
    public const ulong EnteredDownedFlag = 1UL << 0;

    /// <summary>Flag set once the node plays its pre-exit clip.</summary>
    public const ulong PlayingPreExitFlag = 1UL << 1;

    /// <summary>Flag set once the node plays the exit clip of an interaction that never ends (the member after <see cref="PlayingPreExitFlag"/>'s).</summary>
    public const ulong PlayingExitFlag = 1UL << 2;

    /// <summary>Flag of an interaction whose alignment may leave the ground (<see cref="InteractionAnimationContainer.AllowsFloatingAlignment"/>; the member after <see cref="PlayingExitFlag"/>'s).</summary>
    public const ulong FloatingAlignmentFlag = 1UL << 3;

    /// <summary>Yaw, in degrees, of the warp target relative to an interaction the character faces (<see cref="InteractionAlignment.ComponentAlignment"/>).</summary>
    public const double FacingWarpYaw = 180;

    /// <summary>Field holding the slot of the node's child: the transition between two clips while it runs, else the clip.</summary>
    public const int ChildSlotField = 11;

    /// <summary>Field holding the container's index in <see cref="InteractNodeContainer"/> list order, <see cref="NoContainer"/> once the exit clip of an interaction that ends plays.</summary>
    public const int ContainerField = 12;

    /// <summary>Value of <see cref="ContainerField"/> once the node plays the interaction's exit clip.</summary>
    public const ulong NoContainer = 254;

    /// <summary>Field holding the interaction the node plays (an object reference; 0 when the receiver lacks it).</summary>
    public const int InteractionField = 14;

    /// <summary>Field of a clip node holding the clip's id, in the graph's <see cref="CharacterGraphClips.Interact"/> run.</summary>
    public const int ClipIdField = 0;

    /// <summary>
    /// Field of a clip node holding its start: <see cref="PawnSlideState.TimeBias"/> plus the time from the node's start; the
    /// node's first clip holds the bias alone.
    /// </summary>
    public const int ClipStartField = 2;

    /// <summary>Ticks the transition into the node lasts; the ground node it left ends with it.</summary>
    public const int EntryTicks = 15;

    /// <summary>Ticks a transition between two clips lasts; the clip it left ends with it.</summary>
    public const int ClipTransitionTicks = 10;

    /// <summary>Ticks the transition out of the node lasts; the node and its clips end with it.</summary>
    public const int ExitTicks = 15;

    /// <summary>Ticks the transition out of a failed interaction lasts.</summary>
    public const int FailedExitTicks = 30;

    /// <summary>
    /// Ticks before a clip's end at which the node takes it as finished and plays the next one (or leaves); the node's
    /// first clip counts one tick more.
    /// </summary>
    public const int ClipEndTicks = 2;

    /// <summary>Standing capsule half height the animation validations measure from.</summary>
    public const double StandingHalfHeight = 92;

    /// <summary>Crouching capsule half height the animation validations measure from.</summary>
    public const double CrouchingHalfHeight = 60;
}
