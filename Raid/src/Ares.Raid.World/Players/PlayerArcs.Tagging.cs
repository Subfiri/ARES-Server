using Ares.Common.GameData;
using Ares.Raid.Transport;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Replication;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

// What an ARC is or does on its channel: the tags in its ability system's tag counts, and the player it is attached to.
internal sealed partial class PlayerArcs
{
    // Tells the client of the statuses of an ARC that changed since it was told, those that ended and those that began at once.
    private static ArcLink SendTags(IPlayerChannelsContext player, ReliableSender sender, WorldArc arc, ArcLink link, double now)
    {
        ArcStatuses statuses = player.Raid.Arcs.Statuses(arc, now);
        if (statuses == link.StatusesShown)
        {
            return link;
        }

        GameplayTagTable table = player.Raid.GameData.Data.GameplayTags;
        NetGameplayTag[] removed = Tags(link.StatusesShown & ~statuses);
        NetGameplayTag[] added = Tags(statuses & ~link.StatusesShown);
        ArcLink told = link with { StatusesShown = statuses };
        if (removed.Length + added.Length == 0)
        {
            return told;
        }

        ActorContentBlock block = WorldArcs.TagChangeContent(removed, added);
        sender.Queue(Bunches.Actor(link.Channel, new StableSubobjectContent(arc.AbilitySystem, block).Write));
        return told;

        NetGameplayTag[] Tags(ArcStatuses changed) => [.. ArcStatusTags.Of(changed).Select(table.Find).OfType<NetGameplayTag>()];
    }

    // Attaches the ARC to the character it holds on to, once the client has that character, and takes it off when it let go.
    private static ArcLink SendHold(IPlayerChannelsContext player, ReliableSender sender, WorldArc arc, ArcLink link, double now)
    {
        ArcHold? hold = HoldOf(player, arc);
        if (hold == link.HoldShown)
        {
            return link;
        }

        sender.Queue(player.Raid.Arcs.HoldBunch(arc, link.Channel, hold, player.Raid.WorldSeconds(now)));
        return link with { HoldShown = hold };
    }

    private static ArcHold? HoldOf(IPlayerChannelsContext player, WorldArc arc)
    {
        if (player.Raid.Arcs.HeldBy(arc) is not (not 0 and var target) || player.Raid.PlayerOf(target) is not { } held || held.Grabs.PlaceOf(arc.Index) is not { } place)
        {
            return null;
        }

        if (held.Id == player.Member.Id)
        {
            // One who reconnects while held gets their character after the ARCs.
            return player.Mapped(player.Player.Pawn) ? new ArcHold(player.Player.Pawn, place, 0) : null;
        }

        return player.CharacterOpening(held.Id) is { } opening && player.Raid.State.FindPlayer(held.Id) is { } shown ? new ArcHold(shown.Pawn, place, opening) : null;
    }
}
