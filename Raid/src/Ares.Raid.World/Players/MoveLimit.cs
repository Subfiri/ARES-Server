using Ares.Raid.World.Movement;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Players;

/// <summary>How a character moves, as far as it decides how fast it can get; slowest first.</summary>
internal enum MoveKind
{
    /// <summary>On its own feet: a walk, a sprint, a dodge roll, a jump, a vault, a ladder.</summary>
    OnFoot = 0,

    /// <summary>Sliding, which gets faster downhill, or ramming others, whose animation is faster than a sprint.</summary>
    Slide = 1,

    /// <summary>On a zipline, on its Snap Hook or on its Grappling Hook's rope.</summary>
    Ride = 2,
}

/// <summary>
/// How far a character gets in a second at most, by how it moves. ARES's own choice, with room above what honest players reach.
/// Nothing is refused by it: what goes past it is counted (<see cref="ReportedMoves"/>). How far one falls has no limit.
/// </summary>
/// <param name="Along">Horizontal distance in a second, in centimetres.</param>
/// <param name="Up">Height won in a second, in centimetres.</param>
internal readonly record struct MoveLimit(double Along, double Up)
{
    /// <summary>A step this long is no motion on foot, where a sprint makes some 25 centimetres a frame.</summary>
    public const double LeastJump = 60;

    private static readonly MoveLimit[] s_limits =
    [
        // The fastest second measured on foot was 762 centimetres; a jump takes off at 675.
        new(900, 800),

        // A slide's own highest speed is 2000.
        new(2200, 800),

        // A zipline's own highest speed is 3500; the fastest second measured was 1611 along and 1606 up.
        new(3850, 3850),
    ];

    /// <summary>The longest horizontal step from one input frame to the next that is still motion.</summary>
    public double AlongStep => Math.Max(LeastJump, Along * PawnBlackboard.TickSeconds);

    /// <summary>The highest step up from one input frame to the next that is still motion.</summary>
    public double UpStep => Math.Max(LeastJump, Up * PawnBlackboard.TickSeconds);

    /// <summary>The limit of a kind of motion.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The limit.</returns>
    public static MoveLimit Of(MoveKind kind) => (uint)kind < (uint)s_limits.Length
        ? s_limits[(int)kind]
        : throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown move kind.");

    /// <summary>The kind of motion of a simulated character. In the air it keeps the speed of what it left.</summary>
    /// <param name="character">The character after a tick; null for a tick that was not simulated.</param>
    /// <param name="before">Its kind the tick before.</param>
    /// <returns>The kind.</returns>
    public static MoveKind KindOf(CharacterState? character, MoveKind before)
    {
        if (character is not { } state)
        {
            return before;
        }

        MoveKind own = state switch
        {
            { Zipline: not null } or { SnapHook.Busy: true } or { GrapplingHook.Hook.Attached: true } => MoveKind.Ride,
            { Slide: not null } or { Ram: not null } => MoveKind.Slide,
            _ => MoveKind.OnFoot,
        };
        return state.Body is { Airborne: true } && before > own ? before : own;
    }
}
