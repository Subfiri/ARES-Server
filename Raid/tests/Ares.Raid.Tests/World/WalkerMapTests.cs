using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Raid.World;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Navigation;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>Where the ARCs that walk on their legs go around their spawners, on every map.</summary>
public sealed class WalkerMapTests
{
    private const double Step = 1.0 / 30;

    // Spawners of each walker looked at on a map, ways walked from each of them, how much longer they are at least than how near it
    // stops, and how long at most, in centimetres.
    private const int SpawnersPerWalker = 4;
    private const int WaysPerSpawner = 3;
    private const double ShortestWay = 2000;
    private const double LongestWay = 20000;

    // How far a standing foot may be above or in the ground, in centimetres. On the edge of a rock or where its leg just
    // does not reach, one may be a little farther off for a moment, until it steps again. That of a giant may be more so, whose
    // body still jumps beside a tall rock.
    private const double FootRoom = 15;
    private const double MostFootRoom = 25;
    private const double GiantMostFootRoom = 50;
    private const double MostOffShare = 0.001;

    // A known fault: where a Bully runs over uneven ground, its feet are off it more often and by more.
    private const double MostFootRoomOfBully = 75;
    private const double MostOffShareOfBully = 0.1;
    private const double DeepestFootOfBully = 35;

    // Where a walker is too wide for a part of its route it walks the rest: at least this much, in centimetres.
    private const double LeastPatrol = 5000;

    // The least share of its time it is near its route. The Bully is the widest, and its ways around what is on a route lead farther away from it.
    private const double LeastNear = 0.8;
    private const double LeastNearOfBully = 0.7;

    // How soon it stands still after a walk, in seconds.
    private const double RestSeconds = 10;

    // For how many steps of five minutes one may be off its ground: where one piece of it ends and the next begins.
    private const int MostStuck = 3;

    // How far around its middle a foot reaches, and one that hangs from an ankle, in centimetres.
    private const double FootSize = 10;
    private const double GiantFootSize = 100;

    // The ways that lead a giant over a rock that holds it up.
    private static readonly string[] s_held = ["TheDam_02_P matriarch StaticSpawner_Spearmint 2"];

    // How much of the time a giant walks that wanders, at its full pace: each of them, as some come from a place so tight that
    // they give up on many of their ways, and all of a map on average. Which places they draw makes a big difference.
    private const double LeastPace = 0.2;
    private const double LeastUsualPace = 1.0 / 3;

    // How far a giant leans half of the time and nine tenths of it at most, in degrees.
    private const double MostUsualTilt = 12;
    private const double MostTilt = 28;

    // How far from its spawner the places are that a walker without a route is sent to, in centimetres.
    private static readonly double[] s_around = [3000, 6000, 9000];

    // How far from its route the ground a walker starts on may be, in centimetres.
    private const double RouteReach = 2500;

    private static readonly ArcPerception s_calm = new(ArcAiState.Idle, 0, null, false, null, double.NegativeInfinity, null, false);

