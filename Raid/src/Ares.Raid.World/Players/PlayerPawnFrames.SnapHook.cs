using Ares.Raid.World.Collision;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Movement;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Players;

/// <summary>When a thrown Snap Hook stops holding the character's frames back although its client has not said it is done with it.</summary>
internal sealed partial class PlayerPawnFrames
{
    // Ticks without a hook after which its throw is over.
    private const uint HookDoneTicks = 15;

    // Most world units a character gets in a tick on foot; a pull is faster but for its end.
    private const double FastestStepOnFoot = 25;

    // Ticks until a hook that hits nothing is back.
    private static readonly uint s_hookFlightTicks = SimulationUnits.Frames(SnapHookParameters.ExtendSeconds + SnapHookParameters.PullbackSeconds);

    // A client only says that it is done with its hook once it may throw the next one, which it may not while its inventory is
    // open: no frame would show it what it moves there. The throw is over once its flight had the time to end and the simulation
    // has had no hook for a while, in which the client's reports show no pull that the simulation missed.
    private void FinishSnapHook(RaidPlayer member, InputHistory input, uint frame)
    {
        if (member.Weapons.HookThrownAt is not { } thrown || frame < thrown + s_hookFlightTicks + HookDoneTicks)
        {
            return;
        }

        uint first = frame - HookDoneTicks + 1;
        for (uint tick = first; tick <= frame; tick++)
        {
            if (Movement?.State(tick) is not { SnapHook.Busy: false } || input.Position(tick) is not { } before || input.Position(tick + 1) is not { } after
                || (Double3.From(after) - Double3.From(before)).Length() > FastestStepOnFoot)
            {
                return;
            }
        }

        member.Weapons.FinishHook(first);
    }
}
