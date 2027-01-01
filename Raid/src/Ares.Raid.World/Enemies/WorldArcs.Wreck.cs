using System.Globalization;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Enemies;

/// <summary>
/// The wrecks of the raid's dead ARCs as their clients receive them: a death bunch that clears the ARC's owner and
/// controller, carries the frame with its killing entry and wreck piece, and creates a search interaction
/// (<see cref="Arcs.PartInteractionName"/>) where each searched part is, which then follows that part while it moves.
/// </summary>
public sealed partial class WorldArcs
{
    /// <summary>Whether an ARC is dead: a wreck.</summary>
    /// <param name="arc">The ARC.</param>
    public bool IsWreck(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return _motions[arc.Index].Health?.Life == ArcLife.Dead;
    }

    /// <summary>Whether an ARC is a wreck that has come to rest (or one that cannot move).</summary>
    /// <param name="arc">The ARC.</param>
    public bool WreckAtRest(WorldArc arc) => IsWreck(arc) && _motions[arc.Index] is { Hit: not { AtRest: false }, Ground: not { AtRest: false } };

    /// <summary>Whether an ARC is a wreck at rest whose loose parts lie still too.</summary>
    /// <param name="arc">The ARC.</param>
    public bool WreckAndPartsAtRest(WorldArc arc) => WreckAtRest(arc) && _motions[arc.Index].Pieces is not { Moving: true };

    /// <summary>Lets the wrecks, the parts that came off ARCs, the sleeping balls and the crawling ARCs fall that were on placed bodies that are gone.</summary>
    /// <param name="gone">The bodies (<see cref="Collision.DoorCollision.TakeGone"/>).</param>
    /// <param name="now">Raid clock, in seconds.</param>
    public void DropFrom(IReadOnlyList<int> gone, double now)
    {
        ArgumentNullException.ThrowIfNull(gone);
        foreach ((WorldArc arc, ArcMotion motion) in _arcs.Zip(_motions))
        {
            if (arc.Destroyed)
            {
                continue;
            }

            bool falls = motion.Hit?.DropFrom(gone) == true;
            falls |= motion.Ground?.DropFrom(gone, now) == true;
            falls |= motion.Pieces?.DropFrom(gone, now) == true;
            motion.WreckSettled &= !falls;
        }
    }

    /// <summary>
    /// The blackboard state an ARC's channel opens with: its state, but for a wreck its damage table as it was just before
    /// its death and only the parts broken off before as debris, so that the death following the open carries the killing entry and the wreck piece as a
    /// first death does. One that lost a thruster opens as it was before that (<see cref="ArcHealth.BeforeThrusterLoss"/>):
    /// the client starts the flame of every thruster when it gets an ARC and stops one only when it sees that thruster break,
    /// which the next frame shows it.
    /// </summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The slots by index.</returns>
    public IReadOnlyDictionary<int, PendulumSlot> OpenState(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        ArcMotion motion = _motions[arc.Index];
        if (motion.Health is { Life: ArcLife.Dead } health)
        {
            return ArcFrames.State(arc.Class.Blackboard, ShownPose(arc), AiState(arc), motion.CombatRecord, health.TableBeforeDeath, health.DebrisBeforeDeath,
                own: OwnSlots(arc, partsRemoved: false));
        }

        return motion.Health?.BeforeThrusterLoss is { } before
            ? ArcFrames.State(arc.Class.Blackboard, ShownPose(arc), AiState(arc), motion.CombatRecord, before.Table, before.Debris, TurretAim(arc), OwnSlots(arc))
            : State(arc);
    }

    /// <summary>Where an ARC's wreck is: its piece's location, else the ARC's.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The location.</returns>
    public Vector3D WreckLocation(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return _motions[arc.Index].Health?.Wreck?.Location ?? Pose(arc).Location;
    }

    /// <summary>Where a searched part of an ARC's wreck is.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="index">Which of its searched parts.</param>
    /// <returns>
    /// The middle of the part, on the wreck or wherever it fell when it came off, or the wreck's location for a part the server
    /// does not know apart from it. A client puts the prompt of a large part where that is nearest to the player, so they may stand at either end
    /// of it.
    /// </returns>
    public Vector3D WreckLocation(WorldArc arc, int index)
    {
        ArgumentNullException.ThrowIfNull(arc);
        ArcMotion motion = _motions[arc.Index];
        int part = SearchedPartId(arc, index);
        return GiantPartMiddle(arc, motion, part) ?? motion.Pieces?.Middle(part) ?? MiddleOnWreck(arc, motion, part) ?? WreckLocation(arc);
    }