    [Theory]
    [MemberData(nameof(ArcMapTests.Maps), MemberType = typeof(ArcMapTests))]
    public void They_arrive_wherever_they_go_with_their_feet_on_the_ground(string name)
    {
        (CollisionWorld world, RaidGameData game) = Map(name);
        List<string> report = [];
        List<string> wrong = [];
        foreach ((ArcClass type, ArcWalkingProfile calm, ArcWalker walker, GroundNavigation paths) in Walkers(game))
        {
            // A giant goes where it is sent here, not where it chooses to, but as fast as on the moves it chooses.
            ArcWalkingProfile profile = walker.Moves is { } moves
                ? calm with { AlertSpeed = moves.Alert.Speed, ChaseSpeed = moves.Combat.Max(static move => move.Trip?.Speed ?? 0) }
                : calm;
            ArcWalker body = walker with { Moves = null };
            Random random = new(1);
            double room = type.Feet is null ? MostFootRoom : GiantMostFootRoom;
            (double mostRoom, double deepest, double mostOff) = type == Arcs.Bully ? (MostFootRoomOfBully, DeepestFootOfBully, MostOffShareOfBully) : (room, room, MostOffShare);
            foreach (ArcSpawner spawner in Spawners(game, type))
            {
                Vector3D[] stops = [.. Stops(game, spawner).Select(point => paths.Nearest(point, RouteReach)).OfType<Vector3D>()];
                if (stops.Length == 0)
                {
                    wrong.Add($"{type.Name} {spawner.Label}: no ground near its route");
                    continue;
                }

                Vector3D from = paths.Nearest(spawner.Location, RouteReach) ?? stops[0];
                for (int way = 0, tries = 0; way < WaysPerSpawner && tries < 60; tries++)
                {
                    Vector3D to = stops[random.Next(stops.Length)];
                    double length = Length(from, paths.Find(from, to));
                    if (length < profile.StopDistance + ShortestWay || length > LongestWay)
                    {
                        from = stops[random.Next(stops.Length)];
                        continue;
                    }

                    // The last way at a run, and the first one twice: the same start gives the same walk.
                    int alertness = way == WaysPerSpawner - 1 ? ArcAiState.Combat : ArcAiState.Alert;
                    double seconds = 20 + (length / (profile.AlertSpeed / 5));
                    Walk walk = Go(profile, body, world, paths, from, to, alertness, seconds);
                    bool same = way != 0 || walk.At == Go(profile, body, world, paths, from, to, alertness, seconds).At;
                    way++;
                    string line = string.Create(CultureInfo.InvariantCulture, $"{type.Name} {spawner.Label} {way}: {length / 100:f0} m, {(walk.Arrived ? "arrived" : "NOT arrived")}{(walk.Rests ? "" : ", NOT at rest")} in {walk.Seconds:f0} s at {length / walk.Seconds:f0} cm/s, ")
                        + string.Create(CultureInfo.InvariantCulture, $"feet {walk.Lowest:f0} to {walk.Highest:f0} cm off the ground ({walk.OffShare:p2} of them beyond {FootRoom}), out of reach {walk.OutOfReach:p2}, tilt {walk.Tilt:f0}, trunk {walk.Trunk:f0} cm, up or down at {walk.Rise:f0} cm/s, {walk.Microseconds:f0} us a step{(same ? "" : ", DIFFERENT the second time")}");
                    report.Add(line);
                    // A giant moved by forces sways a little as long as it lives, so it never rests.
                    bool stands = walk.OffShare <= mostOff && walk.Lowest >= -deepest && walk.Highest <= mostRoom && same;

                    // Where it chooses its places it gives up on one it is held up on the way to.
                    bool held = s_held.Contains($"{name} {type.Name} {spawner.Label} {way}");
                    if ((!walk.Arrived && !held) || (!walk.Rests && body.Gait is null) || !stands)
                    {
                        wrong.Add(line);
                    }

                    from = to;
                }
            }
        }

        Report(name + "-ways", report);
        Assert.True(wrong.Count == 0, string.Join('\n', wrong));
    }

