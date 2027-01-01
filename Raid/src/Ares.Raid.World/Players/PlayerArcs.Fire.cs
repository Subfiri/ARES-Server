using Ares.Raid.Transport;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Players;

// An ARC's weapon fire on its channel: the calls on its capability service, in the order the ARC made them.
internal sealed partial class PlayerArcs
{
    // Seconds between two steps of a client's ARC weapons (UPioneerConstructableCapabilityService.TickFrequency, 33 Hz).
    private const double WeaponStepSeconds = 0.03;

    // The calls on the ARC's components the client lacks, as reliable bunches, one per moment of fire with its calls in order.
    // A call that names a target waits until the client can resolve it; the service itself was named while the channel
    // opened. What follows a start waits for the client's next step: a start resets the weapon at the step after the one it
    // came in, which would undo a wind-up that came along with it, and with it the laser. The attacks and the stun that ran
    // when the channel opened go first. Shots go as bullet effects (ServiceShots) and are passed over here.
    private ArcLink SendFire(IPlayerChannelsContext player, ReliableSender sender, WorldArc arc, ArcLink link, double now)
    {
        if (now - link.StartSentAt < WeaponStepSeconds)
        {
            return link;
        }

        if (link.Running.Count > 0)
        {
            ArcFireMessage[] starts = [.. link.Running.Where(IsStart)];
            if (starts.Length > 0)
            {
                if (!TargetsNamed(player, sender, starts))
                {
                    return link;
                }

                sender.Queue(player.Raid.Arcs.CallBunch(arc, link.Channel, starts));
                return link with { Running = [.. link.Running.Where(message => !IsStart(message))], StartSentAt = now };
            }

            sender.Queue(player.Raid.Arcs.CallBunch(arc, link.Channel, link.Running));
            link = link with { Running = [] };
        }

        ArcFireLog log = player.Raid.Arcs.FireLog(arc);
        if (link.FireCursor >= log.End)
        {
            return link;
        }

        ArcFireMessage[] pending = [.. log.Since(link.FireCursor)];
        // Messages the log dropped before the client took them are skipped.
        long cursor = log.End - pending.Length;
        int index = 0;
        while (index < pending.Length)
        {
            double time = pending[index].Time;
            int end = index;
            while (end < pending.Length && pending[end].Time.Equals(time))
            {
                end++;
            }

            ArcFireMessage[] calls = [.. pending[index..end].Where(WorldArcs.IsCall)];
            if (calls.Length > 0)
            {
                if (!TargetsNamed(player, sender, calls))
                {
                    break;
                }

                sender.Queue(player.Raid.Arcs.CallBunch(arc, link.Channel, calls));
            }

            cursor += end - index;
            index = end;
            if (calls.Any(IsStart))
            {
                return link with { FireCursor = cursor, StartSentAt = now };
            }
        }

        return link with { FireCursor = cursor };
    }

    private static bool IsStart(ArcFireMessage message) => message is ArcCapabilityEventMessage { Event.Type: CapabilityEventType.Start };

    // Whether the client can resolve every target the calls name; the names it lacks are all queued.
    private bool TargetsNamed(IPlayerChannelsContext player, ReliableSender sender, IReadOnlyList<ArcFireMessage> calls) =>
        calls.OfType<ArcCapabilityEventMessage>().Aggregate(true, (all, call) => all & TargetNamed(player, sender, call.Event.Target));
}
