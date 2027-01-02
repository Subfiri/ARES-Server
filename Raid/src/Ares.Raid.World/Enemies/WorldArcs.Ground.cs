using System.Numerics;
using Ares.Common.Game.Enemies;
using Ares.Common.Maps;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Enemies.Movement.Floating;
using Ares.Raid.World.Enemies.Movement.Trained;
using Ares.Raid.World.Navigation;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.World.Enemies;

/// <summary>
/// The raid's ARCs that do not fly (<see cref="ArcGround"/>). They have no idle flight, hit reaction or engaged flight: what
/// moves them does all of that, and their weapons, awareness, damage and wrecks work as any other ARC's.
/// </summary>
public sealed partial class WorldArcs
{
    /// <summary>What finds ways over the map's ground, by body size (<see cref="ArcClass.GroundAgent"/>); without, ARCs go straight.</summary>
    public IReadOnlyDictionary<string, IGroundPaths>? GroundPaths { get; init; }

    /// <summary>Whether an ARC in combat should flee away from its target component; without, ARCs follow their normal combat movement.</summary>
    public Func<WorldArc, ulong, bool>? ShouldFlee { get; init; }

    // Retreat distances (centimetres) used when a plugin asks a rolling ARC to flee.
    private static readonly ArcRoom s_fleeRoom = new(3000, 1500);

    // Room for the networks of ARCs that learned to walk.
    private readonly ArcWalkScratch _walkScratch = new();

    // How deep under a place the next surface below it may lie, so that the same one isn't found again.
    private const double SurfaceDepth = 50;

    // Which way an ARC may come instead of the one asked for, in degrees beside it.
    private static readonly double[] s_turns = [0, 45, -45, 90, -90, 135, -135, 180];

    // How an ARC moves, flying or not; null for one that cannot.
    private IArcMovement? MovementOf(ArcClass arc) => _builds[arc].Profile.Movement;

    // What finds an ARC's ways: over the ground for its size, else over the one for the smallest; null when the map has neither.
    private IGroundPaths? PathsOf(ArcClass arc) =>
        arc.GroundAgent is { } agent ? GroundPaths?.GetValueOrDefault(agent) ?? GroundPaths?.GetValueOrDefault(GroundAgents.ExtraSmall) : null;

    /// <summary>Where the middle of an ARC spawned at a place comes to: a giant starts on ground nearby that it can get away from.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="place">Where it is to be spawned, without a route.</param>
    /// <returns>The place.</returns>
    public Vector3D StartOf(ArcClass arc, Vector3D place)
    {
        ArgumentNullException.ThrowIfNull(arc);
        if (MovementOf(arc) is not ArcWalkingProfile walking || _builds[arc].Walker?.Moves is not { } moves)
        {
            return place;
        }

        Double3 middle = ArcHoverMath.Up * walking.Height;
        return (ArcHomeGround.Near(moves.Calm.Places.Reach, PathsOf(arc), Double3.From(place) - middle) + middle).ToVector3D();
    }

    /// <summary>
    /// Spawns an ARC at a distance from a place, facing it: in a direction, or else in the first one beside it in which the ARC does
    /// not come nearer (<see cref="StartOf"/>). When it does in all of them, it comes where it is farthest away.
    /// </summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="from">The place, in world centimetres.</param>
    /// <param name="yaw">The direction, in radians.</param>
    /// <param name="distance">How far away, in centimetres, as seen from above.</param>
    /// <param name="rise">How far above the place, in centimetres.</param>
    /// <param name="overGround">Whether the rise counts from the ground where the ARC comes instead, for one so far away that it lies higher or lower.</param>
    /// <returns>The spawned ARC, or null when the raid spawned <see cref="MaxArcs"/> already.</returns>
    public WorldArc? SpawnAway(ArcClass arc, Vector3D from, double yaw, double distance, double rise, bool overGround = false)
    {
        (Vector3D Place, double Facing, double Away) best = (default, 0, double.NegativeInfinity);
        foreach (double turn in s_turns)
        {
            double way = yaw + (turn * Math.PI / 180);
            Vector3D place = new(Math.Round(from.X + (distance * Math.Cos(way))), Math.Round(from.Y + (distance * Math.Sin(way))), Math.Round(from.Z + rise));
            if (overGround)
            {
                place = place with { Z = Math.Round(GroundNear(Collision, place with { Z = from.Z }) + rise) };
            }

            Vector3D start = StartOf(arc, place);
            double away = double.Hypot(start.X - from.X, start.Y - from.Y);
            if (away > best.Away)
            {
                best = (place, ((((way * 180 / Math.PI) + 180) % 360) + 360) % 360, away);
            }

            if (away >= distance - 1)
            {
                break;
            }
        }

        return Spawn(arc, best.Place, new Rotator(0, Math.Round(best.Facing, 1), 0));
    }

