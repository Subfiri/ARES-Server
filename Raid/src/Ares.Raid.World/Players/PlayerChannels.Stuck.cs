using Ares.Raid.World.Movement;

namespace Ares.Raid.World.Players;

/// <summary>Logs a character its own client kept in a state it had left, once a dodge roll ends that (<see cref="StuckWatch"/>).</summary>
public sealed partial class PlayerChannels
{
    private readonly StuckWatch _stuck = new();

    // Shows the watch the tick the character's movement just simulated. What the raid knows to block the hands is the movement
    // itself (a zipline only until the raider lets go of it), an interaction, an emote, an object in them, a stun, an ARC that
    // holds on and getting up after a revive.
    private void WatchStuck(PlayerMovement movement, bool stunned, bool held, double now)
    {
        bool blocked = _input.Weapon(movement.Frame) is { FireBlocked: true } && (!movement.MoodInput.FireBlocked || movement.Latest.Zipline is { LetGo: true })
            && !stunned && !held && !Carrying && !_member.Seated && !_member.Vitals.IsGettingUp(_raid.WorldSeconds(now)) && !_frames.Interacting && !((IPlayerChannelsContext)this).InteractionRunning && _member.Emote is not { Active: true };
        if (_stuck.Next(movement.Latest, blocked, movement.StandsByReportsOnly, _frames.Frame) is { } stuck)
        {
            _raid.LifeLog.Add(_member.Id, PlayerLifeLog.StuckUntilRoll, _raid.WorldSeconds(now), stuck);
        }
    }
}
