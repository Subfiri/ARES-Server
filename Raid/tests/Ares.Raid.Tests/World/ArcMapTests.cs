using System.Numerics;
using Ares.Common.Game.Enemies;
using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests.World;

/// <summary>The ARCs of each map, at the map's own spawners and on its own ground.</summary>
public sealed class ArcMapTests
{
    private const double Step = 1.0 / 30;
    private const ulong Player = 0x5151;

    // Spawners looked at for each kind of ARC, spread over the map.
    private const int SpawnersPerKind = 12;

    // An ARC on the ground has some within this distance below its middle, in centimetres.
    private const double GroundReach = 400;

    /// <summary>The extracted maps; one empty name, which every test skips, without real game data.</summary>
    public static TheoryData<string> Maps => RealGameData.IsConfigured ? [.. RealGameData.Data.Maps.Select(map => map.WorldName)] : [""];

    [Theory]
    [MemberData(nameof(Maps))]
    public void Every_kind_of_ARC_comes_to_its_spawners_and_stays_on_the_ground_there(string name)
    {
        RaidGameData game = RealMaps.Game(name);
        ScriptedPlayer session = new(gameData: game, collision: RealMaps.Collision(name));

        // The raid's own world: some spawners are on ground of a data layer.
        CollisionWorld world = session.Raid.Collision!;
        Vector3D player = new(1e7, 1e7, 0);
        WorldArcs arcs = new ArcYard
        {
            Game = game,
            Collision = world,
            Ways = game.GroundPaths(),
            Dormancy = true,
            Players = () => [new ArcSensedPlayer(Player, player, default, CharacterStance.Stand, false, LocoMode.Still, null)],
        }.Build(session);

        List<string> lost = [];
        int spawned = 0;
        foreach (ArcClass type in Arcs.All.Where(type => game.ArcPopulation.MovementOf(type) is not null))
        {
            ArcSpawner[] spawners = [.. game.ArcSpawners.Where(spawner => spawner.EnemyTypes.Contains(type.EnemyType))];
            foreach (ArcSpawner spawner in spawners.Where((_, index) => index % Math.Max(1, spawners.Length / SpawnersPerKind) == 0))
            {
                if (arcs.Spawn(type, spawner, game.Map.SplinePaths, game.ArcPopulation.MovementOf(type)!, world, spawned) is null)
                {
                    lost.Add($"{type.Name} has no place at {spawner.Label}");
                }

                spawned++;
            }
        }

        // First nobody is near and they go to sleep; then they are all awake, as an operator holds them.
        Run(0, 30);
        lost.AddRange(arcs.All.Where(arc => arcs.Sleeps(arc) && ArcRoutes.Distance(default, arcs.Pose(arc).Velocity) > 1)
            .Select(arc => $"{arc.Class.Name} sleeps at {ArcRoutes.Distance(default, arcs.Pose(arc).Velocity):0} cm/s"));
        int asleep = arcs.All.Count(arcs.Sleeps);
        foreach (WorldArc arc in arcs.All)
        {
            _ = arcs.ForceAlertness(arc, new ArcForcedAlertness(ArcAiState.Idle, 0));
        }

        Run(30, 60);
        lost.AddRange(arcs.All.Where(arc => arc.Destroyed || (game.ArcBuilds[arc.Class].Profile is { Flight: null, Movement: not ArcFloatingProfile } && !Grounded(arc)))
            .Select(arc => $"{arc.Class.Name} at {arcs.Pose(arc).Location}{(arc.Destroyed ? " is gone" : " is not on the ground")}"));
        TestContext.Current.TestOutputHelper?.WriteLine($"{name}: {spawned} of {arcs.All.Select(arc => arc.Class).Distinct().Count()} kinds, {asleep} asleep, budget {game.ArcPopulation.Settings.Budget.Max}; "
            + string.Join("; ", lost));
        Assert.True(spawned > 50);
        Assert.True(lost.Count == 0, string.Join("; ", lost));
        return;

        void Run(double from, double to)
        {
            for (double time = from; time < to; time += Step)
            {
                arcs.Advance(time);
            }
        }

        // A Tick may hang from a ceiling, a Turret and a Sentinel from a wall.
        bool Grounded(WorldArc arc) => arc.Class == Arcs.Tick || arc.Class == Arcs.Turret || arc.Class == Arcs.Sentinel
            || (game.ArcBuilds[arc.Class].Profile.Movement is ArcWalkingProfile walking ? Astride(arc, walking.Height) : Above(arcs.Pose(arc).Location, GroundReach));

        // A walking ARC's body is higher than others, and may be over a gap between its feet.
        bool Astride(WorldArc arc, double height) => new[] { (0, 0), (1, 0), (-1, 0), (0, 1), (0, -1) }
            .Select(side => (Side: side, At: arcs.Pose(arc).Location))
            .Any(from => Above(from.At with { X = from.At.X + (from.Side.Item1 * height), Y = from.At.Y + (from.Side.Item2 * height) }, GroundReach + height));

        bool Above(Vector3D from, double reach) => world.Raycast(from, -Vector3.UnitZ, reach, GameCollisionChannels.Minion, CollisionComplexity.Simple) is not null;
    }
}
