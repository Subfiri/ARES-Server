using Ares.Common.Game.Enemies;
using Ares.Raid.Transport;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Abilities.Hazards;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Physics;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Enemies;

/// <summary>An ARC in the raid.</summary>
/// <param name="Index">Index in <see cref="WorldArcs.All"/>.</param>
/// <param name="Class">The ARC.</param>
/// <param name="Guid">The actor (dynamic id); its attribute sets, ability system and part interactions take ids after it.</param>
/// <param name="Location">Where the actor was spawned.</param>
/// <param name="Rotation">The actor's rotation at its spawn.</param>
public sealed record WorldArc(int Index, ArcClass Class, ulong Guid, Vector3D Location, Rotator Rotation)
{
    /// <summary>The spawner it came from, or null for an ARC the operator placed by hand.</summary>
    public ArcSpawner? Spawner { get; init; }

    /// <summary>The attribute sets, in the order of its class's <see cref="ArcClass.AttributeSets"/>.</summary>
    public IReadOnlyList<ulong> AttributeSets => [.. Class.AttributeSets.Select((_, index) => Guid + WorldArcs.FirstAttributeSetOffset + (2 * (ulong)index))];

    /// <summary>The ability system component.</summary>
    public ulong AbilitySystem => Guid + WorldArcs.FirstAttributeSetOffset + (2 * (ulong)Class.AttributeSets.Count);

    /// <summary>The search interaction its wreck gets first (<see cref="Arcs.PartInteractionName"/>): of its frame, or of the part that is searched in its place.</summary>
    public ulong FrameInteraction => PartInteraction(0);

    /// <summary>The search interaction of one of its searchable parts.</summary>
    /// <param name="index">Which of its searchable parts: 0 for the first, then the others.</param>
    /// <returns>The id.</returns>
    public ulong PartInteraction(int index)
    {
        ulong interaction = AbilitySystem + 2 + (2 * (ulong)index);
        return index >= 0 && interaction < (Class.Docking is null ? BodyComponent : BreachInteraction)
            ? interaction
            : throw new ArgumentOutOfRangeException(nameof(index), index, "Past the ids of an ARC");
    }

    /// <summary>Its item container component (<see cref="ArcItemContainer"/>).</summary>
    public ulong ItemContainer => Guid + WorldArcs.ItemContainerOffset;

    /// <summary>The component of its dome (<see cref="ArcDome"/>), which only some ARCs have.</summary>
    public ulong Dome => ItemContainer - 2;

    /// <summary>The component that tells clients which of its parts are stunned (<see cref="ArcHealthService"/>).</summary>
    public ulong HealthService => Dome - 2;

    /// <summary>The component that tells clients whom it holds on to (<see cref="ArcGrabAttachment"/>), which only one that grabs players has.</summary>
    public ulong GrabAttachment => HealthService - 2;

    /// <summary>The component of its body, which clients attach the effects of its take-off to (<see cref="ArcJumpEffects"/>); only one that jumps names it.</summary>
    public ulong BodyComponent => GrabAttachment - 2;

    /// <summary>The interaction that breaches it (<see cref="ArcDockingClass.BreachComponent"/>); only one that docks at a ship has it.</summary>
    public ulong BreachInteraction => BodyComponent - 2;

    /// <summary>The actor is gone: every client that has it destroys it.</summary>
    public bool Destroyed { get; init; }

    /// <summary>Whether it is gone because it left the raid by itself, instead of being despawned.</summary>
    public bool Left { get; init; }
}

/// <summary>
/// The ARCs of a raid. An ARC placed by hand stays where it was spawned; one spawned at a spawner flies its idle
/// movement (<see cref="ArcFlight"/>). A bullet hit throws either onto its body and hover controller
/// (<see cref="ArcHitFlight"/>), which holds it where it was hit, until it is calm again, when one spawned at a spawner
/// goes back to its idle movement and one placed by hand keeps hovering where it was hit. Once it perceives a player
/// (<see cref="Perception"/>) it flies its engaged flight (<see cref="ArcEngagedFlight"/>) on that body, hits pushing it
/// the same way, until it is back at the point of its route it left, idle and calm again, when one spawned at a spawner
/// takes up its idle movement from there; one placed by hand, or one with a broken thruster, hovers there instead. Bullets, collisions and
/// self-destruct damage its parts (<see cref="ArcHealth"/>): a broken thruster leaves it in its hit flight for good, and a
/// broken frame turns it into a wreck that falls and comes to rest. None has abilities; each stays, wreck or not, until it is despawned or the
/// raid ends. Each perceives the raid's players and shows its alertness and target (<see cref="ArcAwareness"/>). Clients
/// receive an ARC's state as blackboard frames (<see cref="ArcBlackboard"/>). The ARCs are advanced and hit from one
/// thread, the raid's network thread.
/// </summary>
public sealed partial class WorldArcs
{
    /// <summary>Offset of an ARC's first attribute set from its actor id; the id between them stays unused.</summary>
    internal const ulong FirstAttributeSetOffset = 4;

    /// <summary>Ids of each ARC: its actor and everything in it, two ids apart.</summary>
    private const ulong GuidStride = 128;

    /// <summary>Most ARCs a raid spawns.</summary>
    public const int MaxArcs = 4096;