    /// <summary>
    /// Where a searched part of an ARC's wreck is searched, in the part's own axes: while a character searches it, its client
    /// walks it to there.
    /// </summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="index">Which of its searched parts.</param>
    /// <returns>The middle of the part; null for the parts of a giant that walked, those that came off included.</returns>
    public Vector3D? WreckSearchPoint(WorldArc arc, int index)
    {
        ArgumentNullException.ThrowIfNull(arc);
        ArcMotion motion = _motions[arc.Index];
        int part = SearchedPartId(arc, index);
        if (GiantPartMiddle(arc, motion, part) is not null)
        {
            return null;
        }

        bool apart = (motion.Pieces?.Middle(part) ?? MiddleOnWreck(arc, motion, part)) is not null;
        ArcPieceBody? body = apart ? arc.Class.Pieces.First(piece => piece.PartId == part).Body : arc.Class.WreckBody;
        return body?.Center ?? default(Vector3D);
    }

    // The middle of one of the several searched parts of a giant that walks, on it or fallen off; null for any other ARC.
    private static Vector3D? GiantPartMiddle(WorldArc arc, ArcMotion motion, int part) => arc.Class.OtherSearchedParts.Count > 0 ? motion.Ground?.PartMiddle(part) : null;

    // The middle of a part that stays on the wreck unless it was broken off before; null for any other.
    private static Vector3D? MiddleOnWreck(WorldArc arc, ArcMotion motion, int part)
    {
        if (motion.Health?.Wreck is not { } wreck || arc.Class.Pieces.FirstOrDefault(piece => piece.PartId == part && !piece.WithWreck)?.Body is not { } body)
        {
            return null;
        }

        (double x, double y, double z, double w) = PendulumRotations.Components(wreck.Rotation, ArcDebrisEntry.RotationField);
        return ArcFallingPiece.Seat(body, wreck.Location, new Quaternion(x, y, z, w)).Middle.ToVector3D();
    }

