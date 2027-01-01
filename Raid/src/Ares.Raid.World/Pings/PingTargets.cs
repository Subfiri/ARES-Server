using System.Numerics;
using Ares.Common.Maps;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pings;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Pings;

/// <summary>Something of the raid a ping can be on. At most one of its members is set; with none it is something that does not move.</summary>
/// <param name="Class">Path of its class, or null when it has none that pings know.</param>
/// <param name="Place">Where it was when it was pinged.</param>
/// <param name="Rotation">Its rotation then.</param>
public sealed record PingTarget(string? Class, Vector3D Place, Rotator Rotation)
{
    /// <summary>The ARC.</summary>
    public WorldArc? Arc { get; init; }

    /// <summary>The ARC's part that was pinged, when the client named one the ARC has.</summary>
    public ushort? Part { get; init; }

    /// <summary>User id of the player whose character it is.</summary>
    public long? Player { get; init; }

    /// <summary>Index of the item lying in the raid.</summary>
    public int? Pickup { get; init; }
}

/// <summary>Finds what clients ping among the raid's objects, and where it is.</summary>
/// <param name="raid">The raid.</param>
internal sealed class PingTargets(RaidWorld raid)
{
    // How far a component of an object may be from the object itself: a view that passes farther away was not on it.
    private const double ObjectReach = 1500;

    // How far a player sees what they ping without the raid knowing the object.
    private const double ViewReach = 200000;

    // The client gives a marker on the map the height of the map's plane; the ground is looked for from above every roof down.
    private const double GroundAbove = 30000;
    private const double GroundReach = 60000;

    /// <summary>The object a client names. One it does not have counts as unknown, so that nobody finds what is in the raid by trying ids.</summary>
    /// <param name="asker">The client.</param>
    /// <param name="anchor">What the client names, or null.</param>
    /// <returns>The object, or null for one the raid does not know as more than a part of the map.</returns>
    public PingTarget? Find(IPlayerChannelsContext asker, PingAnchor? anchor)
    {
        if (anchor is null)
        {
            return null;
        }

        ulong guid = anchor.Object.NearestGuid;
        if (guid != 0 && Moving(asker, guid, anchor.Part) is { } moving)
        {
            return moving;
        }

        if (guid != 0 && raid.Loot.Containers.FirstOrDefault(container => container.Guid == guid || container.Components.Contains(guid)) is { } loot && asker.HasLoot(loot.Index))
        {
            return new PingTarget(loot.Class.Container.Class, loot.Location, loot.Rotation);
        }

        if (guid != 0 && raid.Doors.Doors.FirstOrDefault(door => door.Guid == guid) is { } found)
        {
            return raid.Doors.PlaceOf(found.Buttons[0]) is { } place ? new PingTarget(GameNames.DoorClass, place, default) : null;
        }

        if (raid.Hatches.Hatches.FirstOrDefault(candidate => NamesHatch(anchor.Object, candidate)) is { } hatch)
        {
            return new PingTarget(null, hatch.Placement.Location, hatch.Placement.Rotation);
        }

        if (raid.Extraction.Points.FirstOrDefault(point => Names(anchor.Object, point)) is { } extraction)
        {
            return new PingTarget(null, extraction.Placement.Location, extraction.Placement.Rotation);
        }

        if (raid.MultiProbes.Consoles.FirstOrDefault(console => NamesConsole(anchor.Object, console)) is { } console)
        {
            return new PingTarget(null, console.Placement.Location, default);
        }

        return MultiProbeCapsule(anchor.Object);
    }

    /// <summary>Where a new ping is in the world.</summary>
    /// <param name="request">The client's ping.</param>
    /// <param name="target">What it is on.</param>
    /// <param name="view">What the client looks at.</param>
    /// <returns>The place, or null when it cannot be told or is outside the world.</returns>
    public Vector3D? PlaceOf(NewPingRequest request, PingTarget? target, CameraView? view)
    {
        Vector3D? place = request.Space == PingSpace.World ? request.Location
            : target is null ? Seen(view)
            : Relative(request, target, view);
        return place is { } inside && Math.Abs(inside.X) <= PawnBlackboard.PositionRange && Math.Abs(inside.Y) <= PawnBlackboard.PositionRange
            && Math.Abs(inside.Z) <= PawnBlackboard.PositionRange ? place : null;
    }

