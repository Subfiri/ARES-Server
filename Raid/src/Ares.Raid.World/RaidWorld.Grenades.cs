using Ares.Common.Game.Enemies;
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

/// <summary>A server-side tether attached by a tether grenade to a raider or ARC.</summary>
/// <param name="Target">The tethered raider's network target id or ARC <c>Guid</c>.</param>
/// <param name="Anchor">World location where the tether grenade anchored, in centimetres.</param>
/// <param name="RestLength">Tether rest length in centimetres (<c>RestLength</c>).</param>
/// <param name="BreakLength">Distance beyond which the tether snaps, in centimetres (<c>BreakLength</c>).</param>
/// <param name="ExpiresAt">Raid clock second when the tether expires (<c>TimeToLive</c>).</param>
/// <param name="Springiness">Tether springiness factor (<c>Springiness</c>).</param>
/// <param name="LinkId">Monotonic identifier replicated in <c>FTetherLink.LinkID</c>.</param>
/// <param name="CreatedAt">Raid clock second when the tether attached (<c>CreationTime</c>).</param>
/// <param name="EndLocation">Latest world location of the tethered actor (<c>EndBLocation</c>).</param>
/// <param name="LuckPercentage">Tether luck percentage (<c>LuckPercentage</c>).</param>
public sealed record ActiveTether(
    ulong Target,
    Vector3D Anchor,
    double RestLength,
    double BreakLength,
    double ExpiresAt,
    double Springiness,
    int LinkId = 0,
    double CreatedAt = 0,
    Vector3D EndLocation = default,
    double LuckPercentage = 0);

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
    private readonly Dictionary<ulong, double> _taggedUntil = [];
    private readonly List<ActiveTether> _tethers = [];
    private int _nextTetherLinkId = 1;
    private readonly List<HomingSubMunition> _clusterRockets = [];
    private readonly List<PendingClusterRocket> _pendingClusterRockets = [];

    private sealed record PendingClusterRocket(HomingSubMunition Rocket, RoundShooter Owner, string TechnicalName, JumpMineBlast? Blast);

    /// <summary>The standard timed grenades thrown by raiders. Used on the game loop only.</summary>
    public WorldGrenades Grenades { get; }

    /// <summary>The remote-detonated Trigger 'Nades placed in the world. Used on the game loop only.</summary>
    public WorldTriggerNades TriggerNades { get; }

    /// <summary>What clients are sent about the grenades.</summary>
    public GrenadeBunches GrenadeBunches { get; }

    /// <summary>What clients are sent about active tether links on <c>ATetherSystem</c>.</summary>
    public TetherLinkBunches TetherBunches { get; private set; } = null!;

    /// <summary>Active server-side tethers created by tether grenades.</summary>
    public IReadOnlyList<ActiveTether> ActiveTethers => _tethers;

    /// <summary>Monotonic revision incremented whenever <see cref="ActiveTethers"/> attaches, moves, or breaks.</summary>
    public int TethersVersion { get; private set; }

    /// <summary>Actor channel of the raid's global <c>ATetherSystem</c>, or null if absent from the map layout.</summary>
    public int? TetherSystemChannel =>
        Imports.GlobalActors
            .Select((actor, index) => (actor.Actor.Class, index))
            .Where(entry => entry.Class == TetherLinkBunches.ActorClass)
            .Select(entry => (int?)Channels.Globals.Channel(entry.index))
            .FirstOrDefault();

    /// <summary>Whether <paramref name="target"/> is currently marked by a tagging grenade at <paramref name="worldNow"/>.</summary>
    public bool IsTagged(ulong target, double worldNow) =>
        _taggedUntil.TryGetValue(target, out double until) && worldNow < until;

    /// <summary>When <paramref name="target"/>'s tagging mark expires on the raid clock, or null if not currently tagged.</summary>
    public double? TaggedUntil(ulong target, double worldNow) =>
        _taggedUntil.TryGetValue(target, out double until) && worldNow < until ? until : null;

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
            double yaw = player.Motion?.Motion.Yaw ?? 0;
            direction = new Vector3D(Math.Cos(yaw), Math.Sin(yaw), 0);
        }

        double length = Math.Sqrt((direction.X * direction.X) + (direction.Y * direction.Y) + (direction.Z * direction.Z));
        Vector3D unit = length > 1e-6
            ? new Vector3D(direction.X / length, direction.Y / length, direction.Z / length)
            : new Vector3D(1, 0, 0);

        CharacterState? character = player.Motion?.Motion.Character;
        double heading = character?.Yaw ?? player.Motion?.Motion.Yaw ?? 0;
        double halfHeight = character?.OnCrouchedCapsule == true ? GroundContactParameters.CrouchedHalfHeight : PlayerStartCapsule.Group.HalfHeight;
        Vector3D hand = GrapplingHookUse.ThrownFrom(body, halfHeight, heading, character?.ShoulderSwapped == true);
        Vector3D velocity = player.Motion?.Motion.Velocity ?? default;
        Vector3D ahead = WorldGrenades.ThrowOffset(unit, heading, velocity);
        Vector3D origin = new(hand.X + ahead.X, hand.Y + ahead.Y, hand.Z + ahead.Z);
        Vector3D taken = WorldGrenades.TakenAlong(unit, character?.Body is { Airborne: true, Touching: false }, velocity);
        if (TriggerNadeDefaults.IsTriggerNade(thrown.Definition))
        {
            _ = Grenades.ThrowRemote(PlacedBy(player.Id, origin), thrown.Definition, origin, unit, Radius(thrown.Definition), WorldSeconds(now), thrown.ChargeFactor, taken);
            return;
        }

        Grenades.Throw(PlacedBy(player.Id, origin), thrown.Definition, origin, unit, Radius(thrown.Definition), WorldSeconds(now), thrown.ChargeFactor, taken);
    }

    // Triggers the remote detonation countdown on all armed Trigger 'Nades owned by this player.
    internal int RemoteDetonateTriggerNades(long ownerId, double now)
    {
        double worldNow = WorldSeconds(now);
        return Grenades.RemoteDetonateOwner(ownerId, worldNow, TriggerNadeDefaults.DetonationDelaySeconds)
            + TriggerNades.RemoteUseAll(ownerId, worldNow);
    }

    // A Li'l Smoke Grenade falls from the middle of a raider whose shield broke (Emergency Smoke), and goes off where it lands as one
    // that was thrown.
    private void DropSmoke(RaidPlayer player, double world)
    {
        if (player.ShieldBreakSmoke?.Take() != true || player.Motion?.Motion is not { } motion
            || !GameData.Data.Items.ThrowablesByTechnicalName.TryGetValue(ThrownItems.SmallSmoke.TechnicalName, out ThrowableDefinition? smoke))
        {
            return;
        }

        Vector3D middle = motion.Position with { Z = motion.Position.Z + MeleePose.Centre(motion.Character?.OnCrouchedCapsule == true) };
        Rotator facing = new(0, double.RadiansToDegrees(motion.Yaw ?? 0), 0);
        _ = Grenades.Drop(PlacedBy(player.Id, middle), smoke, smoke.TechnicalName, middle, facing, Radius(smoke), world);
    }

    // How far a throwable's body, which it shares with the item on the ground, reaches from its centre.
    internal double Radius(ThrowableDefinition throwable) =>
        GameData.Data.Items.PickupBodies.TryGetValue(throwable.TechnicalName, out PickupBody? body) && !body.Points.IsEmpty
            ? body.Points.Max(point => ArcRoutes.Distance(point, body.CenterOfMass))
            : 0;

    // What raiders launched or threw that still flies, which ARCs shield themselves against.
    private (Vector3D Place, double Speed)[] ThrownNow() =>
    [
        .. Rounds.InFlight,
        .. Grenades.All.Where(static grenade => grenade.Ball is not null).Select(static grenade => (grenade.Location, ArcRoutes.Distance(grenade.Velocity, default))),
        .. ThrownMissiles.Flying.Select(static missile => (missile.Location, ArcRoutes.Distance(missile.Velocity, default))),
    ];

    // Returns the earliest entry point along [from, to] where a throwable first touches a raider (other than its thrower, or than their squad) or an ARC.
    private ThrownHit? HitBody(Vector3D from, Vector3D to, double radius, RoundShooter owner, bool foesOnly = false) => MeetBody(from, to, radius, owner, foesOnly);

    // Has a sticky throwable stick to the first ARC or raider of another squad on its way: it goes along with them from there, and an ARC
    // learns who threw it. A lure sticks to no raider, and no ARC learns whose it is.
    private StuckTo? StickTo(Vector3D from, Vector3D to, RaidGrenade grenade)
    {
        RoundShooter owner = grenade.Owner;
        if (MeetBody(from, to, grenade.Radius, owner, foesOnly: true, arcsOnly: grenade.IsLure) is not { Point: var point, Target: var target, Arc: var arc }
            || Place() is not var (at, facing))
        {
            return null;
        }

        if (arc is { } alerted && !grenade.IsLure && !owner.Vanished)
        {
            Arcs.Provoke(Arcs.All[alerted], owner.Target, owner.Location, Clock());
        }

        Vector3D offset = facing.Unrotate(Difference(point, at));
        return new StuckTo(point, () => Place() is var (now, turned) ? Sum(now, turned.Rotate(offset)) : null) { Arc = arc };

        // Where whoever it sticks to is and faces; null once they are gone.
        (Vector3D At, Rotator Facing)? Place()
        {
            if (arc is not { } index)
            {
                return PlayerOf(target)?.Motion is { } motion ? (motion.Motion.Position, new Rotator(0, double.RadiansToDegrees(motion.Motion.Yaw ?? 0), 0)) : null;
            }

            ArcPose pose = Arcs.Pose(Arcs.All[index]);
            return (pose.Location, new Rotator(double.RadiansToDegrees(pose.Pitch), double.RadiansToDegrees(pose.Yaw), double.RadiansToDegrees(pose.Roll)));
        }
    }

    private static Vector3D Difference(Vector3D a, Vector3D b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    private static Vector3D Sum(Vector3D a, Vector3D b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

    // The first raider (by their target) or ARC (by its index) a throwable touches on its way, and where.
    private ThrownHit? MeetBody(Vector3D from, Vector3D to, double radius, RoundShooter owner, bool foesOnly, bool arcsOnly = false)
    {
        double nearest = double.PositiveInfinity;
        ThrownHit? met = null;
        foreach (ArcSensedPlayer player in arcsOnly ? [] : SensedPlayers())
        {
            if (player.Target == owner.Target || player.Status is not (PlayerStateStatus.Alive or PlayerStateStatus.Dbno)
                || (foesOnly && PlayerOf(player.Target) is { } other && AreFriends(owner.Id, other.Id)))
            {
                continue;
            }

            double halfHeight = ArcBlast.HalfHeight(PlayerStartCapsule.Group, player);
            Vector3D middle = player.Location with { Z = player.Location.Z + halfHeight };
            Near(ArcGunnery.CapsuleEntry(from, to, middle, PlayerStartCapsule.Group.Radius + radius, halfHeight + radius)?.Point, player.Target, null);
        }

        foreach (ArcBlastBody arc in Arcs.Bodies)
        {
            // The ball around a big one reaches far beyond its parts.
            Near(arc.Hull is { } hull
                ? hull.Meet(from, to, radius)?.Point.ToVector3D()
                : ArcGunnery.CapsuleEntry(from, to, arc.Centre, arc.Radius + radius, arc.Radius + radius)?.Point, 0, arc.Index);
        }

        return met;

        void Near(Vector3D? entry, ulong target, int? arc)
        {
            if (entry is { } point && ArcRoutes.Distance(from, point) is var distance && distance < nearest)
            {
                (nearest, met) = (distance, new ThrownHit(point, target, arc));
            }
        }
    }

    // Applies blast damage, stuns, radial pushback, gas/smoke clouds, tagging marks, tether links, and homing cluster rockets when a throwable detonates.
    private void Detonate(RaidGrenade grenade)
    {
        // Heard first: an ARC that it hits looks for who threw it instead.
        Hear(grenade.Definition.Noise ?? ThrownItems.Of(grenade.Definition.TechnicalName)?.Noise, grenade.Location);
        CreditHit(grenade.Owner, grenade.Definition.TechnicalName, grenade.Met);
        if (grenade.Definition.Blast is { Damage: { } damage } blast)
        {
            Hurt(grenade.Owner, grenade.Item, grenade.Location, blast.Area, damage, blast.HurtsOwner,
                grenade.Definition.PlayerDamageFactor ?? 1, thrown: grenade.Index);
        }

        if (grenade.Definition.Blast is { Effects.Count: > 0 } shock)
        {
            Stun(grenade.Owner.Id, grenade.Location, shock);
        }

        if (grenade.Definition.Push is { } push)
        {
            Shove(grenade.Owner.Id, grenade.Location, push, throughWalls: grenade.Definition.Blast is { Area.Occluded: false });
        }

        double now = grenade.DetonatedAt ?? WorldSeconds(Clock());
        // A grenade of gas or smoke turns into its cloud itself. Others leave something where they were, such as fire.
        if (GasClouds.Of(grenade.Definition.ThrowActorClass) is { } cloud)
        {
            Leave(cloud.CloudClass, grenade.Location with { Z = grenade.Location.Z + cloud.Above }, grenade.Owner, grenade.Item, now);
        }
        else if (grenade.Definition.Leaves is { } left)
        {
            Leave(left, grenade.Location, grenade.Owner, grenade.Item, now);
        }

        if (MatchesThrowActor(grenade.Definition.ThrowActorClass, LureTaggingGrenadeCatalog.TaggingGrenade.ActorPath)
            && LureTaggingGrenadeCatalog.TaggingGrenade is { TagRange: { } tagRange, TagDurationSeconds: { } tagDuration })
        {
            TagAround(grenade.Owner.Id, grenade.Location, tagRange, tagDuration, now);
        }

        if (MatchesThrowActor(grenade.Definition.ThrowActorClass, LureTaggingGrenadeCatalog.TetherGrenade.ActorPath)
            && LureTaggingGrenadeCatalog.TetherGrenade is { NearbyRadius: { } nearbyRadius, TetherConfig: { } tetherConfig })
        {
            TetherAround(grenade.Location, nearbyRadius, tetherConfig, now);
        }

        if (grenade.Definition.Cluster is { Count: > 0, SearchRadius: > 0 } cluster)
        {
            SpawnClusterRockets(grenade, cluster, now);
        }

        Launch(grenade);
    }

    // Prunes expired tagging marks, expired or snapped tethers, and detonates due homing cluster rockets on the raid clock.
    internal void AdvanceGrenadeEffects(double worldNow)
    {
        if (_pendingClusterRockets.Count > 0)
        {
            for (int i = _pendingClusterRockets.Count - 1; i >= 0; i--)
            {
                PendingClusterRocket pending = _pendingClusterRockets[i];
                if (worldNow < pending.Rocket.LaunchAt)
                {
                    continue;
                }

                _pendingClusterRockets.RemoveAt(i);
                _clusterRockets.Remove(pending.Rocket);
                if (pending.Blast is { Damage: { } subDamage } subBlast)
                {
                    Vector3D impact = pending.Rocket.TargetArcIndex >= 0 && pending.Rocket.TargetArcIndex < Arcs.All.Count
                        && !Arcs.All[pending.Rocket.TargetArcIndex].Destroyed
                        ? Arcs.Pose(Arcs.All[pending.Rocket.TargetArcIndex]).Location
                        : pending.Rocket.TargetLocation;
                    Hurt(pending.Owner, pending.TechnicalName, impact, subBlast.Area, subDamage, subBlast.HurtsOwner);
                }
            }
        }
        if (_taggedUntil.Count > 0)
        {
            List<ulong>? expiredTags = null;
            foreach ((ulong target, double until) in _taggedUntil)
            {
                if (worldNow >= until)
                {
                    (expiredTags ??= []).Add(target);
                }
            }

            if (expiredTags is not null)
            {
                foreach (ulong target in expiredTags)
                {
                    _taggedUntil.Remove(target);
                }
            }
        }

        bool tethersChanged = false;
        for (int i = _tethers.Count - 1; i >= 0; i--)
        {
            ActiveTether tether = _tethers[i];
            if (worldNow >= tether.ExpiresAt
                || TargetPosition(tether.Target) is not { } position
                || ArcRoutes.Distance(position, tether.Anchor) > tether.BreakLength)
            {
                _tethers.RemoveAt(i);
                tethersChanged = true;
                continue;
            }

            if (ArcRoutes.Distance(position, tether.EndLocation) < 1.0)
            {
                continue;
            }

            _tethers[i] = tether with { EndLocation = position };
            tethersChanged = true;
        }

        if (tethersChanged)
        {
            TethersVersion++;
        }
    }

    private static bool MatchesThrowActor(string? throwActorClass, string actorPackagePath) =>
        !string.IsNullOrEmpty(throwActorClass)
        && throwActorClass.StartsWith(actorPackagePath, StringComparison.Ordinal);

    private void TagAround(long ownerId, Vector3D location, double range, double durationSeconds, double worldNow)
    {
        if (Arcs.Around(location, range, throughWalls: true) is not { } reach)
        {
            return;
        }

        double until = worldNow + durationSeconds;
        RaidPlayer? owner = Player(ownerId);
        foreach (ReachedPlayer player in reach.Players)
        {
            if (Unsheltered(player.Target) is not { } victim)
            {
                continue;
            }

            _taggedUntil[player.Target] = _taggedUntil.TryGetValue(player.Target, out double existing)
                ? Math.Max(existing, until)
                : until;
            _ = victim.MarkTagged(durationSeconds, worldNow);
            if (owner is not null && State.FindPlayer(victim.Id) is { } victimWorld)
            {
                owner.MarkTargetTagged(victimWorld.Pawn, victim.Id, arc: null, default, victim.Motion?.Motion.Position ?? location, durationSeconds, worldNow);
            }
        }

        foreach (ReachedArc reached in reach.Arcs)
        {
            WorldArc arc = Arcs.All[reached.Index];
            _taggedUntil[arc.Guid] = _taggedUntil.TryGetValue(arc.Guid, out double existing)
                ? Math.Max(existing, until)
                : until;
            owner?.MarkTargetTagged(arc.Guid, victimPlayerId: 0, arc, default, Arcs.Pose(arc).Location, durationSeconds, worldNow);
        }
    }

    private void TetherAround(Vector3D anchor, double nearbyRadius, TetherConfigSpec config, double worldNow)
    {
        if (Arcs.Around(anchor, nearbyRadius, throughWalls: false) is not { } reach)
        {
            return;
        }

        double expiresAt = worldNow + config.TimeToLiveSeconds;
        bool attached = false;
        foreach (ReachedPlayer player in reach.Players)
        {
            if (Unsheltered(player.Target) is null)
            {
                continue;
            }

            _tethers.RemoveAll(t => t.Target == player.Target);
            Vector3D endLocation = TargetPosition(player.Target) ?? anchor;
            _tethers.Add(new ActiveTether(
                player.Target,
                anchor,
                config.RestLength,
                config.BreakLength,
                expiresAt,
                config.Springiness,
                LinkId: _nextTetherLinkId++,
                CreatedAt: worldNow,
                EndLocation: endLocation,
                LuckPercentage: config.LuckPercentage));
            attached = true;
        }

        foreach (ReachedArc arc in reach.Arcs)
        {
            WorldArc worldArc = Arcs.All[arc.Index];
            ulong target = worldArc.Guid;
            _tethers.RemoveAll(t => t.Target == target);
            _tethers.Add(new ActiveTether(
                target,
                anchor,
                config.RestLength,
                config.BreakLength,
                expiresAt,
                config.Springiness,
                LinkId: _nextTetherLinkId++,
                CreatedAt: worldNow,
                EndLocation: Arcs.Pose(worldArc).Location,
                LuckPercentage: config.LuckPercentage));
            attached = true;
        }

        if (attached)
        {
            TethersVersion++;
        }
    }

    private Vector3D? TargetPosition(ulong target)
    {
        if (PlayerOf(target) is { Left: false, Departed: false, Vitals.IsDead: false, Motion: { } motion })
        {
            return motion.Motion.Position;
        }

        foreach (WorldArc arc in Arcs.All)
        {
            if (arc.Guid == target)
            {
                return arc.Destroyed || Arcs.IsWreck(arc) ? null : Arcs.Pose(arc).Location;
            }
        }

        return null;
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

        List<(ArcBlastBody Body, double Distance)> inRange =
        [
            .. from body in arcs
               let distance = ArcRoutes.Distance(grenade.Location, body.Centre)
               where distance <= cluster.SearchRadius
               orderby distance, body.Index
               select (body, distance),
        ];

        if (inRange.Count == 0)
        {
            return [];
        }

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

        foreach (HomingSubMunition rocket in rockets)
        {
            if (rocket.LaunchAt <= now)
            {
                if (cluster.SubMunitionBlast is { Damage: { } subDamage } subBlast)
                {
                    Hurt(grenade.Owner, grenade.Definition.TechnicalName, rocket.TargetLocation, subBlast.Area, subDamage, subBlast.HurtsOwner);
                }
            }
            else
            {
                _clusterRockets.Add(rocket);
                _pendingClusterRockets.Add(new PendingClusterRocket(rocket, grenade.Owner, grenade.Definition.TechnicalName, cluster.SubMunitionBlast));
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

    // ARCs near enough hear a throwable, or what came out of it, go off.
    private void Hear(string? noise, Vector3D place)
    {
        if (noise is not null)
        {
            Arcs.HearWorldNoise(ArcWorldNoise.Throwable, place, Clock(), GunshotLoudness.Reach(noise));
        }
    }
}