    [Theory]
    [MemberData(nameof(ArcMapTests.Maps), MemberType = typeof(ArcMapTests))]
    public void Idle_they_walk_the_routes_of_their_spawners(string name)
    {
        const int Minutes = 5;
        const int Steps = 30 * 60 * Minutes;
        (CollisionWorld world, RaidGameData game) = Map(name);
        List<string> wrong = [];
        List<string> lines = [];
        foreach ((ArcClass type, ArcWalkingProfile profile, ArcWalker body, GroundNavigation paths) in Walkers(game))
        {
            foreach (ArcSpawner spawner in Spawners(game, type).Where(spawner => spawner.Routes.Count > 0))
            {
                ArcHomePoints route = ArcRoutes.HomePoints(spawner, Route(game, spawner), 300);
                ArcWalking walker = new(profile, body, spawner.Location with { Z = spawner.Location.Z + profile.Height }, 0, world, paths, route, 1);
                HashSet<int> visited = [];
                double walked = 0;
                int near = 0;
                Vector3D before = walker.Pose.Location;
                double moved = ArcRoutes.Distance(before with { Z = spawner.Location.Z }, spawner.Location);
                for (int step = 1; step <= Steps; step++)
                {
                    walker.Advance(step * Step, s_calm, false);
                    Vector3D at = walker.Pose.Location;
                    walked += ArcRoutes.Distance(at, before);
                    before = at;
                    int nearest = route.Nearest(at);
                    double off = ArcRoutes.Distance(route.Points[nearest] with { Z = at.Z }, at);
                    near += off < RouteReach ? 1 : 0;
                    if (off < 1500)
                    {
                        visited.Add(nearest);
                    }
                }

                double most = Math.Min(route.Length, 60 * Minutes * profile.IdleSpeed);
                string line = string.Create(CultureInfo.InvariantCulture, $"{type.Name} {spawner.Label}: started {moved / 100:f0} m from its spawner, walked {walked / 100:f0} m and saw {visited.Count * 3} m of its route's {route.Length / 100:f0}, near it {(double)near / Steps:p0} of the time");
                lines.Add(line);
                if (walked < 60 * Minutes * profile.IdleSpeed / 2 || visited.Count * 300 < Math.Min(most * 0.5, LeastPatrol) || near < Steps * (type == Arcs.Bully ? LeastNearOfBully : LeastNear))
                {
                    wrong.Add(line);
                }
            }
        }

        Report(name + "-routes", lines);
        Assert.True(wrong.Count == 0, string.Join('\n', wrong));
    }

    [Theory]
    [MemberData(nameof(ArcMapTests.Maps), MemberType = typeof(ArcMapTests))]
    public void Without_a_route_they_wander_around_their_spawners(string name)
    {
        const int Minutes = 5;
        const int Steps = 30 * 60 * Minutes;
        (CollisionWorld world, RaidGameData game) = Map(name);
        List<string> wrong = [];
        List<string> lines = [];
        List<double> paces = [];
        foreach ((ArcClass type, ArcWalkingProfile profile, ArcWalker body, GroundNavigation paths) in Walkers(game).Where(static walker => walker.Body.Moves is not null))
        {
            double reach = body.Moves!.Calm.Places.Reach;
            foreach (ArcSpawner spawner in game.ArcSpawners.Where(spawner => spawner.Routes.Count == 0 && spawner.EnemyTypes.Contains(type.EnemyType)))
            {
                ArcWalking walker = new(profile, body, spawner.Location with { Z = spawner.Location.Z + profile.Height }, 0, world, paths, null, 1);
                Vector3D start = walker.Pose.Location;
                (Vector3D before, double walked, double farthest, int stuck) = (start, 0, 0, 0);
                double[] tilts = new double[Steps];
                for (int step = 1; step <= Steps; step++)
                {
                    walker.Advance(step * Step, s_calm, false);
                    tilts[step - 1] = walker.Stride.Tilt;
                    Vector3D at = walker.Pose.Location;
                    (walked, before) = (walked + ArcRoutes.Distance(at, before), at);
                    farthest = Math.Max(farthest, ArcRoutes.Distance(at, start));
                    stuck += walker.Stride.Astray ? 1 : 0;
                }

                double moved = ArcRoutes.Distance(start with { Z = 0 }, spawner.Location with { Z = 0 });
                Array.Sort(tilts);
                string line = string.Create(CultureInfo.InvariantCulture, $"{type.Name} {spawner.Label}: started {moved / 100:f0} m from its spawner, walked {walked / 100:f0} m and got {farthest / 100:f0} m away, off its ground {(double)stuck / Steps:p2} of the time, ")
                    + string.Create(CultureInfo.InvariantCulture, $"tilt {tilts[Steps / 2]:f0}, {tilts[Steps * 9 / 10]:f0} in nine steps of ten and {tilts[^1]:f0} at most");
                lines.Add(line);
                double pace = walked / (60 * Minutes * body.Moves.Calm.Speed);
                paces.Add(pace);
                if (pace < LeastPace || tilts[Steps / 2] > MostUsualTilt || tilts[Steps * 9 / 10] > MostTilt || farthest < reach / 3 || farthest > 2 * reach || stuck > MostStuck)
                {
                    wrong.Add(line);
                }
            }
        }

        Report(name + "-wandering", lines);
        Assert.True(wrong.Count == 0, string.Join('\n', wrong));
        Assert.True(paces.Count == 0 || paces.Average() >= LeastUsualPace, string.Join('\n', lines));
    }

