using Ares.Common.GameData;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.World;

namespace Ares.Raid.World;

/// <content>The objects raiders carry in their hands, and what falls once the thing it rests on is gone.</content>
public sealed partial class RaidWorld
{
    /// <summary>The objects of the raid that raiders can carry, and who has them. Used on the game loop only.</summary>
    public WorldCarryables Carryables { get; }

    /// <summary>How clients get those objects.</summary>
    public CarryableBunches CarryableBunches { get; }

    // Puts the objects of the raid's start where the map's spawners have them.
    private void PlaceCarryables(MapData map, RoundConfiguration round, int seed)
    {
        LootVolumePlacer? volumes = Collision is null ? null : new LootVolumePlacer(Collision, GameData.GroundMeshes.GetValueOrDefault(GroundAgents.ExtraSmall));
        foreach (DynamicLootPlacement placement in CarryableSpawns.Pick(map, round.ContentQuery, ActiveDataLayers, seed, volumes))
        {
            if (GameData.Carrying.Spawns(placement.Class))
            {
                _ = Carryables.Place(placement.Class, placement.Location, placement.Rotation, default, 0);
            }
        }
    }

    // Lets what rested on a part of a door or on something that landed fall once that is gone; a zipline goes with it.
    private void DropFromGone(double now)
    {
        if (Collision?.TakeGone() is not { Count: > 0 } gone)
        {
            return;
        }

        Arcs.DropFrom(gone, now);
        Pickups.DropFrom(gone, WorldSeconds(now));
        Carryables.DropFrom(gone, WorldSeconds(now));
        PlacedZiplines.DropFrom(gone);
    }

    // Raiders who go down, land heavily, are knocked back or are caught by an ARC let go of what they carry, as if they put
    // it down; one who dies or leaves the raid does at once. A stun does not make them.
    private void AdvanceCarrying(double world)
    {
        foreach (RaidPlayer player in Players)
        {
            if (Carryables.Hands(player.Id).Object is null)
            {
                continue;
            }

            if (player.Left || player.Departed || player.Vitals.IsDead)
            {
                Carryables.LetGo(player.Id, world);
            }
            else if (player.Vitals.IsDbno || player.Grabs.PhaseAt(world) == GrabbedPhase.Held
                || player.Motion?.Motion.Character is { HeavyLandingTicks: > 0 } or { Pushed: true })
            {
                Carryables.PutDown(player.Id, world);
            }
        }

        Carryables.Advance(world);
    }

    // Where a raider who carries something stands, looks and moves to.
    private CarryRelease? CarrierOf(long id)
    {
        if (Player(id) is not { } player)
        {
            return null;
        }

        if (player.Motion is not { Motion: var motion } published)
        {
            Vector3D spawn = player.Spawn.Location;
            return new CarryRelease(Release(player, spawn with { Z = spawn.Z - PlayerStartCapsule.Group.HalfHeight }, player.Spawn.Yaw), 0, default, false);
        }

        double yaw = motion.Yaw is { } radians ? radians * 180 / Math.PI : player.Spawn.Yaw;
        return new CarryRelease(Release(player, motion.Position, yaw), published.Pitch * 180 / Math.PI, motion.Velocity,
            motion.Character?.Stance is CharacterStance.Crouch or CharacterStance.Slide);
    }
}