    // Height of the surface above or below a place that is nearest to it, down to the landscape: a hill, a floor or a roof. The
    // place's own height without any.
    private static double GroundNear(CollisionWorld? collision, Vector3D place)
    {
        double? nearest = null;
        double from = place.Z + GroundReach;
        while (from > place.Z - GroundReach
            && collision?.Raycast(place with { Z = from }, -Vector3.UnitZ, from - place.Z + GroundReach, CollisionChannelMask.Of(GameCollisionChannels.Minion)) is { } hit)
        {
            // Within a solid body there's no surface: go on below.
            if (hit.Distance > 0 && (nearest is not { } best || Math.Abs(hit.Point.Z - place.Z) < Math.Abs(best - place.Z)))
            {
                nearest = hit.Point.Z;
            }

            if (hit.Kind == CollisionHitKind.HeightField)
            {
                break;
            }

            from = hit.Point.Z - SurfaceDepth;
        }

        return nearest ?? place.Z;
    }

    /// <summary>Spawns an ARC that stands on something that holds it, turned any way: just there, whatever is around. Its gun points ahead.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="location">Where, in world centimetres.</param>
    /// <param name="rotation">How it is turned.</param>
    /// <returns>The spawned ARC, or null when it does not stand or the raid spawned <see cref="MaxArcs"/> already.</returns>
    public WorldArc? SpawnMounted(ArcClass arc, Vector3D location, Rotator rotation)
    {
        ArgumentNullException.ThrowIfNull(arc);
        if (_arcs.Count >= MaxArcs || MovementOf(arc) is not ArcStandingProfile standing)
        {
            return null;
        }

        const double Ahead = 1000;
        Double3 ahead = Double3.From(location) + ArcHoverMath.Rotate(ArcHoverMath.FromRotator(rotation), new Double3(Ahead, 0, standing.GunHeight));
        WorldArc spawned = new(_arcs.Count, arc, FirstGuid + (GuidStride * (ulong)_arcs.Count), location, rotation);
        return AddGround(spawned, standing, rotation.Yaw * Math.PI / 180, Collision, spawned.Index, new ArcPost(location, rotation, [ahead.ToVector3D()], false), mounted: true);
    }

    // Adds an ARC that does not fly at its place; one that stands takes its place at its post, or on the surface below it,
    // unless something holds it there.
    private WorldArc AddGround(WorldArc arc, IArcMovement movement, double yaw, CollisionWorld? collision, int seed, ArcPost? post = null, ArcHomePoints? route = null, bool mounted = false)
    {
        if (movement is ArcStandingProfile && !mounted)
        {
            (Vector3D place, Rotator turn) = post is null
                ? ArcStanding.Mount(new ArcPost(arc.Location, new Rotator(0, yaw * 180 / Math.PI, 0), [], false), StartRise, collision)
                : ArcStanding.Mount(post, 0, collision);
            arc = arc with { Location = place, Rotation = turn };
        }

        ArcGround ground = movement switch
        {
            ArcRollingProfile rolling => new ArcRolling(rolling, arc.Location, yaw, collision, PathsOf(arc.Class), seed, _now, arc.Class.Animations?.Sides ?? [])
            {
                TransformDescriptorId = arc.Class.Blackboard.InitialState.Single(variable => variable.Slot == arc.Class.Blackboard.TransformSlot).DescriptorId,
            },
            ArcStandingProfile standing => new ArcStanding(standing, arc.Class.WreckBody, arc.Location, arc.Rotation, post, collision),
            ArcCrawlingProfile crawling => new ArcCrawling(crawling, arc.Class.WreckBody, arc.Location, yaw, collision, PathsOf(arc.Class), seed),
            ArcWalkingProfile walking when _builds[arc.Class].Walker is { } walker =>
                new ArcWalking(walking, walker, arc.Location, yaw, collision, PathsOf(arc.Class), route, seed, _builds[arc.Class].Gaits is { } gaits ? (gaits, _walkScratch) : null)
                {
                    LowerLegs = arc.Class.Feet?.LowerLegs,
                    WorldStart = _worldStart,
                    CorePartId = arc.Class.SearchedPart is { Kind: LeaperArc.CorePartKind } core ? core.PartId : null,
                },
            ArcFloatingProfile floating when arc.Class.Landing is { } landing =>
                new ArcFloating(floating, landing, arc.Class.WreckBody, arc.Location, yaw, collision, seed) { HasAbilities = _builds[arc.Class].Hazards is not null },
            ArcFloatingProfile { Ferry: { } ferry } floating when arc.Class.Docking is not null =>
                new ArcFerrying(floating, ferry, arc.Class.WreckBody, arc.Location, yaw, collision, seed, arc.Index) { HasAbilities = _builds[arc.Class].Hazards is not null },
            _ => throw new ArgumentException("Not a way to move on the ground", nameof(movement)),
        };
        _arcs.Add(arc);
        _motions.Add(Motion(arc, null, movement, collision, seed, ground));
        if (ground is ArcFerrying)
        {
            _ferries.Add(arc.Index);
        }

        return arc;
    }

