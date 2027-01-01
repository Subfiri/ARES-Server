using System.Globalization;
using System.Numerics;
using Ares.Common.Game.Enemies;
using Ares.Common.Maps;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Enemies;

/// <summary>
/// The raid's unarmed ARCs, which alert others and may call more in (<see cref="ArcCaller"/>): they fly like the other
/// flying ARCs, one placed by hand too, but see only where their scanner points (<see cref="ArcScanner"/>). Their alert
/// reaches the ARCs around their target. A finished call brings a group that arrives a few seconds later around the place
/// below the caller, alert to its target and roaming there once it calms down; the caller then flies straight up and is
/// taken out of the raid. So does one that only accompanies others, once it fights without them.
/// </summary>
public sealed partial class WorldArcs
{
    /// <summary>Name of the log line of each alert and call of an ARC, and of what they bring.</summary>
    public const string CallEventName = "raid_arc_call";

    // How far below and above an ARC the ground and the sky are looked for, in centimetres.
    private const double GroundReach = 30000;
    private const double SkyReach = 30000;

    // How far above a player's feet a scanner looks, in centimetres.
    private const double ScannedHeight = 100;

    // How many places the called ARCs of one ring around the first share.
    private const int PlacesPerRing = 6;

    // How far beyond the height at which it is gone a leaving ARC heads, so that it does not brake before, in centimetres.
    private const double LeaveMargin = 5000;

    private readonly List<CalledArc> _called = [];

    /// <summary>Called ARCs that have yet to arrive.</summary>
    public int ArrivalsPending => _called.Count;

    /// <summary>What an ARC that calls others in is doing.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The phase, or null for any other ARC.</returns>
    public ArcCallerPhase? CallerPhase(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return _motions[arc.Index].Caller?.Phase;
    }

    private ArcScanner? ScannerOf(ArcClass arc, ArcMovementProfile? movement) =>
        _builds[arc].Profile.Reinforcement is { } profile ? new ArcScanner(profile.Scan, movement?.HoverHeight ?? 0) : null;

    // Spawns an ARC that calls others in by hand: at its flying height over the place under open sky, else at the place,
    // roaming around there.
    private WorldArc Hover(ArcClass arc, ArcReinforcementProfile profile, ArcMovementProfile movement, Vector3D location, Rotator rotation)
    {
        Vector3D above = location with { Z = location.Z + movement.HoverHeight };
        Vector3D place = UnderOpenSky(location) ? above : location;
        WorldArc spawned = Launch(arc, Around(arc, place, rotation.Yaw, profile.RoamRadius), null, null, movement, Collision, new Random(_arcs.Count));
        spawned = spawned with { Spawner = null };
        _arcs[spawned.Index] = spawned;
        return spawned;
    }

    // Turns every scanner on, and with it the sight of its ARC.
    private void Scan(double now)
    {
        for (int index = 0; index < _arcs.Count; index++)
        {
            WorldArc arc = _arcs[index];
            ArcMotion motion = _motions[index];
            if (arc.Destroyed || motion is not { Dormant: false, Scanner: { } scanner } || IsWreck(arc))
            {
                continue;
            }

            ArcPose pose = Pose(arc);
            ArcPerception perception = Perception(arc);
            Vector3D? target = perception.Alertness > ArcAiState.Idle ? perception.KnownLocation : null;
            Vector3D? focus = target is { } feet ? feet with { Z = feet.Z + ScannedHeight } : null;
            double? height = Below(pose.Location) is { } ground ? pose.Location.Z - ground : null;
            scanner.Update(now, pose, height, focus, perception is { Alertness: >= ArcAiState.Combat, Target: not 0 });
            motion.Senses?.Gaze = scanner.Gaze;
        }
    }

    bool IArcSurroundings.UnderOpenSky(Vector3D place) => UnderOpenSky(place);

    bool IArcSurroundings.Gone(int index) => Gone(index);

    bool IArcSurroundings.Abandoned(WorldArc arc) => _motions[arc.Index].Leader is { } leader && Gone(leader);

    bool IArcSurroundings.Asleep(WorldArc arc) => _motions[arc.Index].Dormant;

