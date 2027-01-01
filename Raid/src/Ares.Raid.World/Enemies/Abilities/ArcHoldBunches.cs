using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>Whom an ARC holds on to, as its clients are told.</summary>
/// <param name="Character">Network id of the player's character.</param>
/// <param name="Place">Which of the character's places it hangs on (<see cref="ArcGrabAttachment.AttachedTo"/>).</param>
/// <param name="Opening">Which opening of the character the client has: one closed and opened again has another number.</param>
public readonly record struct ArcHold(ulong Character, int Place, int Opening);

/// <summary>What tells clients that an ARC hangs on a character (<see cref="ArcGrabAttachment"/>).</summary>
internal static class ArcHoldBunches
{
    /// <summary>The name of the component inside its ARC.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The export record.</returns>
    public static StableSubobjectExport Export(WorldArc arc) => new(arc.GrabAttachment, arc.Guid, ArcGrabAttachment.ComponentName, ArcGrabAttachment.ExportChecksum);

    /// <summary>
    /// Attaches the ARC to the character it holds on to, after telling clients where it hangs: from then on they keep it on
    /// the character's body. Without a hold it comes off.
    /// </summary>
    /// <param name="replication">Replication context.</param>
    /// <param name="arc">The ARC.</param>
    /// <param name="channel">The ARC's channel.</param>
    /// <param name="hold">The hold; null once it let go.</param>
    /// <param name="now">World time, in seconds.</param>
    /// <returns>The bunch.</returns>
    public static ChannelBunch Bunch(ReplicationContext replication, WorldArc arc, int channel, ArcHold? hold, double now)
    {
        const string Attachment = PropertyNames.AttachmentReplication;
        if (hold is not { } held)
        {
            return Bunches.Actor(channel, replication.Encode(Arcs.ActorClass, new Dictionary<string, object?> { [$"{Attachment}.{PropertyNames.AttachParent}"] = 0UL }));
        }

        Dictionary<ulong, string> objects = new() { [held.Character] = ClassPaths.PioneerPlayerCharacter };
        StableSubobjectContent place = new(arc.GrabAttachment, replication.Calls(objects).Call(ArcGrabAttachment.ComponentClass, ArcGrabAttachment.Attached,
            ArcGrabAttachment.AttachedTo(now, held.Character, held.Place), RpcDirection.Multicast));
        ActorContentBlock attached = replication.Encode(Arcs.ActorClass, new Dictionary<string, object?>
        {
            [$"{Attachment}.{PropertyNames.AttachParent}"] = held.Character,

            // The client applies the whole attachment; the default scale would be zero.
            [$"{Attachment}.{PropertyNames.RelativeScale3D}"] = Vector3D.One,
        }, objects);
        return Bunches.Actor(channel, writer =>
        {
            place.Write(writer);
            attached.Write(writer);
        });
    }
}
