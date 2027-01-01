using System.Globalization;
using System.Numerics;
using Ares.Raid.World;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests.World;

/// <summary>How walking ARCs move about near their target: to where they see it, past it and back.</summary>
public sealed class ArcManeuverTests
{
    private const double Step = 1.0 / 30;

    [Theory]
    [InlineData("bully")]
    [InlineData("bastion")]
    public void It_goes_around_a_wall_to_where_it_sees_its_target_and_fires(string name)
    {
        ArcClass type = Arcs.All.Single(arc => arc.Name == name);
        Vector3D place = WalkerYard.Place;
        WalkerYard yard = new(type, shutIn: false, WalkerYard.NeverCharges, (place with { X = place.X + 700 }, new Vector3(50, 700, 1000)));
        yard.Run(1);
        yard.Player(1400);
        yard.Fight();
        yard.Until(() => yard.Bullets.Count > 0 || yard.Blasts.Count > 0, 60);
    }

    [Theory]
    [InlineData("queen", 0, 60)]
    [InlineData("queen", 3, 120)]
    [InlineData("matriarch", 0, 60)]
    public void A_giant_goes_around_a_wall_to_where_it_sees_its_target(string name, int legsLost, double seconds)
    {
        ArcClass type = Arcs.All.Single(arc => arc.Name == name);
        Vector3D place = WalkerYard.Place;
        WalkerYard yard = new(type, shutIn: false, WalkerYard.CallsNoOne, (place with { X = place.X + 2600, Z = WalkerYard.FloorHeight + 1000 }, new Vector3(50, 600, 1000)));
        yard.Run(1);
        yard.Player(2900);
        yard.Fight();
        foreach (int weakPoint in type.ChainedParts.Keys.Order().Take(legsLost))
        {
            Assert.NotNull(yard.Arcs.Break(yard.Arc, weakPoint.ToString(CultureInfo.InvariantCulture)));
        }

        yard.Run(0.5);
        Assert.False(yard.Arcs.Perception(yard.Arc).TargetVisible);
        yard.Until(() => yard.Arcs.Perception(yard.Arc).TargetVisible, seconds);
    }

    [Fact]
    public void It_stands_still_once_it_sees_its_target()
    {
        Vector3D place = WalkerYard.Place;
        WalkerYard yard = new(Arcs.Bastion, shutIn: false, null, (place with { X = place.X + 700 }, new Vector3(50, 700, 1000)));
        yard.Run(1);
        yard.Player(1400);
        yard.Fight();
        yard.Until(() => yard.Bullets.Count > 0, 60);
        yard.Run(15);
        Vector3D stood = yard.Pose.Location;
        yard.Run(10);
        Assert.InRange(ArcRoutes.Distance(stood, yard.Pose.Location), 0, 100);
    }

    [Fact]
    public void A_bully_runs_past_its_target_and_uses_both_its_weapons()
    {
        WalkerYard yard = new(Arcs.Bully, shutIn: false, WalkerYard.NeverCharges);
        yard.Run(1);
        yard.Player(1500);
        yard.Fight();
        double farthest = 0;
        yard.Until(() =>
        {
            farthest = Math.Max(farthest, yard.Distance(1500));
            return false;
        }, 40, required: false);
        Assert.InRange(farthest, 2500, 4800);
        Assert.InRange(yard.States().Count(state => state == Arcs.Bully.Shotgun!.States.Active), 2, 20);
        Assert.InRange(yard.States().Count(state => state == BullyLauncher.States.Shot), 2, 10);
    }

    // Outside a building of Pendola Pass, out of sight of a player who stands inside.
    [Theory]
    [InlineData("bully", 9001, 23364)]
    [InlineData("bully", 8631, 21712)]
    [InlineData("bastion", 9001, 23364)]
    public void Among_buildings_it_finds_a_place_from_which_it_sees_a_player_inside(string name, double x, double y)
    {
        const ulong Player = 0x5151;
        RaidGameData game = RealMaps.Game(GameNames.Maps.PendolaPass);
        ScriptedPlayer session = new(gameData: game, collision: RealMaps.Collision(GameNames.Maps.PendolaPass));
        CollisionWorld world = session.Raid.Collision!;
        ArcSensedPlayer player = new(Player, new Vector3D(7476, 22332, -13815), default, CharacterStance.Stand, false, LocoMode.Still, null) { Status = PlayerStateStatus.Alive };
        WorldArcs arcs = new ArcYard { Game = game, Collision = world, Ways = game.GroundPaths(), Players = () => [player] }.Build(session);
        WorldArc arc = arcs.Spawn(Arcs.All.Single(type => type.Name == name), new Vector3D(x, y, -13600), default)!;
        (double seen, double farthest) = (0, 0);
        for (int frame = 1; frame <= 60 * 30; frame++)
        {
            // They shoot at it every five seconds, so it goes on fighting.
            if (frame % 150 == 1)
            {
                arcs.Provoke(arc, Player, player.Location, frame * Step);
            }

            arcs.Advance(frame * Step);
            seen += arcs.Perception(arc).TargetVisible ? Step : 0;
            farthest = Math.Max(farthest, ArcRoutes.Distance(arcs.Pose(arc).Location, player.Location));
        }

        Assert.InRange(seen, 10, 60);
        Assert.InRange(farthest, 0, 6000);
    }