    void IArcSurroundings.TakeOut(WorldArc arc, double now) => TakeOut(arc, now);

    // Whether an ARC is no longer there to fight.
    private bool Gone(int index) => _arcs[index].Destroyed || IsWreck(_arcs[index]);

    // The group of an ARC are those from its spawner and the one that called it.
    int IArcSurroundings.GroupThreat(WorldArc arc, int enough)
    {
        int threat = _motions[arc.Index].Leader is { } leader && !Gone(leader) ? ArcThreat.Of(_arcs[leader].Class) : 0;
        if (threat > enough || arc.Spawner is not { } group)
        {
            return threat;
        }

        foreach (WorldArc other in _arcs)
        {
            if (other.Index != arc.Index && ReferenceEquals(other.Spawner, group) && !other.Destroyed && !IsWreck(other))
            {
                threat += ArcThreat.Of(other.Class);
            }

            if (threat > enough)
            {
                break;
            }
        }

        return threat;
    }

    /// <summary>Something other than an ARC tells every ARC around it about a player.</summary>
    /// <param name="sender">What it is, for the log.</param>
    /// <param name="place">Where it is, in world centimetres.</param>
    /// <param name="range">How far from it ARCs learn of the player, in centimetres.</param>
    /// <param name="alert">What they learn.</param>
    public void AlertAround(string sender, Vector3D place, double range, ArcGroupAlert alert)
    {
        ForgetStates();
        int reached = Alert(null, place, range, alert);
        LogCall(sender, alert.SensedAt, string.Create(CultureInfo.InvariantCulture, $"alerted {reached} ARCs around it to 0x{alert.Target:x}"));
    }

    /// <summary>Something calls the ARCs nearest to it that have nobody to fight to its place (<see cref="ArcAwareness.Follow"/>).</summary>
    /// <param name="sender">What it is, for the log.</param>
    /// <param name="place">Where it is, in world centimetres.</param>
    /// <param name="range">How far from it ARCs follow the call, in centimetres.</param>
    /// <param name="most">Most ARCs that do.</param>
    /// <param name="seconds">How long they stay on their way.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    public void CallTo(string sender, Vector3D place, double range, int most, double seconds, double now)
    {
        ForgetStates();
        (WorldArc Arc, double Distance)[] called =
        [
            .. _arcs.Where(arc => !Gone(arc.Index) && _motions[arc.Index].Senses is { Target: 0 })
                .Select(arc => (Arc: arc, Distance: ArcRoutes.Distance(Pose(arc).Location, place)))
                .Where(arc => arc.Distance <= range)
                .OrderBy(arc => arc.Distance)
                .Take(most),
        ];
        Array.ForEach(called, arc => _motions[arc.Arc.Index].Senses!.Follow(place, seconds, Pose(arc.Arc), now));
        LogCall(sender, now, string.Create(CultureInfo.InvariantCulture, $"called {called.Length} ARCs around it to ({place.X:0}, {place.Y:0}, {place.Z:0})"));
    }

    int IArcSurroundings.Alert(WorldArc sender, ulong target, Vector3D place, ArcAlertSignalProfile profile, double now) =>
        Alert(sender, place, profile.Range, new ArcGroupAlert(target, place, profile.Awareness, now));

    // An alert reaches the ARCs around a place, except the one that sends it.
    private int Alert(WorldArc? sender, Vector3D place, double range, ArcGroupAlert alert)
    {
        int reached = 0;
        foreach (WorldArc arc in _arcs)
        {
            if (arc.Index == sender?.Index || arc.Destroyed || IsWreck(arc) || _motions[arc.Index].Senses is not { } senses
                || ArcRoutes.Distance(Pose(arc).Location, place) > range)
            {
                continue;
            }

            senses.Receive(alert, Pose(arc), alert.SensedAt);
            reached++;
        }

        return reached;
    }

    void IArcSurroundings.CallIn(WorldArc caller, ArcArrivalProfile arrival, double roamRadius, ulong target, Vector3D targetPlace, double now, bool toItsSide)
    {
        Random random = new(unchecked((_motions[caller.Index].Seed * 397) ^ _arcs.Count));
        ArcCalledGroup group = Drawn(arrival.Groups, random);
        Vector3D ground = CallPlace(caller, arrival.TowardTarget, targetPlace);
        Bring(Describe(caller), group.Arcs, arrival, Around(caller.Class, ground with { Z = ground.Z + arrival.Height }, 0, roamRadius), target, targetPlace, ground, random, now,
            toItsSide ? caller.Index : null);
    }

