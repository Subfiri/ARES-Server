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
public sealed record ActiveTether(
    ulong Target,
    Vector3D Anchor,
    double RestLength,
    double BreakLength,
    double ExpiresAt,
    double Springiness);

/// <content>Standard timed grenades thrown by raiders.</content>
public sealed partial class RaidWorld
{
    private readonly Dictionary<ulong, double> _taggedUntil = [];
    private readonly List<ActiveTether> _tethers = [];

    /// <summary>The standard timed grenades thrown by raiders. Used on the game loop only.</summary>
    public WorldGrenades Grenades { get; }

    /// <summary>The remote-detonated Trigger 'Nades placed in the world. Used on the game loop only.</summary>
    public WorldTriggerNades TriggerNades { get; }

    /// <summary>What clients are sent about the grenades.</summary>
    public GrenadeBunches GrenadeBunches { get; }

    /// <summary>Active server-side tethers created by tether grenades (client <c>TetherLink</c> replication is not wired yet).</summary>
    public IReadOnlyList<ActiveTether> ActiveTethers => _tethers;

    /// <summary>Whether <paramref name="target"/> is currently marked by a tagging grenade at <paramref name="worldNow"/>.</summary>
    public bool IsTagged(ulong target, double worldNow) =>
        _taggedUntil.TryGetValue(target, out double until) && worldNow < until;

    /// <summary>When <paramref name="target"/>'s tagging mark expires on the raid clock, or null if not currently tagged.</summary>
    public double? TaggedUntil(ulong target, double worldNow) =>
        _taggedUntil.TryGetValue(target, out double until) && worldNow < until ? until : null;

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

    // Applies blast damage, stuns, radial pushback, tagging marks, and tether links when a throwable detonates.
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

        double now = grenade.DetonatedAt ?? WorldSeconds(Clock());
        if (MatchesThrowActor(grenade.Definition.ThrowActorClass, LureTaggingGrenadeCatalog.TaggingGrenade.ActorPath)
            && LureTaggingGrenadeCatalog.TaggingGrenade is { TagRange: { } tagRange, TagDurationSeconds: { } tagDuration })
        {
            TagAround(grenade.Location, tagRange, tagDuration, now);
        }

        if (MatchesThrowActor(grenade.Definition.ThrowActorClass, LureTaggingGrenadeCatalog.TetherGrenade.ActorPath)
            && LureTaggingGrenadeCatalog.TetherGrenade is { NearbyRadius: { } nearbyRadius, TetherConfig: { } tetherConfig })
        {
            TetherAround(grenade.Location, nearbyRadius, tetherConfig, now);
        }
    }

    // Prunes expired tagging marks and expired or snapped tethers on the raid clock.
    internal void AdvanceGrenadeEffects(double worldNow)
    {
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

        for (int i = _tethers.Count - 1; i >= 0; i--)
        {
            ActiveTether tether = _tethers[i];
            if (worldNow >= tether.ExpiresAt)
            {
                _tethers.RemoveAt(i);
                continue;
            }

            if (TargetPosition(tether.Target) is not { } position
                || ArcRoutes.Distance(position, tether.Anchor) > tether.BreakLength)
            {
                _tethers.RemoveAt(i);
            }
        }
    }

    private static bool MatchesThrowActor(string? throwActorClass, string actorPackagePath) =>
        !string.IsNullOrEmpty(throwActorClass)
        && throwActorClass.StartsWith(actorPackagePath, StringComparison.Ordinal);

    private void TagAround(Vector3D location, double range, double durationSeconds, double worldNow)
    {
        if (Arcs.Around(location, range, throughWalls: true) is not { } reach)
        {
            return;
        }

        double until = worldNow + durationSeconds;
        foreach (ReachedPlayer player in reach.Players)
        {
            if (Unsheltered(player.Target) is not null)
            {
                _taggedUntil[player.Target] = _taggedUntil.TryGetValue(player.Target, out double existing)
                    ? Math.Max(existing, until)
                    : until;
            }
        }

        foreach (ReachedArc arc in reach.Arcs)
        {
            ulong target = Arcs.All[arc.Index].Guid;
            _taggedUntil[target] = _taggedUntil.TryGetValue(target, out double existing)
                ? Math.Max(existing, until)
                : until;
        }
    }

    private void TetherAround(Vector3D anchor, double nearbyRadius, TetherConfigSpec config, double worldNow)
    {
        if (Arcs.Around(anchor, nearbyRadius, throughWalls: false) is not { } reach)
        {
            return;
        }

        double expiresAt = worldNow + config.TimeToLiveSeconds;
        foreach (ReachedPlayer player in reach.Players)
        {
            if (Unsheltered(player.Target) is not null)
            {
                _tethers.RemoveAll(t => t.Target == player.Target);
                _tethers.Add(new ActiveTether(player.Target, anchor, config.RestLength, config.BreakLength, expiresAt, config.Springiness));
            }
        }

        foreach (ReachedArc arc in reach.Arcs)
        {
            ulong target = Arcs.All[arc.Index].Guid;
            _tethers.RemoveAll(t => t.Target == target);
            _tethers.Add(new ActiveTether(target, anchor, config.RestLength, config.BreakLength, expiresAt, config.Springiness));
        }
    }

    private Vector3D? TargetPosition(ulong target)
    {
        if (PlayerOf(target) is { } player && player.Motion is { } motion)
        {
            return motion.Motion.Position;
        }

        foreach (WorldArc arc in Arcs.All)
        {
            if (arc.Guid == target)
            {
                return arc.Location;
            }
        }

        return null;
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