    // Static ids of the ARC class defaults and attribute set classes: clear of the other static ranges.
    private const ulong FirstExportGuid = 0x3E0001;

    // Dynamic ids of the ARCs: far above the players, ladders, loot containers and the pickups, which grow upward from
    // 0x400000 eight ids per drop and would need tens of millions of drops to get here.
    private const ulong FirstGuid = 0x10000000;

    // The ARCs' sections in the loop profile.
    private const string ProfileGroup = "arcs";

    private readonly ReplicationContext _replication;
    private readonly ObjectExports _exports;
    private readonly Dictionary<ArcClass, ulong> _archetypes = [];
    private readonly Dictionary<string, ulong> _attributeSetClasses = new(StringComparer.Ordinal);
    private readonly List<WorldArc> _arcs = [];
    private readonly List<ArcMotion> _motions = [];
    private readonly IReadOnlyDictionary<ArcClass, ArcBuild> _builds;
    private readonly ArcDamageRules _damage;
    private readonly double _worldStart;
    private double? _now;

    private readonly (LoopProfile.Timed Advance, LoopProfile.Timed Move, LoopProfile.Timed Sense, LoopProfile.Timed Fire) _sections;

    /// <summary>Creates the raid's empty set of ARCs.</summary>
    /// <param name="replication">Replication context.</param>
    /// <param name="imports">The world's static exports; packages and classes it already exports keep their ids.</param>
    /// <param name="builds">What each ARC of <see cref="Arcs.All"/> is built from; one placed by hand that has no movement does not react to hits.</param>
    /// <param name="damage">The damage rules every ARC shares.</param>
    /// <param name="collision">The map's collision, which ARCs placed by hand collide with while they react to hits.</param>
    /// <param name="worldStart">Raid clock at the start of the raid's world time, which damage events are stamped with.</param>
    /// <param name="profile">Where <see cref="Advance"/> adds the time of its parts; a private one by default.</param>
    public WorldArcs(ReplicationContext replication, WorldImports imports, IReadOnlyDictionary<ArcClass, ArcBuild> builds, ArcDamageRules damage, CollisionWorld? collision = null,
        double worldStart = 0, LoopProfile? profile = null)
    {
        _replication = replication ?? throw new ArgumentNullException(nameof(replication));
        _sections = SectionsOf(profile ?? new LoopProfile());
        ArgumentNullException.ThrowIfNull(imports);
        _builds = builds ?? throw new ArgumentNullException(nameof(builds));
        _damage = damage ?? throw new ArgumentNullException(nameof(damage));
        Collision = collision;
        _worldStart = worldStart;
        ReplicationCatalog catalog = replication.Catalog;
        Dictionary<ulong, ObjectExport> records = [];
        Dictionary<string, StaticObjectExport> packages = imports.Exports.Records.Values.OfType<StaticObjectExport>().Where(record => record.OuterGuid == 0)
            .GroupBy(record => record.Path, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        ulong next = FirstExportGuid;
        foreach (ArcClass arc in Arcs.All)
        {
            (string package, string name) = Split(arc.Class.Archetype);
            _archetypes[arc] = Add(Package(package, 0).Guid, name, 0);
        }

        uint packageChecksum = catalog.Class(ClassPaths.Package).Checksum;
        foreach (string path in Arcs.All.SelectMany(arc => arc.AttributeSets).Distinct(StringComparer.Ordinal))
        {
            _attributeSetClasses[path] = AttributeSetClass(path);
        }

        foreach (ArcClass arc in Arcs.All.Where(arc => arc.Flamethrower is not null))
        {
            (string package, string name) = Split(arc.Flamethrower!.AbilityClass);
            _flameAbilities[arc] = Add(Package(package, 0).Guid, name, 0);
        }

        _exports = new ObjectExports(records.Values);
        return;

        ulong AttributeSetClass(string path)
        {
            if (imports.Classes.TryGetValue(path, out ulong exported))
            {
                ObjectExport record = imports.Exports.Records[exported];
                records[record.Guid] = record;
                records[record.Outer] = imports.Exports.Records[record.Outer];
                return exported;
            }

            (string package, string name) = Split(path);
            uint checksum = catalog.Classes.TryGetValue(path, out ClassSchema? schema) ? schema.Checksum : 0;
            return Add(Package(package, packageChecksum).Guid, name, checksum);
        }

        StaticObjectExport Package(string path, uint checksum)
        {
            if (!packages.TryGetValue(path, out StaticObjectExport? package))
            {
                package = new StaticObjectExport(next, 0, path, checksum, false);
                next += 2;
                packages[path] = package;
            }

            records[package.Guid] = package;
            return package;
        }

        ulong Add(ulong outer, string name, uint checksum)
        {
            StaticObjectExport record = new(next, outer, name, checksum, false);
            next += 2;
            records[record.Guid] = record;
            return record.Guid;
        }
    }

    /// <summary>Every ARC of the raid, also those despawned, by index.</summary>
    public IReadOnlyList<WorldArc> All => _arcs;

    /// <summary>Static id of an ARC's class default, the archetype of its actor.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The id.</returns>
    public ulong Archetype(ArcClass arc) => _archetypes[arc];

    /// <summary>Static ids of an ARC's attribute set classes, in <see cref="ArcClass.AttributeSets"/> order.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The ids.</returns>
    public IReadOnlyList<ulong> AttributeSetClasses(ArcClass arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return [.. arc.AttributeSets.Select(path => _attributeSetClasses[path])];
    }

    /// <summary>Spawns an ARC.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="location">Where it stands; when another ARC is there, it stands beside or above that one.</param>
    /// <param name="rotation">Its rotation.</param>
    /// <returns>The spawned ARC, or null when the raid spawned <see cref="MaxArcs"/> already.</returns>
    public WorldArc? Spawn(ArcClass arc, Vector3D location, Rotator rotation)
    {
        ArgumentNullException.ThrowIfNull(arc);
        if (_arcs.Count >= MaxArcs)
        {
            return null;
        }

        IArcMovement? movement = MovementOf(arc);
        if (movement is ArcMovementProfile flying && _builds[arc].Profile.Reinforcement is { } reinforcement)
        {
            return Hover(arc, reinforcement, flying, location, rotation);
        }

        WorldArc spawned = new(_arcs.Count, arc, FirstGuid + (GuidStride * (ulong)_arcs.Count), Beside(movement, location, Collision), rotation);
        if (movement is { GroundHeight: not null })
        {
            return AddGround(spawned, movement, rotation.Yaw * Math.PI / 180, Collision, spawned.Index);
        }

        _arcs.Add(spawned);
        _motions.Add(Motion(spawned, null, movement, Collision, spawned.Index));
        return spawned;
    }

    /// <summary>
    /// Spawns an ARC at a spawner: at the home point nearest the spawner (on its route, see <see cref="ArcRoutes"/>), with
    /// no rotation, flying its idle movement; when another ARC is there, it starts beside or above that one. A spawner with
    /// several routes uses one of them, drawn with the seed.
    /// </summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="spawner">The spawner.</param>
    /// <param name="paths">The map's spline paths.</param>
    /// <param name="profile">How the ARC moves.</param>
    /// <param name="collision">The map's collision, or null.</param>
    /// <param name="seed">Seed of its route and its movement.</param>
    /// <returns>The spawned ARC, or null when the raid spawned <see cref="MaxArcs"/> already.</returns>
    public WorldArc? Spawn(ArcClass arc, ArcSpawner spawner, IReadOnlyList<SplinePathPlacement> paths, IArcMovement profile, CollisionWorld? collision, int seed)
    {
        ArgumentNullException.ThrowIfNull(arc);
        ArgumentNullException.ThrowIfNull(spawner);
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(profile);
        if (_arcs.Count >= MaxArcs)
        {
            return null;
        }

        Random random = new(seed);
        SplinePathPlacement[] routes = [.. spawner.Routes.Select(name => paths.FirstOrDefault(path => path.Name.Equals(name, StringComparison.Ordinal))).OfType<SplinePathPlacement>()];
        SplinePathPlacement? route = routes.Length == 0 ? null : routes[random.Next(routes.Length)];
        return Launch(arc, spawner, route, null, profile, collision, random);
    }

    // A new ARC's motion: its health, its senses and its weapons (seeded apart from its movement).
    private ArcMotion Motion(WorldArc arc, ArcFlight? flight, IArcMovement? movement, CollisionWorld? collision, int seed, ArcGround? ground = null)
    {
        ArcHealth health = HealthOf(arc.Class);
        ArcFireLog log = new();
        ArcCapabilitySequence sequence = new();
        ArcContactBody? contact = movement is null ? null : new ArcContactBody(arc.Index, movement);
        flight?.Avoidance = contact?.Avoidance;
        ArcMovementProfile? profile = movement as ArcMovementProfile;
        ArcGun? gun = GunOf(arc.Class, ground, sequence, log, ~seed);
        ArcFlamer? flamer = FlamerOf(arc.Class, ground, log, ~seed);
        ArcSelfDestruct? selfDestruct = SelfDestructOf(arc.Class, ground, sequence, log);
        ArcPounce? pounce = PounceOf(arc.Class, ground, movement, log);
        ArcBackup? backup = BackupOf(arc.Class, sequence, log);
        ArcCaller? caller = CallerOf(arc.Class, log, ~seed);
        ArcThrowingOff? throwingOff = ThrowingOffOf(arc.Class, ground, gun, sequence, log);
        ArcLasers? lasers = LasersOf(arc.Class, ground, gun, sequence, log, ~seed);
        ArcDeadEye? deadEye = DeadEyeOf(arc.Class, ground, sequence, log);
        IArcShield? shield = ShieldOf(arc.Class, ground, deadEye, sequence, log);
        IArcAbility?[] abilities =
        [
            gun, ShotgunOf(arc.Class, gun, ground, sequence, log, ~seed), flamer, RammingOf(arc.Class, ground, sequence, log), ShrapnelOf(arc.Class, sequence, log, ~seed), selfDestruct,
            StompingOf(arc.Class, ground, sequence, log), ShockwavesAndJumpsOf(arc.Class, ground, collision, sequence, log, ~seed), pounce, TramplingOf(arc.Class, ground), backup, caller, BodyHitsOf(arc.Class, ground),
            throwingOff, deadEye, lasers, shield, BarrageOf(arc.Class, ground, sequence, log, ~seed), .. HazardsOf(arc.Class, ground, sequence, log, ~seed),
        ];
        if (shield is not null)
        {
            _domed.Add(arc.Index);
        }

        ArcMotion motion = new(flight, profile, collision, seed, health, SensesOf(arc))
        {
            Movement = movement,
            Ground = ground,
            Hull = HullOf(arc, health, ground),
            Contact = contact,
            FireLog = log,
            Gun = gun,
            Flame = flamer,
            Abilities = [.. abilities.OfType<IArcAbility>()],
            Shield = shield,
            SelfDestruct = selfDestruct,
            Pounce = pounce,
            Caller = caller,
            Backup = backup,
            ThrowingOff = throwingOff,
            Lasers = lasers,
            DeadEye = deadEye,
            Scanner = ScannerOf(arc.Class, profile),
            Animator = arc.Class.Animations is { } animations ? new ArcAnimator(animations) : null,
            Pieces = arc.Class.Pieces.Count == 0 ? null : new ArcPieces(arc.Class.Pieces, collision, seed),
        };
        if (ground is ArcWalking { Choice: { } choice })
        {
            choice.Facts = new MoveFacts(this, arc, motion);
        }

        return motion;
    }

    /// <summary>
    /// Moves every flying or hit ARC on to a time on the raid clock. An ARC that perceives a player at its latest look
    /// flies its engaged flight; a hit ARC spawned at a spawner that has become calm goes back to its idle movement from
    /// where it is. A hit ARC takes the damage of its collisions and of its
    /// self-destruct (see <see cref="ArcDamageProfile"/>), and a wreck's debris piece follows it. On their way they give way to
    /// each other, and those that met push each other apart (<see cref="ArcContactProfile"/>). Then each ARC whose look
    /// is due looks at and listens to the players (<see cref="ArcAwareness"/>). Then the abilities of the ARCs move on, their
    /// weapons first (<see cref="ArcAbilityKind"/>); advancing again to the same time adds no fire. Last, the bullets in
    /// flight fly on and land on the players they enter (<see cref="BulletLanded"/>).
    /// </summary>
    /// <param name="now">Raid clock, in seconds.</param>
    public void Advance(double now)
    {
        using LoopProfile.Timer advance = _sections.Advance.Time();
        bool moves = now > _now;
        _now = now;
        using (_sections.Move.Time())
        {
            if (moves)
            {
                RememberDomes();
            }

            Doze(now);
            LookOut();
            for (int index = 0; index < _arcs.Count; index++)
            {
                if (_arcs[index].Destroyed || UpdateSleep(_arcs[index], _motions[index], now))
                {
                    continue;
                }

                Move(index, _motions[index], now);
            }

            Collide(now);
        }

        using (_sections.Sense.Time())
        {
            Scan(now);
            AdvanceFerries(now);
            Sense(now);
        }

        using LoopProfile.Timer fire = _sections.Fire.Time();
        for (int index = 0; index < _arcs.Count; index++)
        {
            if (!_arcs[index].Destroyed)
            {
                RecordCombat(_arcs[index], _motions[index]);
            }
        }

        UpdateAbilities(now, s_weapons);
        BurnOn(now);
        UpdateAbilities(now, s_otherAbilities);
        EndArrivals(now);
        StartWaves(now);
        Arrive(now);
        Land(now);
        FlyMissiles(now);
        AdvanceHazards(now);
        SpreadFire(now);
        RemoveEmptiedWrecks(now);
        ForgetStates();
    }

    private static (LoopProfile.Timed Advance, LoopProfile.Timed Move, LoopProfile.Timed Sense, LoopProfile.Timed Fire) SectionsOf(LoopProfile profile) =>
        (profile.Section(ProfileGroup, "advance"), profile.Section(ProfileGroup, "move"), profile.Section(ProfileGroup, "sense"), profile.Section(ProfileGroup, "fire"));

    // Moves an ARC on: its engaged flight while it perceives a player and until it is back on its route and calm, else its
    // idle movement, or its hit reaction until it is calm again. It moves by what it perceived at its latest look; held idle
    // by the operator, it perceives no one.
    private void Move(int index, ArcMotion motion, double now)
    {
        WorldArc arc = _arcs[index];
        AdvancePieces(motion, now);
        Recover(arc, motion, now);
        Steady(arc, motion, now);
        if (AdvanceLift(arc, motion, now) || (motion.Placed is not null && !IsWreck(arc)))
        {
            return;
        }

        ArcPerception perception = motion.Forced is { Alertness: ArcAiState.Idle } ? ArcPerception.None : Perception(arc);
        if (motion.Ground is { } ground)
        {
            MoveGround(arc, motion, ground, perception, now);
            return;
        }

        if (!IsWreck(arc))
        {
            motion.Animator?.Update(now, perception.Alertness);
        }

        if (motion.Leader is { } leader)
        {
            motion.Flight?.Center = Pose(_arcs[leader]).Location;
        }

        if (motion.Caller is { Phase: ArcCallerPhase.Leaving } caller && !IsWreck(arc))
        {
            Leave(arc, motion, caller, now);
            return;
        }

        if (Engage(arc, motion, perception) is { } engaged)
        {
            engaged.Shooting = AbilityHoldsStill(motion);
            engaged.CoolingDown = motion.Gun is { Control.Phase: ArcFirePhase.CoolingDown or ArcFirePhase.WindingDown };
            engaged.Advance(now, perception);
            Advanced(arc, motion, engaged.Body);
            if (!engaged.Returned || motion.Flight is not { } route || !engaged.Body.Calm)
            {
                return;
            }

            route.Resume(engaged.Body.Pose, now);
            Disengage(motion);
            motion.Hit = null;
            return;
        }

        if (motion.Hit is not { } hit)
        {
            motion.Flight?.Advance(now);
            return;
        }

        hit.Advance(now);
        Advanced(_arcs[index], motion, hit);
        if (motion.Flight is not { } flight || !hit.Calm)
        {
            return;
        }

        flight.Resume(hit.Pose, now);
        motion.Hit = null;
    }

    /// <summary>
    /// A bullet hit on an ARC. Unless it is reacting to hits already, it leaves its idle movement for its hit reaction
    /// (<see cref="ArcHitFlight"/>), which holds it where it was hit. The hit is an impulse of the force class's force (<see cref="ArcPhysicsProfile.HitImpulse"/>)
    /// at the impact point, along the shot; a wreck is knocked the same way. Only so many hits of a class push a flying ARC
    /// within a second (<see cref="ArcPhysicsProfile.HitsPerSecond"/>). Its damage is <see cref="Shoot"/>. Call it from
    /// the thread that advances the ARCs; it acts on the ARC's state as of the last <see cref="Advance"/>.
    /// </summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="impactPoint">Where the bullet hit it, in world centimetres.</param>
    /// <param name="shotDirection">The way the bullet flew (any length).</param>
    /// <param name="magnitude">The bullet's force class.</param>
    /// <returns>
    /// True when the hit pushed it; false for a despawned ARC, one without a movement profile, a hit without force or
    /// direction, or one past its limit.
    /// </returns>
    public bool ApplyBulletHit(WorldArc arc, Vector3D impactPoint, Vector3D shotDirection, ForceMagnitude magnitude)
    {
        ArgumentNullException.ThrowIfNull(arc);
        ForgetStates();
        ArcMotion motion = _motions[arc.Index];
        if (LiftOf(arc) is not null)
        {
            return false;
        }

        if (motion.Ground is { } ground)
        {
            return !_arcs[arc.Index].Destroyed && ground.Hit(shotDirection, magnitude);
        }

        double impulse = motion.Profile?.Physics.HitImpulse(magnitude) ?? 0;
        double length = Math.Sqrt((shotDirection.X * shotDirection.X) + (shotDirection.Y * shotDirection.Y) + (shotDirection.Z * shotDirection.Z));
        if (_arcs[arc.Index].Destroyed || motion.Profile is not { } profile || !(impulse > 0) || !(length > 1e-6))
        {
            return false;
        }

        if (!IsWreck(arc) && !motion.Pushes.Take(magnitude, profile.Physics.HitsPerSecond, _now ?? 0))
        {
            return false;
        }

        motion.Hit ??= HitReaction(arc, motion, profile);
        return motion.Hit.Hit(impactPoint, shotDirection, impulse);
    }

    // The engaged flight an ARC flies: its own, or a new one on its body (its hit reaction's, else one started from its pose)
    // once it perceives a player; null while it does not, or cannot (no movement profile, a wreck).
    private ArcEngagedFlight? Engage(WorldArc arc, ArcMotion motion, ArcPerception perception)
    {
        if (motion.Engaged is { } engaged)
        {
            return engaged;
        }

        if (motion.Profile is not { } profile || IsWreck(arc) || (motion.Left is null && !ArcEngagedFlight.Engages(perception)))
        {
            return null;
        }

        motion.Hit ??= HitReaction(arc, motion, profile);
        ArcEngagedSight? sight = motion.Awareness is { } awareness ? new ArcEngagedSight(Lines, awareness.Sight.StandingHeight, awareness.Sight.ConcealmentLength, awareness.Sight.CrouchedHeight) : null;
        motion.Engaged = new ArcEngagedFlight(profile, motion.Hit, motion.Flight?.Aim ?? arc.Location, motion.Collision, motion.Seed, sight) { Avoidance = motion.Contact?.Avoidance };
        return motion.Engaged;
    }

    // Ends an ARC's engaged flight, giving its body back.
    private static void Disengage(ArcMotion motion)
    {
        motion.Engaged?.Release();
        motion.Engaged = null;
    }

    /// <summary>An ARC's engaged flight while it flies one.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The flight, or null while it does not.</returns>
    public ArcEngagedFlight? EngagedFlight(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return _motions[arc.Index].Engaged;
    }

    // The hit reaction an ARC starts from its pose, carrying on with its idle movement's turn rate and holding its aim.
    private ArcHitFlight HitReaction(WorldArc arc, ArcMotion motion, ArcMovementProfile profile)
    {
        ArcPose pose = Pose(arc);
        if (motion.Flight is { } flight)
        {
            pose = pose with { AngularVelocity = new Vector3D(0, 0, flight.TurnRate) };
        }

        return new ArcHitFlight(profile, pose, motion.Flight?.Aim ?? arc.Location, motion.Collision, _now, motion.Seed);
    }

    /// <summary>An ARC's hit reaction while it lasts.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The reaction, or null while it moves its idle way.</returns>
    public ArcHitFlight? HitFlight(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return _motions[arc.Index].Hit;
    }

    /// <summary>
    /// Places an ARC at a world location and rotation and holds it there, overriding its own movement, until placed again or
    /// destroyed. For plugins and scripted choreography; a wreck still falls.
    /// </summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="location">World location, in centimetres.</param>
    /// <param name="rotation">Actor rotation, in degrees.</param>
    /// <returns>Whether it was placed (false for a destroyed ARC, a wreck, an ARC not in this set, or non-finite values).</returns>
    public bool Place(WorldArc arc, Vector3D location, Rotator rotation)
    {
        ArgumentNullException.ThrowIfNull(arc);
        if (arc.Index < 0 || arc.Index >= _arcs.Count || _arcs[arc.Index].Guid != arc.Guid
            || _arcs[arc.Index].Destroyed || IsWreck(arc)
            || !double.IsFinite(location.X) || !double.IsFinite(location.Y) || !double.IsFinite(location.Z)
            || !double.IsFinite(rotation.Pitch) || !double.IsFinite(rotation.Yaw) || !double.IsFinite(rotation.Roll))
        {
            return false;
        }

        const double Radians = Math.PI / 180;
        ArcMotion motion = _motions[arc.Index];
        motion.Lift = null;
        motion.Placed = new ArcPose(location, default, rotation.Yaw * Radians, rotation.Pitch * Radians, true, rotation.Roll * Radians);
        ForgetStates();
        return true;
    }

    /// <summary>Where an ARC is now.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>Its pose; an ARC placed by hand and never hit stays at its spawn.</returns>
    public ArcPose Pose(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        ArcMotion motion = _motions[arc.Index];
        if (motion.Placed is { } placed && !IsWreck(arc))
        {
            return placed;
        }

        ArcPose pose = motion.Ground?.Pose ?? motion.Hit?.Pose ?? motion.Flight?.Pose
            ?? new ArcPose(arc.Location, default, arc.Rotation.Yaw * Math.PI / 180, arc.Rotation.Pitch * Math.PI / 180, false);
        return LiftOf(arc) is { } lift ? pose with { Location = lift.Carried(pose.Location), Velocity = lift.Velocity } : pose;
    }

    /// <summary>Where clients have an ARC: its <see cref="Pose"/>, with the place they know of it (<see cref="ArcClass.BodyHeight"/>).</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The pose.</returns>
    public ArcPose ShownPose(WorldArc arc)
    {
        ArcPose pose = Pose(arc);
        if (arc.Class.BodyHeight <= 0)
        {
            return pose;
        }

        const double Degrees = 180 / Math.PI;
        Double3 up = ArcHoverMath.Rotate(ArcHoverMath.FromRotator(new Rotator(pose.Pitch * Degrees, pose.Yaw * Degrees, pose.Roll * Degrees)), ArcHoverMath.Up);
        return pose with { Location = (Double3.From(pose.Location) - (up * arc.Class.BodyHeight)).ToVector3D() };
    }

    /// <summary>Despawns every ARC and what they fired that is still in the air; those on their way down do not come.</summary>
    /// <returns>How many ARCs were despawned.</returns>
    public int DespawnAll()
    {
        int despawned = 0;
        _called.Clear();
        _arrivals.Clear();
        _fires.Clear();
        _missiles.Clear();
        for (int index = 0; index < _arcs.Count; index++)
        {
            if (_arcs[index].Destroyed)
            {
                continue;
            }

            _arcs[index] = _arcs[index] with { Destroyed = true };
            despawned++;
        }

        return despawned;
    }

    /// <summary>Whether an ARC is relevant to a player at a location: it exists and lies within its net cull distance.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="location">The player's location.</param>
    /// <returns>True when the player's client should have it.</returns>
    public bool Relevant(WorldArc arc, Vector3D location)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return !arc.Destroyed && ArcRoutes.Distance(Pose(arc).Location, location) <= arc.Class.NetCullDistance;
    }