    // Each ARC of a group gets its place on the ground around a point, and its delay, during which its trail falls there. One that
    // is to land away from its caller where there is no room for it does not come.
    // They share a spawner, so they share their alerts.
    private void Bring(string sender, IReadOnlyList<ArcClass> arcs, ArcArrivalProfile arrival, ArcSpawner spawner, ulong target, Vector3D targetPlace, Vector3D ground,
        Random random, double now, int? leader = null, SplinePathPlacement? path = null)
    {
        double turn = random.NextDouble() * 2 * Math.PI;
        Vector3D? callerGround = leader is { } calling && arrival.TowardTarget > 0 ? CallPlace(_arcs[calling], 0, targetPlace) : null;
        List<Vector3D> taken = [];
        for (int index = 0; index < arcs.Count; index++)
        {
            double delay = arrival.MinDelaySeconds + (random.NextDouble() * (arrival.MaxDelaySeconds - arrival.MinDelaySeconds));
            if (MovementOf(arcs[index]) is not { } movement)
            {
                continue;
            }

            Vector3D point = PlaceOf(index);
            Vector3D? place = callerGround is { } fallback
                ? ClearPlace(arcs[index], movement, arrival, PlaceOf, index, fallback, taken)
                : LandingPlace(movement, point with { Z = point.Z + arrival.Height }, arrival.Height, Collision);
            if (place is not { } there)
            {
                LogCall(sender, now, $"found no room for a {arcs[index].Name}");
                continue;
            }

            WorldArrival coming = Announce(arcs[index], there, now, delay);
            ArcCompanion? companion = leader is { } caller ? _motions[caller].Backup?.Expect(arcs[index]) : null;
            _called.Add(new CalledArc(coming, spawner, movement, target, targetPlace, arrival.Awareness, sender, leader, companion, path));
        }

        LogCall(sender, now, string.Create(CultureInfo.InvariantCulture, $"called {string.Join(", ", arcs.Select(arc => arc.Name))} on 0x{target:x} at ({ground.X:0}, {ground.Y:0}, {ground.Z:0})"));
        return;

        // The places around the point: the first on it, the others in rings.
        Vector3D PlaceOf(int number)
        {
            int ring = (number + PlacesPerRing - 1) / PlacesPerRing;
            double bearing = turn + (number * 2 * Math.PI / PlacesPerRing);
            double away = ring * arrival.Spacing;
            return new Vector3D(ground.X + (Math.Cos(bearing) * away), ground.Y + (Math.Sin(bearing) * away), ground.Z);
        }
    }

    private static ArcCalledGroup Drawn(IReadOnlyList<ArcCalledGroup> groups, Random random)
    {
        double pick = random.NextDouble() * groups.Sum(group => group.Weight);
        foreach (ArcCalledGroup group in groups)
        {
            pick -= group.Weight;
            if (pick < 0)
            {
                return group;
            }
        }

        return groups[^1];
    }

    // The called ARCs that are due arrive, alert to the target where it is now (where the caller knew it, once it is gone).
    private void Arrive(double now)
    {
        for (int index = 0; index < _called.Count; index++)
        {
            CalledArc called = _called[index];
            if (called.Arrival.LandsAt > now)
            {
                continue;
            }

            _called.RemoveAt(index--);
            if (_arcs.Count >= MaxArcs || (called.Leader is { } caller && Gone(caller)))
            {
                called.Companion?.Lost = true;
                continue;
            }

            WorldArc arc = Launch(called.Arrival.Class, called.Spawner, called.Path, new ArcRouteStart(called.Arrival.Location, Along(called)), called.Movement, Collision, new Random(_arcs.Count));
            _motions[arc.Index].Leader = called.Leader;
            called.Companion?.Index = arc.Index;
            Vector3D place = Players?.Invoke().FirstOrDefault(sensed => sensed.Target == called.Target) is { Target: not 0 } player ? player.Location : called.TargetPlace;
            _motions[arc.Index].Senses?.Receive(new ArcGroupAlert(called.Target, place, called.Awareness, now), Pose(arc), now);
            LogCall(called.Caller, now, string.Create(CultureInfo.InvariantCulture, $"{Describe(arc)} arrived"));
        }
    }