    // Moves an ARC that does not fly on; a dead one's wreck piece follows it until it lies still.
    private void MoveGround(WorldArc arc, ArcMotion motion, ArcGround ground, ArcPerception perception, double now)
    {
        if (motion.Animator is { } animator)
        {
            Animate(arc, animator, motion, ground, perception, now);
        }

        // Stunned or staggering it stands still and faces no one; what is mounted somewhere does not turn at all.
        ground.Slump(motion.Staggered && !IsWreck(arc));
        ground.Limp(motion.Helpless && !IsWreck(arc));
        if (ShouldFlee is not null)
        {
            bool fleeing = !IsWreck(arc) && perception.Alertness == ArcAiState.Combat && perception.Target != 0 && ShouldFlee(arc, perception.Target);
            if (ground is ArcRolling rolling)
            {
                rolling.KeepsAway = fleeing ? s_fleeRoom : ReferenceEquals(rolling.KeepsAway, s_fleeRoom) ? null : rolling.KeepsAway;
            }
            else if (ground is ArcWalking walking)
            {
                walking.Flees = fleeing;
            }
        }

        if (!motion.Helpless)
        {
            ground.Advance(now, perception, AbilityHoldsStill(motion));
        }
        else if (ground is not ArcStanding)
        {
            ground.Advance(now, ArcPerception.None, holdsStill: true);
        }

        if (motion.SelfDestruct?.CurrentLeap is { } leap)
        {
            BumpInto(leap);
        }

        if (ground.Lost)
        {
            // It fell out of the map.
            _arcs[arc.Index] = arc with { Destroyed = true };
            return;
        }

        if (motion.Health is not { Life: ArcLife.Dead } health || motion.WreckSettled)
        {
            return;
        }

        PlaceWreck(arc, health);
        motion.WreckSettled = ground.AtRest;
    }

    // A ball opens the half that faces its target while it burns, and closes afterwards or when it dies. The cover of a
    // giant's core stays as it was when it dies: the core is searched there.
    private void Animate(WorldArc arc, ArcAnimator animator, ArcMotion motion, ArcGround ground, ArcPerception perception, double now)
    {
        bool dead = IsWreck(arc);
        animator.Stagger(motion.Staggered);
        if (!dead)
        {
            animator.Update(now, perception.Alertness);
            animator.Shoot(motion.Gun is { Fires: true });
            if (arc.Class.Animations is { OnWeapon.Count: > 0 })
            {
                foreach (IArcWeaponAbility weapon in motion.Abilities.OfType<IArcWeaponAbility>())
                {
                    animator.Follow(now, now - _worldStart, weapon.CapabilityId, weapon.Stage);
                }
            }

            if (arc.Class.Animations is { CoreCover: not null })
            {
                animator.CoverCore(now, CoreOpens(motion), motion.Stunned, motion.Shield is { View.Up: true });
            }
        }

        switch (ground)
        {
            case ArcFloating when dead:
                return;
            case ArcFloating floating:
                AnimateFloating(animator, floating, motion.Health, now - _worldStart);
                return;
            case ArcFerrying ferry:
                animator.Breach(ferry.IsHurried(now));
                return;
        }

        if (arc.Class.Animations is { Sides: { Count: > 0 } sides } && ground is ArcRolling ball)
        {
            OpenSides(animator, sides, ball, !dead && perception.Alertness == ArcAiState.Idle, now);
            return;
        }

        if (dead || motion.Flame is not { Control.Phase: not ArcFirePhase.Idle })
        {
            animator.Close();
        }
        else if (ground.Attitude is { } turned)
        {
            Vector3 along = Vector3.Transform(Vector3.UnitX, new System.Numerics.Quaternion((float)turned.X, (float)turned.Y, (float)turned.Z, (float)turned.W));
            Vector3 up = Vector3.Transform(Vector3.UnitZ, new System.Numerics.Quaternion((float)turned.X, (float)turned.Y, (float)turned.Z, (float)turned.W));
            Vector3D at = ground.Pose.Location;
            Vector3D target = perception.TargetLocation ?? perception.LastKnownLocation ?? at;
            animator.Open(up.Z >= 0, ((target.X - at.X) * along.X) + ((target.Y - at.Y) * along.Y) >= 0);
        }
    }

