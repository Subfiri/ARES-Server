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

/// <summary>A homing cluster sub-munition rocket spawned when a Seeker Grenade or Wolfpack detonates.</summary>
/// <param name="GrenadeIndex">Index of the parent grenade in <see cref="WorldGrenades.All"/>.</param>
/// <param name="Index">Zero-based rocket index within this salvo.</param>
/// <param name="TargetArcIndex">Index of the locked ARC target.</param>
/// <param name="Origin">Parent detonation location, in world centimetres.</param>
/// <param name="TargetLocation">Target ARC centre at lock-on, in world centimetres.</param>
/// <param name="Distance">Distance from <paramref name="Origin"/> to <paramref name="TargetLocation"/>, in centimetres.</param>
/// <param name="LaunchAt">Raid world time (seconds) when homing guidance engages.</param>
public sealed record HomingSubMunition(
    int GrenadeIndex,
    int Index,
    int TargetArcIndex,
    Vector3D Origin,
    Vector3D TargetLocation,
    double Distance,
    double LaunchAt);

/// <content>Standard timed grenades thrown by raiders.</content>
public sealed partial class RaidWorld
{
    private readonly List<HomingSubMunition> _clusterRockets = [];

    /// <summary>The standard timed grenades thrown by raiders. Used on the game loop only.</summary>
    public WorldGrenades Grenades { get; }

    /// <summary>The remote-detonated Trigger 'Nades placed in the world. Used on the game loop only.</summary>
    public WorldTriggerNades TriggerNades { get; }

    /// <summary>What clients are sent about the grenades.</summary>
    public GrenadeBunches GrenadeBunches { get; }

    /// <summary>Homing cluster sub-munition rockets spawned after Seeker Grenade / Wolfpack detonations.</summary>
    public IReadOnlyList<HomingSubMunition> ClusterRockets => _clusterRockets;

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

    // Applies blast damage, stuns, radial pushback, and homing cluster rocket spawns when a throwable detonates.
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

        if (grenade.Definition.Cluster is { Count: > 0, SearchRadius: > 0 } cluster)
        {
            SpawnClusterRockets(grenade, cluster, Clock());
        }
    }

    /// <summary>
    /// Selects valid live ARC targets within <paramref name="cluster"/>'s search radius and plans homing sub-munition locks.
    /// </summary>
    internal static IReadOnlyList<HomingSubMunition> PlanClusterRockets(
        RaidGrenade grenade,
        IEnumerable<ArcBlastBody> arcs,
        HomingClusterSpec cluster,
        double now)
    {
        if (cluster.Count <= 0 || cluster.SearchRadius <= 0)
        {
            return [];
        }

        List<(ArcBlastBody Body, double Distance)> inRange = [];
        foreach (ArcBlastBody body in arcs)
        {
            double distance = ArcRoutes.Distance(grenade.Location, body.Centre);
            if (distance <= cluster.SearchRadius)
            {
                inRange.Add((body, distance));
            }
        }

        if (inRange.Count == 0)
        {
            return [];
        }

        inRange.Sort((a, b) =>
        {
            int byDistance = a.Distance.CompareTo(b.Distance);
            return byDistance != 0 ? byDistance : a.Body.Index.CompareTo(b.Body.Index);
        });

        List<(ArcBlastBody Body, double Distance)> targets = inRange;
        if (cluster.TargetingRadiusBeyondFirstTarget > 0)
        {
            Vector3D firstCentre = inRange[0].Body.Centre;
            targets = [inRange[0], .. inRange.Skip(1).Where(candidate =>
                ArcRoutes.Distance(firstCentre, candidate.Body.Centre) <= cluster.TargetingRadiusBeyondFirstTarget)];
        }

        double launchAt = now + Math.Max(0, cluster.TargetDelaySeconds);
        HomingSubMunition[] rockets = new HomingSubMunition[cluster.Count];
        for (int i = 0; i < cluster.Count; i++)
        {
            (ArcBlastBody body, double distance) = targets[i % targets.Count];
            rockets[i] = new HomingSubMunition(grenade.Index, i, body.Index, grenade.Location, body.Centre, distance, launchAt);
        }

        return rockets;
    }

    private void SpawnClusterRockets(RaidGrenade grenade, HomingClusterSpec cluster, double now)
    {
        IReadOnlyList<HomingSubMunition> rockets = PlanClusterRockets(grenade, Arcs.Bodies, cluster, now);
        if (rockets.Count == 0)
        {
            return;
        }

        _clusterRockets.AddRange(rockets);
        if (cluster.SubMunitionBlast is { Damage: { } subDamage } subBlast)
        {
            foreach (HomingSubMunition rocket in rockets)
            {
                Hurt(grenade.Owner, grenade.Definition.TechnicalName, rocket.TargetLocation, subBlast.Area, subDamage, subBlast.HurtsOwner);
            }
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