    /// <summary>The static objects an ARC's channel needs: its class default, the attribute set classes and its flamethrower's ability class.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The ids.</returns>
    public IReadOnlyList<ulong> Roots(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        ulong[] roots = [Archetype(arc.Class), .. AttributeSetClasses(arc.Class)];
        return _flameAbilities.TryGetValue(arc.Class, out ulong flame) ? [.. roots, flame] : roots;
    }

    /// <summary>Exports ARC class defaults and attribute set classes by name; the client loads them.</summary>
    /// <param name="roots">Ids from <see cref="Roots"/>.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch ExportBunch(IReadOnlyList<ulong> roots) => Bunches.Exports(_exports, roots);

    /// <summary>
    /// Opens an ARC's channel: spawns the actor where it is with its roles (the client simulates it, the server is
    /// the authority), itself as instigator and the first (reset) frame of its blackboard, and creates its attribute sets.
    /// </summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="sequence">Reliable sequence number.</param>
    /// <param name="state">Its blackboard state (<see cref="State"/>), sent as the reset frame <see cref="ArcFrames.First"/>.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch OpenBunch(WorldArc arc, int channel, int sequence, IReadOnlyDictionary<int, PendulumSlot> state)
    {
        ArgumentNullException.ThrowIfNull(arc);
        ActorContentBlock actor = _replication.Encode(Arcs.ActorClass, new Dictionary<string, object?>
        {
            [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
            [PropertyNames.Role] = (ulong)NetRole.Authority,
            [PropertyNames.Instigator] = arc.Guid,
        }, new Dictionary<ulong, string> { [arc.Guid] = Arcs.ActorClass });
        actor = WorldState.Merge(actor, Frame(arc, 0, ArcFrames.First, state, new Dictionary<int, PendulumSlot>()));
        ActorSpawn spawn = new(arc.Guid, Archetype(arc.Class), 0, ShownPose(arc).Location, arc.Rotation);
        IReadOnlyList<ulong> setClasses = AttributeSetClasses(arc.Class);
        return new ActorInitialization(spawn, null, [actor])
        {
            Subobjects = [.. arc.AttributeSets.Select((guid, index) => new DynamicSubobjectContent(guid, setClasses[index], new ActorContentBlock([], 0, false), null))],
        }.ToBunch(channel, sequence, setClasses);
    }

    /// <summary>
    /// Names the ARC's ability system component, its capability service, the components that only make calls, its body, if it
    /// jumps, its dome, if it has one, and what raiders breach it at, if they can.
    /// </summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The bunch.</returns>
    public static ChannelBunch ComponentExportBunch(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        StableSubobjectExport[] components =
        [
            new(arc.AbilitySystem, arc.Guid, Arcs.AbilitySystemComponent, Arcs.AbilitySystemExportChecksum),
            ArcCapabilityService.Export(arc),
            ArcStunCalls.Export(arc),
            .. arc.Class.Crawler is null ? (StableSubobjectExport[])[] : [ArcHoldBunches.Export(arc)],
            .. arc.Class.Jumps.Count == 0 ? (StableSubobjectExport[])[] : [ArcJumpCalls.Export(arc)],
            .. !arc.Class.HasDome ? (StableSubobjectExport[])[] : [ArcDomeBunches.Export(arc)],
            .. arc.Class.Docking is null ? (StableSubobjectExport[])[] : [new StableSubobjectExport(arc.BreachInteraction, arc.Guid, ArcDockingClass.BreachComponent, ArcDockingClass.BreachExportChecksum)],
        ];
        return Bunches.Exports(new ObjectExports([new DynamicActorExport(arc.Guid), .. components]), [.. components.Select(static component => component.Guid)]);
    }

    /// <summary>Sends the ability system's actor info and the attribute sets it spawned, and the ARC's dome as it is now (<see cref="Shield"/>).</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch AbilitySystemBunch(WorldArc arc, int channel)
    {
        ArgumentNullException.ThrowIfNull(arc);
        Dictionary<ulong, string> objects = new() { [arc.Guid] = Arcs.ActorClass };
        IReadOnlyList<ulong> sets = arc.AttributeSets;
        for (int index = 0; index < sets.Count; index++)
        {
            // A set class without a replication schema is known here by its base class.
            string path = arc.Class.AttributeSets[index];
            objects[sets[index]] = _replication.Catalog.Classes.ContainsKey(path) ? path : ClassPaths.AttributeSet;
        }

        ActorContentBlock content = _replication.Encode(Arcs.AbilitySystemClass, new Dictionary<string, object?>
        {
            [PropertyNames.OwnerActor] = arc.Guid,
            [PropertyNames.AvatarActor] = arc.Guid,
            [PropertyNames.SpawnedAttributes] = sets.Select(guid => (object?)guid).ToArray(),
        }, objects);
        StableSubobjectContent? dome = Shield(arc) is { } shield ? ArcDomeBunches.Opening(_replication, arc, shield, DomeSeconds(arc)) : null;
        return Bunches.Actor(channel, writer =>
        {
            new StableSubobjectContent(arc.AbilitySystem, content).Write(writer);
            dome?.Write(writer);
        });
    }

    // How an ARC moves: its idle movement (none when placed by hand), what shapes its hit reactions (no profile: it does
    // not react), the seed of its reactions, while it reacts to hits its reaction, and its health (none: it takes no damage).
    // What it perceives (none: its sight cone is empty and it perceives no one) and how, the alertness the operator holds it
    // at (and where the held target was then), its combat record, its engaged flight while it flies one, and its weapon fire.
    private sealed class ArcMotion(ArcFlight? flight, ArcMovementProfile? profile, CollisionWorld? collision, int seed, ArcHealth? health,
        ArcAwareness? senses)
    {
        public ArcAwarenessProfile? Awareness => Senses?.Profile;

        public ArcAwareness? Senses { get; } = senses;

        public ArcForcedAlertness? Forced { get; set; }

        public Vector3D? ForcedAt { get; set; }

        // Whether it sleeps because no player is near.
        public bool Dormant { get; set; }

        // Whether it slept when it was last its turn to move.
        public bool Slept { get; set; }

        public int CombatRecord { get; set; }

        public ArcHealth? Health { get; } = health;

        // What killed it; null while it lives.
        public ArcDeathCause? DiedOf { get; set; }

        public ArcFlight? Flight { get; } = flight;

        public ArcMovementProfile? Profile { get; } = profile;

        // How it moves, flying or not; null for an ARC that cannot.
        public IArcMovement? Movement { get; init; }

        // What moves an ARC that does not fly, which stands in for Flight, Hit and Engaged.
        public ArcGround? Ground { get; init; }

        // The operator's lift that carries it, up in the air or about to; null for any other.
        public ArcLift? Lift { get; set; }

        // Pose forced by a plugin for scripted choreography; null while normal movement runs.
        public ArcPose? Placed { get; set; }

        public CollisionWorld? Collision { get; } = collision;

        public int Seed { get; } = seed;

        public ArcHitFlight? Hit { get; set; }

        // The fire an incendiary round set to it; null while it does not burn.
        public ArcBurn? Burn { get; set; }

        // The hits that pushed it lately.
        public ArcHitLimiter Pushes { get; } = new();

        // When its stun is over; negative infinity while it has none.
        public double StunnedUntil { get; set; } = double.NegativeInfinity;

        public bool Stunned => !double.IsNegativeInfinity(StunnedUntil);

        // When its stagger is over; negative infinity while it has none.
        public double StaggeredUntil { get; set; } = double.NegativeInfinity;

        // When its Tracker Rounds mark is over; negative infinity while unmarked.
        public double TaggedUntil { get; set; } = double.NegativeInfinity;

        public bool Staggered => !double.IsNegativeInfinity(StaggeredUntil);

        // Whether it can do nothing by itself.
        public bool Helpless => Stunned || Staggered;

        // What its abilities take the health of its parts to be while it is stunned or staggers: none of them works.
        public double[] StunnedHealth => field ??= new double[Health?.Health.Count ?? 0];

        // While it is engaged, its engaged flight, which pilots Hit.
        public ArcEngagedFlight? Engaged { get; set; }

        // Where it was when last looked at, for the log.
        public ArcWatch Watch { get; } = new();

        // Whether its wreck's piece was placed where its wreck fell asleep.
        public bool WreckSettled { get; set; }

        // What clients are told of its weapon fire.
        public ArcFireLog FireLog { get; init; } = new();

        // The parts that come off it; none for an ARC that stays whole.
        public ArcPieces? Pieces { get; init; }

        // The shapes of its parts; none for one that does not walk.
        public ArcHull? Hull { get; init; }

        // Its body among the other ARCs; none without a movement profile.
        public ArcContactBody? Contact { get; init; }

        // When a collision with another ARC last counted for damage, and how hard it was.
        public (double Time, double Speed) LastCollision { get; set; } = (double.NegativeInfinity, 0);

        // Its gun, mortar or launcher; none for an ARC that does not fire.
        public ArcGun? Gun { get; init; }

        // Its flamethrower; none for an ARC without one.
        public ArcFlamer? Flame { get; init; }

        // Its abilities.
        public IArcAbility[] Abilities { get; init; } = [];

        // Its hull that heats up under who stands on it; null for an ARC without one.
        public ArcHullHeating? HotHull => field ??= Array.Find(Abilities, static ability => ability is ArcHullHeating) as ArcHullHeating;

        // Its dome; null for an ARC without one.
        public IArcShield? Shield { get; init; }

        // The self-destruct among them, and whether it blew itself up; none for an ARC that does not.
        public ArcSelfDestruct? SelfDestruct { get; init; }

        // Bully enrage state after a critical part break.
        public BullyEnrageState? BullyEnrage { get; set; }

        public bool Exploded { get; set; }

        // Its lasers; none for an ARC without any.
        public ArcLasers? Lasers { get; init; }

        // Its laser for several targets; none for an ARC without one.
        public ArcDeadEye? DeadEye { get; init; }

        // Its jumps, climbs and grabs; none for an ARC that does not crawl.
        public ArcPounce? Pounce { get; init; }

        // The animations clients are told to play; none for an ARC without any.
        public ArcAnimator? Animator { get; init; }

        // Its alert and call, and where its scanner points; none for an ARC that calls no others in. Once it leaves the
        // raid, where and when it set off.
        public ArcCaller? Caller { get; init; }

        public ArcScanner? Scanner { get; init; }

        // Its call for others to its side; none for an ARC without one. And the index of the ARC that called it to its
        // side; none for one that came by itself.
        public ArcBackup? Backup { get; init; }

        public int? Leader { get; set; }

        // What throws players off who stand on it, which counts how much they hurt it; none for an ARC that does not.
        public ArcThrowingOff? ThrowingOff { get; init; }

        public (Vector3D From, double Since)? Left { get; set; }
    }

    private static (string Outer, string Name) Split(string path)
    {
        int dot = path.LastIndexOf('.');
        return (path[..dot], path[(dot + 1)..]);
    }

    /// <summary>A blackboard frame of an ARC: a reset when there is no baseline, otherwise a delta from it.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="baseline">Frame number the delta is coded against (0 for a reset).</param>
    /// <param name="frame">The frame's number.</param>
    /// <param name="state">The frame's state.</param>
    /// <param name="previous">The baseline's state (empty for a reset).</param>
    /// <returns>The actor content (the blackboard field).</returns>
    public static ActorContentBlock Frame(WorldArc arc, uint baseline, uint frame, IReadOnlyDictionary<int, PendulumSlot> state, IReadOnlyDictionary<int, PendulumSlot> previous)
    {
        ArgumentNullException.ThrowIfNull(arc);
        ArcBlackboard blackboard = arc.Class.Blackboard;
        BitWriter payload = new();
        ArcFrames.Write(payload, baseline, frame, state, previous);
        return ActorContentBlock.OfFields(blackboard.FieldCount, new ActorFieldPayload(blackboard.Field, payload.ToArray(), payload.Length));
    }
}