    // Whether what a giant does opens the cover of its core.
    private static bool CoreOpens(ArcMotion motion) => motion.Abilities.Any(static ability => ability is { Kind: ArcAbilityKind.ShockwavesAndJumps or ArcAbilityKind.Laser, Idle: false });

    // Whether an ARC fires, on the move or not, or stands still for something it does.
    private static bool Acts(ArcMotion motion) => motion.Gun is { Fires: true } || AbilityHoldsStill(motion);

    // The variables of an ARC's blackboard that not every ARC fills the same way, by slot, with the parts that are gone from its wreck; null when it has none.
    private Dictionary<int, IReadOnlyList<PendulumValue>>? Own(WorldArc arc, IReadOnlyList<int> gone)
    {
        ArcMotion motion = _motions[arc.Index];
        if (motion.Ground is not { } ground)
        {
            return motion.Animator is { } flying ? new Dictionary<int, IReadOnlyList<PendulumValue>> { [flying.Slot] = flying.Values() } : null;
        }

        Dictionary<int, IReadOnlyList<PendulumValue>> own = [];
        if (ground.Transform(ShownPose(arc), arc.Index) is { } transform)
        {
            own[arc.Class.Blackboard.TransformSlot] = transform;
        }

        if (arc.Class.PartPosesSlot is { } legs && ground.PartPoses(gone) is { } poses)
        {
            own[legs] = Lifted(arc, poses).Values();
        }

        if (arc.Class.Feet is { } slots && ground.Steps is { } steps)
        {
            (own[slots.FeetSlot], own[slots.StepCycleSlot]) = (steps.Feet.Values(), steps.Cycle.Values());
        }

        if (arc.Class.LegAnglesSlot is { } angled && ground.LegAngles is { } angles)
        {
            own[angled] = angles.Values();
        }

        if (arc.Class.FacingPartId is { } head && ground.Facing is { } facing)
        {
            int stamp = AimStamp(ArcPartFacing.StampsPerSecond, rests: false);

            // An ARC whose head aims has the one entry for it.
            IReadOnlyList<ArcGunAim> guns = TurretAim(arc).Guns;
            own[arc.Class.Blackboard.TurretAimSlot] = ArcPartFacing.TurretAim(new ArcPartFacing(head, facing, stamp),
                guns.Any(gun => gun.PartId == head) ? [.. guns.Where(gun => gun.PartId != head)] : guns);
        }

        if (arc.Class.ExplosionsSlot is { } explosions && motion is { Exploded: true, SelfDestruct: { } selfDestruct })
        {
            own[explosions] = new ArcExplosions([.. selfDestruct.Explosion.PartIds.Select(part => new ArcPartExplosion(part))]).Values();
        }

        if (motion.Animator is { } animator)
        {
            own[animator.Slot] = animator.Values();
        }

        if (arc.Class.Landing is { } landing && ground is ArcFloating floating)
        {
            AddLanding(own, landing, floating, motion.HotHull?.Heat ?? ArcHullState.Inactive);
        }

        if (arc.Class.Docking is { } docking && ground is ArcFerrying ferry)
        {
            own[docking.StateSlot] = ArcDockingStatus.Values(ferry.Status);
        }

        return own;
    }

    private static void AnimateFloating(ArcAnimator animator, ArcFloating floating, ArcHealth? health, double time)
    {
        animator.Land(floating.Floater.Landing is ArcLandingState.NearlyLanded or ArcLandingState.Landed, floating.OpensCore);
        floating.Spin(time, part => health is null ? 1 : health.Health[part] / Math.Max(health.Model.Parts[part].MaxHealth, 1));
    }

    // What an ARC that lands tells of its legs, its spinners and its hull.
    private static void AddLanding(Dictionary<int, IReadOnlyList<PendulumValue>> own, ArcLandingClass landing, ArcFloating floating, ArcHullState hull)
    {
        own[landing.GearSlot] = floating.Gear.Values();
        own[landing.SpinsSlot] = floating.Spins.Values();
        own[landing.HullSlot] = ArcHullHeat.Values(hull);
    }
}