    // A giant goes where it would see that player from its feet, 10 to 40 m around them. Where there is no such place it gives up
    // after half a minute and wanders on. They shot at it once: from in there they have no line to it either.
    [Theory]
    [InlineData("queen", 9500, 24400)]
    [InlineData("queen", 6000, 24500)]
    [InlineData("matriarch", 9500, 24400)]
    [InlineData("matriarch", 6000, 24500)]
    public void A_giant_goes_looking_for_a_player_in_a_building(string name, double x, double y)
    {
        const ulong Player = 0x5151;
        RaidGameData game = RealMaps.Game(GameNames.Maps.PendolaPass);
        ScriptedPlayer session = new(gameData: game, collision: RealMaps.Collision(GameNames.Maps.PendolaPass));
        ArcSensedPlayer player = new(Player, new Vector3D(7476, 22332, -13815), default, CharacterStance.Stand, false, LocoMode.Still, null) { Status = PlayerStateStatus.Alive };
        WorldArcs arcs = new ArcYard { Game = game, Collision = session.Raid.Collision!, Ways = game.GroundPaths(), Players = () => [player], Change = WalkerYard.CallsNoOne }.Build(session);
        WorldArc arc = arcs.Spawn(Arcs.All.Single(type => type.Name == name), new Vector3D(x, y, -13600), default)!;
        (double seen, double walked, double still, double longest) = (0, 0, 0, 0);
        Vector3D before = arcs.Pose(arc).Location;
        arcs.Provoke(arc, Player, player.Location, Step);
        for (int frame = 1; frame <= 100 * 30; frame++)
        {
            arcs.Advance(frame * Step);
            Vector3D at = arcs.Pose(arc).Location;
            double moved = ArcRoutes.Distance(at, before);
            bool sees = arcs.Perception(arc).TargetVisible;
            (before, walked, seen) = (at, walked + moved, seen + (sees ? Step : 0));

            // An attack is something to do too.
            still = sees || moved > 50 * Step || arcs.MoveOf(arc) is not (null or "Turn") ? 0 : still + Step;
            longest = Math.Max(longest, still);
        }

        Assert.True((seen > 10 || walked > 5000) && longest < 35, $"saw it for {seen:0.0} s, walked {walked:0} cm, had nothing to do for {longest:0.0} s");
    }

    [Fact]
    public void Where_it_would_see_them_from_nowhere_a_giant_still_turns_to_them()
    {
        const ulong Player = 0x5151;
        RaidGameData game = RealMaps.Game(GameNames.Maps.PendolaPass);
        ScriptedPlayer session = new(gameData: game, collision: RealMaps.Collision(GameNames.Maps.PendolaPass));
        ArcSensedPlayer player = new(Player, new Vector3D(7476, 22332, -13815), default, CharacterStance.Stand, false, LocoMode.Still, null) { Status = PlayerStateStatus.Alive };
        WorldArcs arcs = new ArcYard { Game = game, Collision = session.Raid.Collision!, Ways = game.GroundPaths(), Players = () => [player], Change = WalkerYard.CallsNoOne }.Build(session);
        WorldArc arc = arcs.Spawn(Arcs.Matriarch, new Vector3D(9500, 24400, -13600), default)!;
        for (int frame = 1; frame <= 40 * 30; frame++)
        {
            if (frame % 150 == 1)
            {
                arcs.Provoke(arc, Player, player.Location, frame * Step);
            }

            arcs.Advance(frame * Step);
        }

        ArcPose pose = arcs.Pose(arc);
        double off = Math.Atan2(player.Location.Y - pose.Location.Y, player.Location.X - pose.Location.X) - pose.Yaw;
        Assert.InRange(Math.Abs(Math.IEEERemainder(off, 2 * Math.PI)) * 180 / Math.PI, 0, 20);
    }
}