    /// <summary>The ground at a place of the map.</summary>
    /// <param name="place">The place; its height counts only where the ground is not known.</param>
    /// <returns>The place on the ground, or null outside the world.</returns>
    public Vector3D? Ground(Vector3D place) =>
        Math.Abs(place.X) > PawnBlackboard.PositionRange || Math.Abs(place.Y) > PawnBlackboard.PositionRange || Math.Abs(place.Z) > PawnBlackboard.PositionRange
            ? null
            : raid.Collision?.GroundHeight(place.X, place.Y, place.Z + GroundAbove, GroundReach, CollisionChannelMask.Of(CollisionChannel.Visibility)) is { } ground
                ? place with { Z = ground }
                : place;

    /// <summary>Where a ping that follows its target is now.</summary>
    /// <param name="look">The ping.</param>
    /// <param name="target">Its target.</param>
    /// <returns>The place, or null when the target is not there any more.</returns>
    public Vector3D? Now(PingLook look, PingTarget target) => target switch
    {
        { Arc: { } arc } when !Gone(target, look.Part) => look.FollowsPlace
            ? Above(raid.Arcs.Pose(arc).Location, look.VerticalOffset)
            : (Double3.From(look.Position) + Double3.From(raid.Arcs.Pose(arc).Location) - Double3.From(target.Place)).ToVector3D(),
        { Player: { } id } => PlaceOn(id),
        { Pickup: { } pickup } => raid.Pickups.All[pickup].Location,
        _ => null,
    };

    /// <summary>Where a ping on a character is: over the head of one who is up, lower over one who is down or dead.</summary>
    /// <param name="player">The character's player.</param>
    /// <returns>The place, or null while the raid does not know where the character is.</returns>
    public Vector3D? PlaceOn(long player) =>
        raid.Player(player) is { Motion: { } motion } character ? Above(motion.Motion.Position, HeightOver(character.Vitals.Status)) : null;

    /// <summary>Whether what a ping was on is not there any more; a wreck is not the ARC it was.</summary>
    /// <param name="target">The target.</param>
    /// <param name="part">The ARC's part the ping is on.</param>
    /// <returns>True when its ping goes.</returns>
    public bool Gone(PingTarget target, ushort part) => target switch
    {
        { Arc: { } arc } => raid.Arcs.All[arc.Index].Destroyed || raid.Arcs.IsWreck(arc) || raid.Arcs.Health(arc)?.IsBroken(part) == true,
        { Player: { } id } => raid.Player(id) is not { Departed: false, Vanished: false } player || player is { Left: true, LeavesBody: false },
        { Pickup: { } pickup } => raid.Pickups.All[pickup] is { Destroyed: true } or { PickedUpBy: not null },
        _ => false,
    };

    // How high above a character's feet its ping is.
    private static double HeightOver(PlayerStateStatus status)
    {
        double middle = PlayerStartCapsule.Group.HalfHeight;
        return status switch
        {
            PlayerStateStatus.Dbno => middle + 50,
            PlayerStateStatus.Dead => (middle / 2) + 30,
            _ => (2 * middle) + 10,
        };
    }

    private static Vector3D Above(Vector3D place, double height) => place with { Z = place.Z + height };

    // The map's own objects reach the raid by name when the client was given no id for them.
    private static bool Names(NetObjectReference reference, ExtractionPoint point)
    {
        for (NetObjectReference? named = reference; named is not null; named = named.Outer)
        {
            if (named.ByPath ? named.Path == point.Name : named.Guid == point.Guid || point.ButtonIndex(named.Guid) >= 0)
            {
                return true;
            }
        }

        return false;
    }

    // A MultiProbe extraction console reaches the raid by its actor or summon component id, or by its actor path.
    internal static bool NamesConsole(NetObjectReference reference, MultiProbeConsole console)
    {
        for (NetObjectReference? named = reference; named is not null; named = named.Outer)
        {
            if (named.ByPath ? named.Path == console.Placement.Actor : named.Guid == console.Guid || named.Guid == console.Summon)
            {
                return true;
            }
        }

        return false;
    }

    // A spawned MultiProbe extraction capsule reaches the raid by its actor or interaction component id.
    private PingTarget? MultiProbeCapsule(NetObjectReference reference)
    {
        for (int point = 0; point < raid.MultiProbeStates.Count; point++)
        {
            for (int place = 0; place < MultiProbeStates.CapsulesPerPoint; place++)
            {
                if (raid.MultiProbeStates.Capsule(point, place) is { } capsule && NamesCapsule(reference, capsule))
                {
                    return new PingTarget(null, capsule.Spot.Location, capsule.Spot.Rotation);
                }
            }
        }

        return null;
    }

