using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.World;

namespace Ares.Raid.World;

/// <content>Standard timed grenades thrown by raiders.</content>
public sealed partial class RaidWorld
{
    /// <summary>The standard timed grenades thrown by raiders. Used on the game loop only.</summary>
    public WorldGrenades Grenades { get; }

    /// <summary>The remote-detonated Trigger 'Nades placed in the world. Used on the game loop only.</summary>
    public WorldTriggerNades TriggerNades { get; }

    /// <summary>What clients are sent about the grenades.</summary>
    public GrenadeBunches GrenadeBunches { get; }

    // Throws a standard timed grenade along the aim, from a little ahead of where a Grappling Hook leaves the raider too.
    internal void ThrowGrenade(RaidPlayer player, ThrownGrenade thrown, CameraView? view, double now)
    {
        Vector3D body = player.Motion?.Motion.Position ?? view?.From ?? default;
        Vector3D direction;
        if (view is { } looks)
        {
            direction = looks.Aim.Rotate(new Vector3D(1, 0, 0));
        }
        else
        {
            double yaw = (player.Motion?.Motion.Yaw ?? 0) * (Math.PI / 180.0);
            direction = new Vector3D(Math.Cos(yaw), Math.Sin(yaw), 0);
        }

        double length = Math.Sqrt((direction.X * direction.X) + (direction.Y * direction.Y) + (direction.Z * direction.Z));
        Vector3D unit = length > 1e-6
            ? new Vector3D(direction.X / length, direction.Y / length, direction.Z / length)
            : new Vector3D(1, 0, 0);

        CharacterState? character = player.Motion?.Motion.Character;
        double heading = character?.Yaw ?? (player.Motion?.Motion.Yaw ?? 0) * (Math.PI / 180.0);
        double halfHeight = character?.OnCrouchedCapsule == true ? GroundContactParameters.CrouchedHalfHeight : PlayerStartCapsule.Group.HalfHeight;
        Vector3D hand = GrapplingHookUse.ThrownFrom(body, halfHeight, heading, character?.ShoulderSwapped == true);
        Vector3D velocity = player.Motion?.Motion.Velocity ?? default;
        Vector3D ahead = WorldGrenades.ThrowOffset(unit, heading, velocity);
        Vector3D origin = new(hand.X + ahead.X, hand.Y + ahead.Y, hand.Z + ahead.Z);
        if (TriggerNadeDefaults.IsTriggerNade(thrown.Definition))
        {
            _ = TriggerNades.Place(PlacedBy(player.Id, origin), thrown.Definition, origin, view?.Aim ?? default, WorldSeconds(now));
            return;
        }

        Vector3D taken = WorldGrenades.TakenAlong(unit, character?.Body is { Airborne: true, Touching: false }, velocity);
        Grenades.Throw(PlacedBy(player.Id, origin), thrown.Definition, origin, unit, Radius(thrown.Definition), WorldSeconds(now), thrown.ChargeFactor, taken);
    }

    // How far a throwable's body, which it shares with the item on the ground, reaches from its centre.
    internal double Radius(ThrowableDefinition throwable) =>
        GameData.Data.Items.PickupBodies.TryGetValue(throwable.TechnicalName, out PickupBody? body) && !body.Points.IsEmpty
            ? body.Points.Max(point => ArcRoutes.Distance(point, body.CenterOfMass))
            : 0;

    // Returns the earliest entry point along [from, to] where a throwable first touches a raider (other than its thrower, or than their squad) or an ARC.
    private Vector3D? HitBody(Vector3D from, Vector3D to, double radius, RoundShooter owner, bool foesOnly = false)
    {
        double nearest = double.PositiveInfinity;
        Vector3D? hitAt = null;
        foreach (ArcSensedPlayer player in SensedPlayers())
        {
            if (player.Target == owner.Target || player.Status is not (PlayerStateStatus.Alive or PlayerStateStatus.Dbno)
                || (foesOnly && PlayerOf(player.Target) is { } other && AreFriends(owner.Id, other.Id)))
            {
                continue;
            }

            double halfHeight = ArcBlast.HalfHeight(PlayerStartCapsule.Group, player);
            Vector3D middle = player.Location with { Z = player.Location.Z + halfHeight };
            Near(ArcGunnery.CapsuleEntry(from, to, middle, PlayerStartCapsule.Group.Radius + radius, halfHeight + radius)?.Point);
        }

        foreach (ArcBlastBody arc in Arcs.Bodies)
        {
            // The ball around a big one reaches far beyond its parts.
            Near(arc.Hull is { } hull
                ? hull.Meet(from, to, radius)?.Point.ToVector3D()
                : ArcGunnery.CapsuleEntry(from, to, arc.Centre, arc.Radius + radius, arc.Radius + radius)?.Point);
        }

        return hitAt;

        void Near(Vector3D? entry)
        {
            if (entry is { } point && ArcRoutes.Distance(from, point) is var distance && distance < nearest)
            {
                (nearest, hitAt) = (distance, point);
            }
        }
    }

    // Applies blast damage, stuns, radial pushback and gas/smoke clouds when a throwable detonates.
    private void Detonate(RaidGrenade grenade)
    {
        if (grenade.Definition.Blast is { Damage: { } damage } blast)
        {
            Hurt(grenade.Owner, grenade.Definition.TechnicalName, grenade.Location, blast.Area, damage, blast.HurtsOwner);
        }

        if (grenade.Definition.Blast is { Effects.Count: > 0 } shock)
        {
            Stun(grenade.Owner.Id, grenade.Location, shock);
        }

        if (grenade.Definition.Push is { } push)
        {
            Shove(grenade.Owner.Id, grenade.Location, push, throughWalls: grenade.Definition.Blast is { Area.Occluded: false });
        }

        if (GasClouds.Of(grenade.Definition.ThrowActorClass) is { } cloud)
        {
            Gas.Spread(cloud, grenade.Location, grenade.DetonatedAt ?? WorldSeconds(Clock()));
        }
    }

    // Applies blast damage and radial push when a Trigger 'Nade detonates, forwarding its item technical name for quest credit.
    private void DetonateTriggerNade(RaidTriggerNade nade)
    {
        if (nade.Blast.Damage is { } damage)
        {
            Hurt(nade.Owner, nade.TechnicalName, nade.Location, nade.Blast.Area, damage, nade.Blast.HurtsOwner);
        }

        if (nade.Push is { } push)
        {
            Shove(nade.Owner.Id, nade.Location, push, throughWalls: !nade.Blast.Area.Occluded);
        }
    }
}
