using Ares.Common.Game.Enemies;
using Ares.Raid.World;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Navigation;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests.World;

/// <summary>The walking ARCs fight a player at their own spawners, on the ground of every map.</summary>
public sealed class WalkerFightTests
{
    private const double Step = 1.0 / 30;
    private const ulong Player = 0x5151;

    // How far from it the player stands, in centimetres, beyond the feet of a giant, which sees farther, and how high eyes are above the ground.
    private const double Near = 1200;
    private const double Far = 2000;
    private const double GiantRoom = 1500;
    private const double GiantFar = 4800;
    private const double Eyes = 150;

    // How fast one runs whom a giant is to notice, in centimetres per second.
    private const double RunSpeed = 500;

    // How far the ground may be from that on which a walker finds its way, and from that of a giant, in centimetres.
    private const double GroundReach = 150;
    private const double GiantGroundReach = 1000;

    // Each of them and the lower part of one of its legs.
    private static readonly (ArcClass Type, string LowerLeg)[] s_walkers = [(Arcs.Leaper, "LowerLeg_L_01"), (Arcs.Bastion, "LowerLeg_01_L_01"),
        (Arcs.Bombardier, "LowerLeg_01_L_01"), (Arcs.Queen, "LowerLeg_01_L_01"), (Arcs.Bully, "LowerLeg_01_L"),
        (Arcs.Matriarch, "LowerLeg_01_L_01")];

    // Those that only hurt who is at their feet yet.
    private static readonly ArcClass[] s_harmless = [Arcs.Queen, Arcs.Matriarch];

    // The ground is this much further below the middle of one that stands than its height at most, in centimetres. Below a giant
    // it may be a hollow between the rocks its feet stand on, and it is up to 2.5 m higher while it runs than where it stands.
    private const double StandingRoom = 100;
    private const double GiantStandingRoom = 750;

    [Theory]
    [MemberData(nameof(ArcMapTests.Maps), MemberType = typeof(ArcMapTests))]
    public void It_notices_a_player_hurts_them_loses_a_leg_dies_and_lies_on_the_ground(string name)
    {
        RaidGameData game = RealMaps.Game(name);
        ScriptedPlayer session = new(gameData: game, collision: RealMaps.Collision(name));
        Assert.Empty(game.MissingWalkers);
        List<string> wrong = [];
        int walkers = 0;
        foreach ((ArcClass type, string leg) in s_walkers)
        {
            ArcSpawner[] spawners = [.. game.ArcSpawners.Where(spawner => spawner.EnemyTypes.Contains(type.EnemyType))];
            if (spawners.Length == 0)
            {
                continue;
            }

            walkers++;
            Assert.NotNull(game.ArcBuilds[type].Profile.Movement);
            int fought = 0;
            for (int index = 0; index < spawners.Length; index++)
            {
                if (Fight(session, game, type, leg, spawners[index], index) is not { } result)
                {
                    continue;
                }

                fought++;
                if (result.Length > 0)
                {
                    wrong.Add($"{type.Name} {spawners[index].Label}: {result}");
                }
            }

            TestContext.Current.TestOutputHelper?.WriteLine($"{name}: {fought} of {spawners.Length} {type.Name} spawners fought at");
            if (fought < (spawners.Length + 1) / 2)
            {
                wrong.Add($"only {fought} of {spawners.Length} {type.Name} spawners have a place in sight for a player");
            }
        }

        Assert.True(wrong.Count == 0, string.Join('\n', wrong));
        if (walkers == 0)
        {
            Assert.Skip("No walking ARC comes to this map");
        }
    }