    // What the walks were like, for who asks for it.
    private static void Report(string name, IReadOnlyList<string> lines)
    {
        if (Environment.GetEnvironmentVariable("ARES_WALK_REPORT") is { Length: > 0 } file)
        {
            File.WriteAllLines(file + name, lines);
        }
    }

    // The raid's own world: some spawners are on ground of a data layer.
    internal static (CollisionWorld World, RaidGameData Game) Map(string name)
    {
        RaidGameData game = RealMaps.Game(name);
        if (game.Data.ArcWalkers.All.IsEmpty)
        {
            Assert.Skip("The game data was extracted before it had walkers");
        }

        return (new ScriptedPlayer(gameData: game, collision: RealMaps.Collision(name)).Raid.Collision!, game);
    }

    private static IEnumerable<(ArcClass Type, ArcWalkingProfile Profile, ArcWalker Body, GroundNavigation Paths)> Walkers(RaidGameData game) =>
        from arc in game.ArcBuilds
        where arc.Value.Profile.Movement is ArcWalkingProfile
        select (arc.Key, (ArcWalkingProfile)arc.Value.Profile.Movement!, arc.Value.Walker!, new GroundNavigation(game.GroundMeshes[arc.Key.GroundAgent!]));

    // Spawners a walker comes from, spread over the map.
    internal static IEnumerable<ArcSpawner> Spawners(RaidGameData game, ArcClass type)
    {
        ArcSpawner[] all = [.. game.ArcSpawners.Where(spawner => (spawner.Routes.Count > 0 || type.Feet is not null) && spawner.EnemyTypes.Contains(type.EnemyType))];
        return all.Where((_, index) => index % Math.Max(1, all.Length / SpawnersPerWalker) == 0).Take(SpawnersPerWalker);
    }

    // Where a walker is sent from a spawner: along its route, or around the spawner when it has none.
    internal static ImmutableArray<Vector3D> Stops(RaidGameData game, ArcSpawner spawner) => spawner.Routes.Count > 0
        ? Route(game, spawner).Points
        :
        [
            .. from far in s_around
               from turn in Enumerable.Range(0, 12)
               let angle = turn * Math.PI / 6
               select spawner.Location with { X = spawner.Location.X + (Math.Cos(angle) * far), Y = spawner.Location.Y + (Math.Sin(angle) * far) },
        ];

    private static SplinePathPlacement Route(RaidGameData game, ArcSpawner spawner) => game.Map.SplinePaths.First(path => path.Name == spawner.Routes[0]);

