using System.Numerics;
using Ares.Common.Game.Enemies;
using Ares.Common.Maps;
using Ares.Raid.World.Navigation;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies;

/// <content>Where the ARCs of a call land that come down some way from the one that calls them, toward its target.</content>
public sealed partial class WorldArcs
{
    // How far around where a called ARC is to land open ground is looked for, in centimetres.
    private const double CallPlaceReach = 3000;

    // No called ARC lands nearer to a player than this as seen from above, in centimetres.
    private const double PlayerRoom = 1000;

    // How high above the ground nothing may stand between the middle of a group and where one of it lands, in centimetres.
    private const double ClearHeight = 300;

    // How many places around the middle of a group are tried for each of it: three rings.
    private const int CallPlaces = 19;

    // Where on the ground a call brings its ARCs: below the caller, or some way from there toward the target, on open ground.
    // They come below the caller too when there is none.
    private Vector3D CallPlace(WorldArc caller, double towardTarget, Vector3D targetPlace)
    {
        Vector3D middle = Pose(caller).Location;
        Vector3D below = middle with { Z = Below(middle) ?? targetPlace.Z };
        double distance = double.Hypot(targetPlace.X - middle.X, targetPlace.Y - middle.Y);
        if (towardTarget <= 0 || distance < 1)
        {
            return below;
        }

        double share = towardTarget / distance;
        Vector3D ahead = new(double.Lerp(middle.X, targetPlace.X, share), double.Lerp(middle.Y, targetPlace.Y, share), below.Z);
        if (PathsOf(caller.Class) is not { } paths)
        {
            return ahead with { Z = Below(ahead with { Z = middle.Z }) ?? below.Z };
        }

        if (OpenGround(paths, ahead) is not { } open)
        {
            return below;
        }

        // The ground of a giant is only about as high as the real one, that of the smallest nearly exactly.
        return GroundPaths?.GetValueOrDefault(GroundAgents.ExtraSmall)?.Nearest(open, PlayerRoom) ?? open;
    }

    // Where one ARC of a group lands: at its own place around the middle, or else at the next one that is free. When none is, it
    // may share the middle, or land where the caller is; null when there are players at both.
    private Vector3D? ClearPlace(ArcClass arc, IArcMovement movement, ArcArrivalProfile arrival, Func<int, Vector3D> placeOf, int index, Vector3D callerGround,
        List<Vector3D> taken)
    {
        Vector3D middle = placeOf(0);
        for (int tried = 0; tried < CallPlaces; tried++)
        {
            if (Landing(arc, movement, arrival, placeOf(index + tried), middle) is not { } place || taken.Exists(other => LevelDistance(other, place) < arrival.Spacing / 2))
            {
                continue;
            }

            taken.Add(place);
            return place;
        }

        return Landing(arc, movement, arrival, middle, middle) ?? Landing(arc, movement, arrival, callerGround, callerGround);
    }

    // Where an ARC lands that is to come down at a place on the ground: on ground it can walk away from, with nothing between there
    // and the middle of its group, neither a wall nor a hill, and no player near. Null when it cannot.
    private Vector3D? Landing(ArcClass arc, IArcMovement movement, ArcArrivalProfile arrival, Vector3D place, Vector3D middle)
    {
        Vector3D ground = place;
        if (movement.GroundHeight is not null && PathsOf(arc) is { } paths)
        {
            if (OpenGround(paths, place) is not { } open)
            {
                return null;
            }

            ground = open;
        }

        Vector3D above = ground with { Z = ground.Z + ClearHeight };
        if (IsBlocked(middle with { Z = middle.Z + ClearHeight }, above) || LocatePlayers().Any(player => LevelDistance(player, ground) < PlayerRoom))
        {
            return null;
        }

        return LandingPlace(movement, above, arrival.Height, Collision);
    }

    // The place nearest a point on ground large enough to walk around on, or null when there is none near.
    private static Vector3D? OpenGround(IGroundPaths paths, Vector3D point) =>
        paths.Nearest(point, CallPlaceReach) is { } near && paths.Spot(near, CallPlaceReach, null) is { } spot && paths.IsRoomy(spot.Piece) ? near : null;

    private bool IsBlocked(Vector3D from, Vector3D to)
    {
        Vector3 way = new((float)(to.X - from.X), (float)(to.Y - from.Y), (float)(to.Z - from.Z));
        float length = way.Length();
        return length >= 1 && Collision?.Raycast(from, way / length, length, CollisionChannelMask.Of(GameCollisionChannels.Minion)) is not null;
    }

    private static double LevelDistance(Vector3D from, Vector3D to) => double.Hypot(from.X - to.X, from.Y - to.Y);
}