    // What went wrong in a fight, empty when nothing did; null when no player can stand in its sight there.
    private static string? Fight(ScriptedPlayer session, RaidGameData game, ArcClass type, string leg, ArcSpawner spawner, int seed)
    {
        CollisionWorld world = session.Raid.Collision!;
        ArcWalkingProfile walking = (ArcWalkingProfile)game.ArcBuilds[type].Profile.Movement!;
        List<ArcSensedPlayer> players = [];
        bool hurt = false;
        WorldArcs arcs = new ArcYard
        {
            Game = game,
            Collision = world,
            Ways = game.GroundPaths(),
            Players = () => players,
            BlastLanded = _ => hurt = true,
            BulletLanded = hit => hurt |= hit.Target == Player,
        }.Build(session);
        if (arcs.Spawn(type, spawner, game.Map.SplinePaths, game.ArcPopulation.MovementOf(type)!, world, seed) is not { } arc)
        {
            return "it has no place";
        }

        double now = 0;
        Until(() => false, 2);
        if (InSight(world, new GroundNavigation(game.GroundMeshes[type.Feet is null ? type.GroundAgent! : GroundAgents.ExtraSmall]), arcs.Pose(arc), walking.Height, type.Feet is null ? (0, Far, GroundReach) : (GiantRoom, GiantFar, GiantGroundReach)) is not { } place)
        {
            return null;
        }

        // A giant roams on meanwhile, and out of the corner of its eye it only notices one so far away who moves.
        Vector3D velocity = type.Feet is null ? default : new Vector3D(RunSpeed, 0, 0);
        players.Add(new ArcSensedPlayer(Player, place, velocity, CharacterStance.Stand, false, LocoMode.Still, null) { Status = PlayerStateStatus.Alive });
        if (!Until(() => arcs.Perception(arc) is { Alertness: ArcAiState.Combat, Target: Player }, 30))
        {
            return $"it did not notice the player at {place}, from {arcs.Pose(arc).Location}";
        }

        if (!s_harmless.Contains(type) && !Until(() => hurt, 60))
        {
            return $"it did not hurt the player at {place}, from {arcs.Pose(arc).Location}";
        }

        players.Clear();
        if (arcs.Break(arc, leg) is null)
        {
            return "its leg did not break";
        }

        Until(() => false, 8);
        if (arcs.IsWreck(arc) || !OnGround(world, arcs.Pose(arc).Location, walking.Height + (type.Feet is null ? StandingRoom : GiantStandingRoom)))
        {
            return $"without a leg it is {(arcs.IsWreck(arc) ? "dead" : "off the ground")} at {arcs.Pose(arc).Location}";
        }

        if (!arcs.Kill(arc) || !Until(() => arcs.WreckAtRest(arc), 25))
        {
            return "its wreck does not come to rest";
        }

        return OnGround(world, arcs.Pose(arc).Location, 2 * walking.Belly) ? "" : $"its wreck is off the ground at {arcs.Pose(arc).Location}";

        bool Until(Func<bool> done, double seconds)
        {
            for (double end = now + seconds; now < end;)
            {
                now += Step;
                arcs.Advance(now);
                if (done())
                {
                    return true;
                }
            }

            return false;
        }
    }

    // The nearest place on its ground that it sees, ahead of it or else to a side. A giant's ground ends far from all that is
    // high, where players still stand, so one is looked for on theirs.
    private static Vector3D? InSight(CollisionWorld world, GroundNavigation paths, ArcPose pose, double height, (double Feet, double Far, double Ground) room)
    {
        Vector3D below = pose.Location with { Z = pose.Location.Z - height };
        Double3 from = Double3.From(pose.Location);
        foreach (double turn in (double[])[0, 30, -30, 60, -60, 90, -90])
        {
            (double sine, double cosine) = Math.SinCos(pose.Yaw + (turn * Math.PI / 180));
            for (double far = Near + room.Feet; far <= room.Far; far += 200)
            {
                bool giant = room.Feet > 0;
                Double3 around = (giant ? Double3.From(below) : from) + new Double3(cosine * far, sine * far, 0);
                if (paths.Nearest(around.ToVector3D(), giant ? room.Ground : 500) is not { } place || (!giant && paths.Find(below, place).Count == 0)
                    || world.Raycast(place with { Z = place.Z + room.Ground }, -System.Numerics.Vector3.UnitZ, 2 * room.Ground, GameCollisionChannels.PlayerPawn, CollisionComplexity.Simple)
                        is not { Distance: > 0 } ground)
                {
                    continue;
                }

                Double3 way = Double3.From(ground.Point) + (ArcHoverMath.Up * Eyes) - from;
                if (way.Length() >= Near * 0.8 && world.Raycast(pose.Location, way.Normalized().ToVector3(), way.Length(), GameCollisionChannels.AiVisibility, CollisionComplexity.Simple) is null)
                {
                    return ground.Point;
                }
            }
        }

        return null;
    }

    private static bool OnGround(CollisionWorld world, Vector3D at, double reach) =>
        world.Raycast(at, -System.Numerics.Vector3.UnitZ, reach, GameCollisionChannels.Minion, CollisionComplexity.Simple) is not null;
}
