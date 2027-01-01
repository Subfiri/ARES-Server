using System.Globalization;
using Ares.Raid.World.Movement;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Players;

/// <summary>
/// Notices a raider whose own game kept their character in a state it has left in the raid, which a dodge roll then ended:
/// their game kept the hands blocked with nothing that blocks them, or had the character stand where the level has no ground.
/// Something the raid spawned, such as a raider hatch, counts as no ground of the level too, so a roll off one is told as well.
/// It only tells, for the log, what came before; it changes nothing.
/// </summary>
internal sealed class StuckWatch
{
    /// <summary>Ticks in a row that count as stuck: a second.</summary>
    public const int LeastTicks = 30;

    // The movement that held the character last, and its last tick.
    private (string Name, uint Tick)? _left;

    // The first ticks of the hands being blocked and of the character standing on no ground, both without a break.
    private uint? _blockedFrom;
    private uint? _heldUpFrom;

    // What a roll under way may have ended.
    private string? _rolledOutOf;

    /// <summary>Takes the character's next tick.</summary>
    /// <param name="state">The character after the tick.</param>
    /// <param name="handsBlocked">Whether the client has the hands blocked on the tick while the raid knows of nothing that blocks them.</param>
    /// <param name="heldUp">Whether the character stands by the client's reports alone (<see cref="PlayerMovement.StandsByReportsOnly"/>).</param>
    /// <param name="shown">The tick of the newest frame of their character the client was sent.</param>
    /// <returns>What the character was stuck in until a roll, once the roll is over; otherwise null.</returns>
    public string? Next(CharacterState state, bool handsBlocked, bool heldUp, uint shown)
    {
        if (state.Roll is not null)
        {
            _rolledOutOf ??= Describe(state, shown);
            return null;
        }

        if (_rolledOutOf is { } before)
        {
            (_rolledOutOf, _blockedFrom, _heldUpFrom) = (null, null, null);
            return before.Length == 0 ? null : before + (handsBlocked ? ", hands still blocked after it" : ", hands free after it")
                + (state.Body is { Airborne: true } ? ", falls after it" : "");
        }

        _left = Holds(state) is { } name ? (name, state.Frame) : _left;
        _blockedFrom = handsBlocked ? _blockedFrom ?? state.Frame : null;
        _heldUpFrom = heldUp ? _heldUpFrom ?? state.Frame : null;
        return null;
    }

    // What the character was stuck in when it started to roll, or nothing.
    private string Describe(CharacterState state, uint shown)
    {
        string blocked = Since(_blockedFrom, state.Frame, "hands blocked");
        string heldUp = Since(_heldUpFrom, state.Frame, "on no ground of the level (in the air, or on something the raid put there)");
        return blocked.Length == 0 && heldUp.Length == 0 ? ""
            : string.Create(CultureInfo.InvariantCulture,
                $"{blocked}{(blocked.Length == 0 || heldUp.Length == 0 ? "" : ", ")}{heldUp} until the roll on frame {state.Frame} at {state.Position}, newest character frame {shown}, last {(_left is { } left ? $"{left.Name} on frame {left.Tick}" : "held by nothing")}");
    }

    private static string Since(uint? from, uint roll, string what) =>
        from is { } first && roll - first >= LeastTicks ? string.Create(CultureInfo.InvariantCulture, $"{what} from frame {first}") : "";

    // The movement other than walking, if any, that holds the character.
    private static string? Holds(CharacterState state) => state switch
    {
        { OnLadder: true } => "ladder",
        { Zipline.LetGo: false } => "zipline",
        { Vaulting: true } => "vault",
        { WallRun: not null } => "wall run",
        { SnapHook.Busy: true } => "snap hook",
        { GrapplingHook.Busy: true } => "grappling hook",
        { Pushed: true } => "knockback",
        { Landing: not null } => "heavy landing",
        { Ram: not null } => "ram",
        { Downed: not null } => "downed",
        { Stance: CharacterStance.Slide } => "slide",
        { Body.Airborne: true } => "fall",
        _ => null,
    };
}