    /// <summary>Where a part of an ARC is.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="partId">The part.</param>
    /// <returns>The location: the ARC's own when the raid does not know the part's apart from it.</returns>
    public Vector3D PartPlace(WorldArc arc, int partId)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return _motions[arc.Index].Ground?.PartLocation(partId) ?? Pose(arc).Location;
    }

    /// <summary>Kills an ARC on an operator's command (see <see cref="Break"/> of its frame).</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>False when it takes no damage or is dead already.</returns>
    public bool Kill(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return _motions[arc.Index].Health is { } health && Break(arc, health.Model.FramePartId.ToString(CultureInfo.InvariantCulture)) is not null;
    }

    /// <summary>
    /// Names search interactions of an ARC's parts, and its item container when they can be searched; the client creates the
    /// interactions itself, when the ARC dies or the part breaks.
    /// </summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="parts">Which of its searched parts, or null for all.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch WreckExportBunch(WorldArc arc, IReadOnlyList<int>? parts = null)
    {
        ArgumentNullException.ThrowIfNull(arc);
        uint checksum = _replication.Catalog.Class(Arcs.PartInteractionClass).Checksum;
        parts ??= [.. Enumerable.Range(0, SearchedParts(arc))];
        ulong[] interactions = [.. parts.Select(arc.PartInteraction)];
        ObjectExport[] exports = [new DynamicActorExport(arc.Guid), .. parts.Select(index => new StableSubobjectExport(arc.PartInteraction(index), arc.Guid, InteractionName(arc, index), checksum))];
        return Searchable(arc)
            ? Bunches.Exports(new ObjectExports([.. exports, new StableSubobjectExport(arc.ItemContainer, arc.Guid, ArcItemContainer.ComponentName, 0)]), [.. interactions, arc.ItemContainer])
            : Bunches.Exports(new ObjectExports(exports), interactions);
    }

    /// <summary>
    /// The death of an ARC on its channel, in one reliable bunch: its owner and controller cleared with its blackboard
    /// frame, and the search interaction of each searched part where that is, as its search stands (idle by default), its
    /// prompt on the ARC's own style of the part.
    /// </summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="frame">Its blackboard frame (<see cref="Frame"/>), which carries the killing entry and the wreck piece.</param>
    /// <param name="views">
    /// What the search interaction of each searched part shows, null for one that the client has or that is gone; null for a wreck nobody searched.
    /// </param>
    /// <returns>The bunch.</returns>
    public ChannelBunch DeathBunch(WorldArc arc, int channel, ActorContentBlock frame, IReadOnlyList<ArcWreckView?>? views = null)
    {
        ArgumentNullException.ThrowIfNull(arc);
        ArgumentNullException.ThrowIfNull(frame);
        Dictionary<ulong, string> objects = new() { [arc.Guid] = Arcs.ActorClass };
        ActorContentBlock actor = WorldState.Merge(_replication.Encode(Arcs.ActorClass, new Dictionary<string, object?>
        {
            [PropertyNames.Owner] = 0UL,
            [PropertyNames.Controller] = 0UL,
        }, objects), frame);
        return Bunches.Actor(channel, writer =>
        {
            actor.Write(writer);
            if (WreckSearchable(arc))
            {
                WriteSearches(writer, arc, views ?? [.. Enumerable.Repeat<ArcWreckView?>(ArcWreckView.Untouched, SearchedParts(arc))]);
            }
        });
    }

    /// <summary>
    /// Parts that broke off an ARC that lives on, in one reliable bunch: its blackboard frame, in which the client sees them
    /// break and creates their search interactions, and these where the parts are (as in <see cref="DeathBunch"/>).
    /// </summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="frame">Its blackboard frame (<see cref="Frame"/>).</param>
    /// <param name="views">What the search interaction of each searched part shows, null for one that stays as it is.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch LostPartsBunch(WorldArc arc, int channel, ActorContentBlock frame, IReadOnlyList<ArcWreckView?> views)
    {
        ArgumentNullException.ThrowIfNull(arc);
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(views);
        return Bunches.Actor(channel, writer =>
        {
            frame.Write(writer);
            WriteSearches(writer, arc, views);
        });
    }

    /// <summary>Moves search interactions to where their parts are now.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="parts">Which of its searched parts.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch WreckLocationBunch(WorldArc arc, int channel, IReadOnlyList<int> parts)
    {
        ArgumentNullException.ThrowIfNull(arc);
        ArgumentNullException.ThrowIfNull(parts);
        return Bunches.Actor(channel, writer =>
        {
            foreach (int index in parts)
            {
                new StableSubobjectContent(arc.PartInteraction(index), _replication.Encode(Arcs.PartInteractionClass, new Dictionary<string, object?>
                {
                    [PropertyNames.RelativeLocation] = WreckLocation(arc, index),
                })).Write(writer);
            }
        });
    }

    // The search interactions of an ARC's parts, each where its part is, its prompt on the ARC's own style of the part.
    private void WriteSearches(BitWriter writer, WorldArc arc, IReadOnlyList<ArcWreckView?> views)
    {
        Dictionary<ulong, string> objects = new() { [arc.Guid] = Arcs.ActorClass };
        for (int index = 0; index < views.Count; index++)
        {
            if (views[index] is not { } view)
            {
                continue;
            }

            Dictionary<string, object?> search = SearchValues(view);
            search[PropertyNames.RelativeLocation] = WreckLocation(arc, index);
            search[PropertyNames.ProxyPromptComponentOrStyle] = ComponentOrStyle.Style(arc.Guid, checked((ushort)SearchedPartId(arc, index)));
            new StableSubobjectContent(arc.PartInteraction(index), _replication.Encode(Arcs.PartInteractionClass, search, objects)).Write(writer);
        }
    }

    private string InteractionName(WorldArc arc, int index) =>
        arc.Class.SearchedPart is { } part
        ? Arcs.PartInteractionName(arc.Class, arc.Class.OtherSearchedKinds.GetValueOrDefault(SearchedPartId(arc, index), part.Kind), SearchedPartId(arc, index))
        : Arcs.PartInteractionName(arc.Class, Arcs.FramePartKind, _motions[arc.Index].Health?.Model.FramePartId ?? 0);
}
