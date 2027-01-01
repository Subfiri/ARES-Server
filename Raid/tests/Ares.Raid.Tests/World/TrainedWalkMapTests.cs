using System.Globalization;
using Ares.Common.Game.Enemies;
using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Enemies.Movement.Trained;
using Ares.Raid.World.Navigation;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.Tests.World;

/// <summary>ARCs that walk as they learned to, on the maps.</summary>
public sealed class TrainedWalkMapTests
{
    private const double Step = ArcWalking.StepSeconds;
    private const int WaysPerSpawner = 2;
    private const double ShortestWay = 2000;
    private const double LongestWay = 15000;

    // How far from its route the ground it starts on may be, in centimetres.
    private const double RouteReach = 2500;

    // What it may get wrong: steep ground or a rock can hold it up, from where it jumps free in a raid. The Blue Gate does that
    // to about one in ten.
    private const double LeastArrived = 0.8;

    private static readonly ArcClass[] s_walkers = [Arcs.Leaper, Arcs.Bastion, Arcs.Bombardier];

    private static readonly ArcPerception s_calm = new(ArcAiState.Idle, 0, null, false, null, double.NegativeInfinity, null, false);

    /// <summary>The ARCs and the extracted maps they walk routes on; empty names, which every test skips, without real game data.</summary>
    public static TheoryData<string, string> Walks
    {
        get
        {
            TheoryData<string, string> walks = [];
            if (!RealGameData.IsConfigured)
            {
                walks.Add("", "");
                return walks;
            }

            foreach (ArcClass arc in s_walkers)
            {
                walks.AddRange([.. ShippedContent.Value.ArcSpawners(RealGameData.Data)
                    .Where(map => map.Value.Any(spawner => spawner.Routes.Count > 0 && spawner.EnemyTypes.Contains(arc.EnemyType)))
                    .Select(static map => map.Key)
                    .Order(StringComparer.Ordinal)
                    .Select(map => new TheoryDataRow<string, string>(arc.Name, map))]);
            }

            return walks;
        }
    }

    [Theory]
    [MemberData(nameof(Walks))]
    public void It_gets_where_it_goes_and_stands_still_there(string kind, string name)
    {
        _ = RealGameData.Require();
        ArcClass arc = Arcs.Find(kind)!;
        ArcTrainedGaits gaits = TrainedWalks.Of(arc);
        (CollisionWorld world, RaidGameData game) = WalkerMapTests.Map(name);
        ArcBuild build = game.ArcBuilds[arc];
        ArcWalkingProfile profile = (ArcWalkingProfile)build.Profile.Movement!;
        GroundNavigation paths = new(game.GroundMeshes[arc.GroundAgent!]);
        Random random = new(1);
        ArcWalkScratch scratch = new();
        List<string> lines = [];
        int arrived = 0;
        foreach (ArcSpawner spawner in WalkerMapTests.Spawners(game, arc))
        {
            Vector3D[] stops = [.. WalkerMapTests.Stops(game, spawner).Select(point => paths.Nearest(point, RouteReach)).OfType<Vector3D>()];
            if (stops.Length == 0)
            {
                continue;
            }

            Vector3D start = paths.Nearest(spawner.Location, RouteReach) ?? stops[0];
            for (int way = 0, tries = 0; way < WaysPerSpawner && tries < 60; tries++)
            {
                Vector3D to = stops[random.Next(stops.Length)];
                double length = WalkerMapTests.Length(start, paths.Find(start, to));
                if (length < profile.StopDistance + ShortestWay || length > LongestWay)
                {
                    start = stops[random.Next(stops.Length)];
                    continue;
                }

                // The last way at a run.
                bool runs = way == WaysPerSpawner - 1;
                ArcWalking walker = new(profile, build.Walker!, start with { Z = start.Z + profile.Height }, 0, world, paths, null, 1, (gaits, scratch));
                (bool there, double seconds, double tilted, bool rests) = Go(walker, to, runs ? ArcAiState.Combat : ArcAiState.Alert, 20 + (length / 60), profile.StopDistance);
                arrived += there && rests ? 1 : 0;
                lines.Add(string.Create(CultureInfo.InvariantCulture, $"{spawner.Label} {(runs ? "run" : "walk")}: {length / 100:f0} m, {(there ? "arrived" : "NOT arrived")}{(rests ? "" : ", NOT at rest")} in {seconds:f0} s, on its side {tilted:f1} s"));
                start = to;
                way++;
            }
        }

        Assert.NotEmpty(lines);
        Assert.True(arrived >= LeastArrived * lines.Count, string.Join('\n', lines));
    }

    private static (bool Arrived, double Seconds, double Tilted, bool Rests) Go(ArcWalking walker, Vector3D to, int alertness, double seconds, double stop)
    {
        ArcPerception heard = new(alertness, 7, null, false, to, 0, null, false);
        double now = 0;
        int tilted = 0;
        bool arrived = false;
        while (now < seconds && !arrived)
        {
            now += Step;
            walker.Advance(now, heard, false);
            tilted += ArcHoverMath.Rotate(walker.Stride.Turn, ArcHoverMath.Up).Z < 0.5 ? 1 : 0;
            arrived = ((walker.Stride.Ground - Double3.From(to)) with { Z = 0 }).Length() <= stop + 50;
        }

        // Nobody is near.
        walker.Settles = true;
        double rest = now;
        while (rest < now + 10 && !walker.Settled)
        {
            rest += Step;
            walker.Advance(rest, s_calm, false);
        }

        return (arrived, now, tilted * Step, walker.Settled);
    }
}
