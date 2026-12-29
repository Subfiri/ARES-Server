using Ares.Raid.World.Enemies;
using Ares.Raid.World.Movement;

namespace Ares.Raid.World.Players;

/// <summary>
/// What a player's ram (<see cref="RamMovement"/>) does to the raider or ARC it ran into: it pushes them once, without any
/// damage. An ARC turns on whoever rammed it.
/// </summary>
public sealed partial class PlayerChannels
{
    // First tick of the latest ram that pushed something.
    private uint? _pushedBy;

    private void ServiceRam(double now)
    {
        if (_frames.Movement?.Latest is not { Ram: { Impact: { } impact } ram } character || ram.StartFrame == _pushedBy)
        {
            return;
        }

        _pushedBy = ram.StartFrame;
        if (impact.Arc is not { } index)
        {
            if (_raid.PlayerOf(impact.Player) is { } rammed && _raid.CanHinder(_member.Id, rammed))
            {
                rammed.Shove(new Push(_raid.GameData.BullRush.Raider.Of(ram.Weak), impact.Direction));
            }

            return;
        }

        WorldArc arc = _raid.Arcs.All[index];
        _raid.Arcs.ApplyBulletHit(arc, impact.Point, impact.Direction, _raid.GameData.BullRush.Arc.Of(ram.Weak));
        if (!_member.Vanished)
        {
            _raid.Arcs.Provoke(arc, _raid.State.FindPlayer(_member.Id)?.AiTarget ?? 0, character.Position, now);
        }
    }
}