    // How far along its path the point nearest to where an ARC arrives is; 0 for one without a path.
    private static double Along(CalledArc called)
    {
        if (called is not { Path: { } path, Movement: ArcMovementProfile flying })
        {
            return 0;
        }

        ArcHomePoints homes = Homes(called.Spawner, path, flying);
        return homes.Distances[homes.Nearest(called.Arrival.Location)];
    }

    // Moves an ARC that made its last call: straight up from where it was, until it is taken out of the raid.
    private void Leave(WorldArc arc, ArcMotion motion, ArcCaller caller, double now)
    {
        ArcLeaveProfile leave = caller.Profile.Leave;
        Vector3D at = Pose(arc).Location;
        (Vector3D start, double since) = motion.Left ??= (at, now);
        if (at.Z - start.Z >= leave.Height || now - since >= leave.MaxSeconds)
        {
            TakeOut(arc, now);
            return;
        }

        if (Engage(arc, motion, Perception(arc)) is not { } engaged)
        {
            return;
        }

        engaged.Exit = (start.Z + leave.Height + LeaveMargin, leave.HoverSpeed);
        engaged.Advance(now, Perception(arc));
        Advanced(arc, motion, engaged.Body);
    }

    // Takes an ARC that left out of the raid.
    private void TakeOut(WorldArc arc, double now)
    {
        _arcs[arc.Index] = arc with { Destroyed = true, Left = true };
        LogCall(arc, now, "left");
    }

    // A scanner's aim: held on the point it sweeps over, or following the target the ARC fights.
    private ArcTurretAim ScannerAim(WorldArc arc, ArcScanner scanner)
    {
        ArcAiState state = AiState(arc);
        bool follows = state is { Alertness: >= ArcAiState.Combat, Target: not 0 } && !IsWreck(arc);
        int stamp = AimStamp(_motions[arc.Index].Caller?.Profile.Scan.StampPerSecond ?? 0, rests: false);
        return arc.Class.Signals is not { } signals ? ArcTurretAim.None : new ArcTurretAim([
            new ArcGunAim(signals.ScannerPartId, follows ? ArcTurretAim.Tracking : ArcTurretAim.Locked, scanner.Gaze is null ? Pose(arc).Location : scanner.AimPoint,
                (ArcTurretAim.NeutralOffset, ArcTurretAim.NeutralOffset, ArcTurretAim.NeutralOffset), stamp, follows ? state.Target : 0, arc.Class.TurretAimKind),
        ]);
    }

    // The spawner an ARC that came from none stays around.
    private ArcSpawner Around(ArcClass arc, Vector3D place, double yaw, double radius) =>
        new(string.Create(CultureInfo.InvariantCulture, $"around-{arc.Name}-{_arcs.Count}"), arc.Name, arc.EnemyType, place, yaw, string.Empty, [], [], radius, 0);

    // The height of the ground below a point; null without collision or with none in reach.
    private double? Below(Vector3D point) =>
        Collision?.GroundHeight(point.X, point.Y, point.Z, GroundReach, CollisionChannelMask.Of(GameCollisionChannels.Minion));

    private bool UnderOpenSky(Vector3D point) =>
        Collision?.WithoutFoliage.Raycast(point, Vector3.UnitZ, SkyReach, GameCollisionChannels.Minion, CollisionComplexity.Simple) is null;

    private void LogCall(WorldArc arc, double now, string what) => LogCall(Describe(arc), now, what);

    // An ARC a call or a wave brings: its arrival, how it moves, whom it is alert to, and the path it patrols if it has one.
    private sealed record CalledArc(WorldArrival Arrival, ArcSpawner Spawner, IArcMovement Movement, ulong Target, Vector3D TargetPlace, double Awareness, string Caller,
        int? Leader, ArcCompanion? Companion, SplinePathPlacement? Path);
}
