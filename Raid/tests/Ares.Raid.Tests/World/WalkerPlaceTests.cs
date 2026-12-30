using System.Globalization;
using Ares.Common.Game.Enemies;
using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests.World;

/// <summary>A walking ARC that ended up on a roof, a ledge or another piece of ground too small for it does not stand there for good.</summary>
public sealed class WalkerPlaceTests
{
    private const double Step = 1.0 / 30;
    private const ulong Player = 0x5151;

    // How far from it the player stands, in centimetres, and how long it has to hurt them, in seconds.
    private const double Away = 1500;
    private const double Longest = 120;

    // How near below or beside a player it cannot see it waits at most, in centimetres.
    private const double Lurks = 1300;

    [RealDataTheory]
    [InlineData("TheBlueGate_01_P", "-20856 -38245 -29787;40667 1089 -20716;-30713 -6124 -29573;13373 -34109 -20115;-21133 -37782 -29770;-37359 -19305 -30436;-17952 28097 -28008;20593 -12479 -23135")]
    [InlineData("BuriedCity_01_P", "107684 476961 -50614;71007 528780 -51403;83322 537550 -49688;101262 496434 -50655")]
    public void A_Leaper_gets_at_a_player_it_sees_or_blows_itself_up_wherever_it_is(string map, string places)
    {
        RaidGameData game = RealMaps.Game(map);
        ScriptedPlayer session = new(gameData: game, collision: RealMaps.Collision(map));
        List<string> stood = [];
        foreach (string place in places.Split(';'))
        {
            double[] at = [.. place.Split(' ').Select(part => double.Parse(part, CultureInfo.InvariantCulture))];
            for (int side = 0; side < 4; side++)
            {
                (double sine, double cosine) = Math.SinCos(side * Math.PI / 2);
                string came = Fight(session, game, new Vector3D(at[0], at[1], at[2]), new Vector3D(at[0] + (Away * cosine), at[1] + (Away * sine), at[2] + Away));
                TestContext.Current.TestOutputHelper?.WriteLine($"{map} {place} side {side}: {came}");
                if (came.StartsWith("stood", StringComparison.Ordinal))
                {
                    stood.Add($"{place} side {side}: {came}");
                }
            }
        }

        Assert.True(stood.Count == 0, string.Join('\n', stood));
    }

    [Fact]
    public void Shipped_leaper_profile_has_valid_walker_movement_bounds()
    {
        ArcProfile profile = ShippedContent.Value.ArcProfiles[Arcs.Leaper];
        Assert.NotNull(profile.Movement);
        IArcMovement movement = profile.Movement!;

        Assert.True(movement.Mass > 0);
        Assert.True(movement.IdleSpeed > 0);
        Assert.NotNull(movement.GroundHeight);
        Assert.True(movement.GroundHeight > 0);
    }

    // How it ends for a player who stands still on the ground below a place.
    private static string Fight(ScriptedPlayer session, RaidGameData game, Vector3D from, Vector3D above)
    {
        CollisionWorld world = session.Raid.Collision!;
        if (world.Raycast(above, -System.Numerics.Vector3.UnitZ, 4 * Away, GameCollisionChannels.PlayerPawn, CollisionComplexity.Simple) is not { Distance: > 0 } ground)
        {
            return "no place for a player";
        }

        bool hurt = false;
        ArcSensedPlayer[] players = [new(Player, ground.Point, default, CharacterStance.Stand, false, LocoMode.Still, null) { Status = PlayerStateStatus.Alive }];
        WorldArcs arcs = new ArcYard { Game = game, Collision = world, Ways = game.GroundPaths(), Players = () => players, BlastLanded = _ => hurt = true }.Build(session);
        WorldArc arc = arcs.Spawn(Arcs.Leaper, from, default)!;
        arcs.ForceAlertness(arc, new ArcForcedAlertness(ArcAiState.Combat, Player));
        double now = 0;
        while (now < Longest && !hurt && !arcs.IsWreck(arc))
        {
            now += Step;
            arcs.Advance(now);
        }

        string end = string.Create(CultureInfo.InvariantCulture, $"after {now:f0} s, {ArcRoutes.Distance(arcs.Pose(arc).Location, from):f0} cm from where it was");
        double off = ArcRoutes.Distance(arcs.Pose(arc).Location, ground.Point);
        return hurt ? "hurt them " + end
            : arcs.IsWreck(arc) ? "blew itself up " + end
            : !arcs.Perception(arc).TargetVisible && off <= Lurks ? string.Create(CultureInfo.InvariantCulture, $"does not see them and waits {off:f0} cm from them")
            : "stood there " + end;
    }
}
