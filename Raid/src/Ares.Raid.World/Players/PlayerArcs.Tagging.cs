using Ares.Raid.Transport;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Replication;
using Ares.Structs.Game;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

// An ARC's Tracker Rounds mark on its channel: Status.Tagged in its ability system's tag counts.
internal sealed partial class PlayerArcs
{
    private static ArcLink SendTag(IPlayerChannelsContext player, ReliableSender sender, WorldArcs arcs, WorldArc arc, ArcLink link, double now)
    {
        bool tagged = arcs.IsTagged(arc, now);
        if (tagged == link.TagShown)
        {
            return link;
        }

        if (player.Raid.GameData.Data.GameplayTags.Find(GameNames.TaggedTags.Tagged) is not { } tag)
        {
            return link with { TagShown = tagged };
        }

        NetGameplayTag[] removed = tagged ? [] : [tag];
        NetGameplayTag[] added = tagged ? [tag] : [];
        ActorContentBlock block = WorldArcs.TagChangeContent(removed, added);
        sender.Queue(Bunches.Actor(link.Channel, new StableSubobjectContent(arc.AbilitySystem, block).Write));
        return link with { TagShown = tagged };
    }
}
