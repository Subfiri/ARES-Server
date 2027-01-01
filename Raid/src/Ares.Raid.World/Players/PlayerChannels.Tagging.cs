using Ares.Raid.Transport;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

/// <summary>A Tracker Rounds mark recorded by a shooter for replication on its <c>TaggingComponent</c>.</summary>
internal readonly record struct ShooterTag(ulong NetGuid, long VictimPlayerId, WorldArc? Arc, Vector3D Offset, Vector3D Location, double TtlSeconds, double ExpiresAt, long Sequence);

/// <summary>
/// Tracker Rounds marks sent to the shooter's own <c>TaggingComponent</c>: <c>Client_AddTag</c> (reliable) on hit and
/// <c>Client_UpdateLocation</c> (unreliable) about every 0.7 s for targets the shooter's client does not have mapped.
/// </summary>
public sealed partial class PlayerChannels
{
    private const double TagLocationIntervalSeconds = 0.7;

    private ReliableKey? _taggingKey;
    private Dictionary<ulong, (long Sequence, double LastSentAt)> _tagsSent = [];

    private void ServiceTagging(ReliableSender sender, double now)
    {
        if (!_member.HasShooterTags && _tagsSent.Count == 0)
        {
            return;
        }

        if (!_abilitiesGranted)
        {
            return;
        }

        if (_taggingKey is not { } naming)
        {
            (ObjectExports exports, ulong root) = _raid.State.TaggingExports(_player);
            _taggingKey = sender.Queue(Bunches.Exports(exports, [root]));
            return;
        }

        if (sender.Pending(naming))
        {
            return;
        }

        double worldNow = _raid.WorldSeconds(now);
        IReadOnlyList<ShooterTag> active = _member.ActiveShooterTags(worldNow);
        HashSet<ulong> seen = [];
        foreach (ShooterTag tag in active)
        {
            seen.Add(tag.NetGuid);
            Vector3D location = tag.Arc is { } arc
                ? _raid.Arcs.ShownPose(arc).Location
                : tag.VictimPlayerId != 0 && _raid.Player(tag.VictimPlayerId)?.Motion?.Motion.Position is { } pos
                    ? pos
                    : tag.Location;
            bool mapped = tag.Arc is { } mappedArc
                ? _families.Of<PlayerArcs>().Has(mappedArc.Index)
                : _mapped.Contains(tag.NetGuid);

            if (!_tagsSent.TryGetValue(tag.NetGuid, out (long Sequence, double LastSentAt) sent) || sent.Sequence != tag.Sequence)
            {
                ulong actor = mapped ? tag.NetGuid : 0UL;
                double remainingTtl = Math.Min(tag.TtlSeconds, Math.Max(0, tag.ExpiresAt - worldNow));
                sender.Queue(Bunches.Actor(ChannelLayout.Pawn, _raid.State.AddTag(_player, tag.NetGuid, actor, tag.Offset, remainingTtl, location).Write));
                _tagsSent[tag.NetGuid] = (tag.Sequence, worldNow);
            }
            else if (!mapped && worldNow - sent.LastSentAt >= TagLocationIntervalSeconds)
            {
                sender.QueueUnreliable(Bunches.Actor(ChannelLayout.Pawn, _raid.State.UpdateTagLocation(_player, tag.NetGuid, location).Write), UnreliableContent.CharacterFrame);
                _tagsSent[tag.NetGuid] = (tag.Sequence, worldNow);
            }
        }

        foreach (ulong stale in _tagsSent.Keys.Where(id => !seen.Contains(id)).ToList())
        {
            _tagsSent.Remove(stale);
        }
    }
}