    internal static bool NamesCapsule(NetObjectReference reference, MultiProbeCapsule capsule)
    {
        for (NetObjectReference? named = reference; named is not null; named = named.Outer)
        {
            if (!named.ByPath && MultiProbeCatalog.Owns(capsule.Number, named.Guid))
            {
                return true;
            }
        }

        return false;
    }

    // A raider hatch reaches the raid by its actor or component id, or for a placed hatch by its actor path.
    private static bool NamesHatch(NetObjectReference reference, Hatch hatch)
    {
        for (NetObjectReference? named = reference; named is not null; named = named.Outer)
        {
            if (named.ByPath
                ? hatch.Cell is not null && named.Path == hatch.Placement.Actor
                : named.Guid == hatch.Guid || named.Guid == hatch.Unlock || named.Guid == hatch.Mesh || named.Guid == hatch.Extraction)
            {
                return true;
            }
        }

        return false;
    }

    private PingTarget? Moving(IPlayerChannelsContext asker, ulong guid, ushort? part)
    {
        if (raid.Arcs.All.FirstOrDefault(candidate => candidate.Guid == guid && !candidate.Destroyed) is { } arc && asker.HasArc(arc.Index))
        {
            ArcPose pose = raid.Arcs.Pose(arc);
            return new PingTarget(arc.Class.Class.Class, pose.Location, new Rotator(double.RadiansToDegrees(pose.Pitch), double.RadiansToDegrees(pose.Yaw), double.RadiansToDegrees(pose.Roll)))
            {
                Arc = arc,
                Part = part < raid.Arcs.Health(arc)?.Model.Parts.Count ? part : null,
            };
        }

        if (raid.Players.FirstOrDefault(player => raid.State.FindPlayer(player.Id)?.Pawn == guid) is not { Vanished: false, Motion: { } motion } character
            || (character.Id != asker.Member.Id && asker.CharacterOpening(character.Id) is null))
        {
            return raid.Pickups.All.FirstOrDefault(pickup => guid == pickup.Guid || guid == pickup.Interaction || guid == pickup.RootCollider) is { Destroyed: false, PickedUpBy: null } item && asker.HasPickup(item.Index)
                ? new PingTarget(null, item.Location, item.Rotation) { Pickup = item.Index }
                : null;
        }

        string classPath = character.Vitals.Status == PlayerStateStatus.Dead ? GameNames.DeadRaiderClass : raid.State.PawnClass;
        return new PingTarget(classPath, motion.Motion.Position, new Rotator(0, double.RadiansToDegrees(motion.Motion.Yaw ?? 0), 0)) { Player = character.Id };
    }

    // A place given relative to a component, whose own place in its object the raid does not know: it is taken for the
    // object's, and what the client looks at corrects it.
    private Vector3D Relative(NewPingRequest request, PingTarget target, CameraView? view)
    {
        Vector3D from = request.Space != PingSpace.Actor && target is { Arc: { } arc, Part: { } part } ? raid.Arcs.PartPlace(arc, part) : target.Place;
        if (request.Location == default)
        {
            return from;
        }

        Double3 near = Double3.From(from) + Double3.From(target.Rotation.Rotate(request.Location));
        if (request.Intent == PingIntent.Pin || view is not { } looks)
        {
            return near.ToVector3D();
        }

        Double3 eye = Double3.From(looks.From);
        Double3 forward = Double3.From(looks.Aim.Rotate(new Vector3D(1, 0, 0)));
        double along = Double3.Dot(near - eye, forward);
        Double3 seen = eye + (forward * along);
        return along > 0 && (seen - near).Length() <= ObjectReach ? seen.ToVector3D() : near.ToVector3D();
    }

    private Vector3D? Seen(CameraView? view)
    {
        if (view is not { } looks || raid.Collision is null)
        {
            return null;
        }

        Vector3 forward = Double3.From(looks.Aim.Rotate(new Vector3D(1, 0, 0))).ToVector3();
        return raid.Collision.Raycast(looks.From, forward, ViewReach, CollisionChannel.Visibility, CollisionComplexity.Complex)?.Point;
    }
}