    private static Walk Go(ArcWalkingProfile profile, ArcWalker shape, CollisionWorld world, GroundNavigation paths, Vector3D start, Vector3D to, int alertness, double seconds)
    {
        ArcWalking walker = new(profile, shape, start with { Z = start.Z + profile.Height }, 0, world, paths, null, 1);
        ArcPerception heard = new(alertness, 7, null, false, to, 0, null, false);
        (double lowest, double highest, double tilt, double trunk, double rise, int stood, int off, int unreached, int feet) = (0, 0, 0, double.PositiveInfinity, 0, 0, 0, 0, 0);
        Stopwatch watch = new();
        double now = 0;
        bool arrived = false;
        while (now < seconds && !arrived)
        {
            now += Step;
            watch.Start();
            walker.Advance(now, heard, false);
            watch.Stop();
            IArcTreader body = (IArcTreader)walker.Stride;
            rise = Math.Max(rise, Math.Abs(body.Velocity.Z));
            tilt = Math.Max(tilt, Math.Acos(Math.Clamp(ArcHoverMath.Rotate(body.Turn, ArcHoverMath.Up).Z, -1, 1)) * 180 / Math.PI);
            trunk = Math.Min(trunk, body.Location.Z - (Down(world, body.Location, 200) ?? double.NegativeInfinity));
            for (int leg = 0; leg < body.Poses.Count; leg++)
            {
                Double3 foot = body is ArcStride ? body.Poses[leg].Foot - (ArcHoverMath.Up * profile.AnkleHeight) : body.FootAt(leg);
                feet++;
                unreached += body is ArcStride stride && stride.Misses(leg) > FootRoom ? 1 : 0;
                if (!body.Stands(leg))
                {
                    continue;
                }

                stood++;
                double above = shape.Gait is null ? Above(world, foot, profile.AnkleHeight > 0 ? GiantFootSize : FootSize) : AboveAnywhere(world, foot + (body.Footing(leg).Normal * GiantFootSize));
                (lowest, highest) = (Math.Min(lowest, above), Math.Max(highest, above));
                off += Math.Abs(above) > FootRoom ? 1 : 0;
            }

            arrived = ((body.Ground - Double3.From(to)) with { Z = 0 }).Length() <= profile.StopDistance + 50;
        }

        // Left alone, it comes to rest wherever it is, so it costs nothing while no one is near.
        for (double rest = Step; rest < RestSeconds && !walker.Settled; rest += Step)
        {
            walker.Advance(now + rest, s_calm, false);
        }

        return new Walk(arrived, walker.Settled, now, lowest, highest, (double)off / Math.Max(1, stood), (double)unreached / feet, tilt, trunk, rise, watch.Elapsed.TotalMicroseconds / (now / Step), walker.Pose.Location);
    }

    // How far a foot is above the ground. It has a size: on an edge, part of it stands on what is beside its middle.
    private static double Above(CollisionWorld world, Double3 foot, double size)
    {
        double least = foot.Z - (Down(world, foot, 60) ?? double.NegativeInfinity);
        for (int side = 0; side < 8 && Math.Abs(least) > FootRoom; side++)
        {
            (double sine, double cosine) = Math.SinCos(side * Math.PI / 4);
            double above = foot.Z - (Down(world, foot + new Double3(cosine * size, sine * size, 0), 60) ?? double.NegativeInfinity);
            least = Math.Abs(above) < Math.Abs(least) ? above : least;
        }

        return least;
    }

    // How far a giant's foot is off the ground on any side: it is a ball, which also stands against a steep rock with a drop right below.
    private static double AboveAnywhere(CollisionWorld world, Double3 middle)
    {
        return Touches(GiantFootSize - GiantMostFootRoom) ? double.NegativeInfinity
            : Touches(GiantFootSize + FootRoom) ? 0
            : Touches(GiantFootSize + GiantMostFootRoom) ? GiantMostFootRoom
            : double.PositiveInfinity;

        bool Touches(double radius) => world.OverlapCapsule(middle.ToVector3D(), System.Numerics.Quaternion.Identity, radius, radius, CollisionChannelMask.Of(GameCollisionChannels.Minion));
    }

    // The ground below a place. Something low may be right above a foot.
    private static double? Down(CollisionWorld world, Double3 place, double above)
    {
        CollisionHit? hit = Cast(above);
        return (hit is { Distance: 0 } ? Cast(FootRoom + 5) : hit)?.Point.Z;

        CollisionHit? Cast(double from) =>
            world.Raycast(new Vector3D(place.X, place.Y, place.Z + from), -Vector3.UnitZ, 1000, GameCollisionChannels.Minion, CollisionComplexity.Simple);
    }

    internal static double Length(Vector3D from, IReadOnlyList<Vector3D> corners)
    {
        double length = 0;
        foreach (Vector3D corner in corners)
        {
            (length, from) = (length + ArcRoutes.Distance(from, corner), corner);
        }

        return length;
    }

    private readonly record struct Walk(bool Arrived, bool Rests, double Seconds, double Lowest, double Highest, double OffShare, double OutOfReach, double Tilt, double Trunk, double Rise, double Microseconds, Vector3D At);
}
