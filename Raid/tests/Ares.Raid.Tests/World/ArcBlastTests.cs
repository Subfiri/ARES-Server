using System.Numerics;
using Ares.Common.Game.Players;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary><see cref="ArcBlast"/> with a blast of 60 over 3 m that goes off a little above the ground.</summary>
public sealed class ArcBlastTests
{
    private const ulong Player = 0x5151;
    private const double Precision = 1e-4;

    private static readonly PlacementFlags s_solid =
        CollisionChannelMask.Of(ArcExplosionDefaults.OcclusionTraceChannel) | CollisionChannelMask.Of(ArcExplosionDefaults.PartOcclusionTraceChannel);

    private static readonly PlayerStartCapsule s_capsule = new(92, 40);

    // The middle of a small ball on the ground.
    private static readonly Vector3D s_origin = new(0, 0, 28.5);

    private static ArcExplosion Blast => ArcSelfDestructTests.Blast;

    [Fact]
    public void A_player_next_to_it_takes_all_of_the_damage_as_area_damage()
    {
        ArcBlastPlayerHit hit = Assert.Single(Hits(null, Standing(60)).Players);

        Assert.Equal((Player, 1.0), (hit.Target, hit.Share));
        Assert.Null(hit.Hit.Zone);
        Assert.Equal(new PlayerDamagePart(ArcDamageType.Explosive, 60), Assert.Single(hit.Hit.Damage));
        double length = Math.Sqrt((60 * 60) + (63.5 * 63.5));
        Assert.Equal(60 / length, hit.Direction.X, Precision);
        Assert.Equal(63.5 / length, hit.Direction.Z, Precision);
    }

    [Theory]
    [InlineData(220, 1)]
    [InlineData(275, 0.8592)]
    [InlineData(335, 0.8)]
    [InlineData(341, 0)]
    public void The_damage_weakens_with_the_distance_to_the_body_and_ends_where_the_sphere_no_longer_touches_it(double x, double share)
    {
        IReadOnlyList<ArcBlastPlayerHit> hits = Hits(null, Standing(x)).Players;
        Assert.Equal(share, hits.Count == 0 ? 0 : hits[0].Share, 1e-3);
    }

    [Fact]
    public void Above_a_player_it_reaches_the_head_of_a_standing_one_but_not_of_a_low_one()
    {
        // Within 3 m of a standing player's head, and just over 3 m above a crouched, sliding or downed one's.
        Vector3D above = new(0, 0, 425);
        ArcBlast blast = new(null, s_capsule);
        ArcSensedPlayer[] low =
        [
            Standing(0) with { Crouched = true },
            Standing(0) with { Stance = CharacterStance.Slide },
            Standing(0) with { Stance = CharacterStance.Dbno, Status = PlayerStateStatus.Dbno },
        ];
        Assert.Single(blast.Resolve(Blast, above, [Standing(0)], []).Players);
        Assert.Empty(blast.Resolve(Blast, above, low, []).Players);
    }

    [Fact]
    public void It_hits_downed_players_and_spares_the_dead()
    {
        ArcSensedPlayer downed = Standing(60) with { Target = 1, Stance = CharacterStance.Dbno, Status = PlayerStateStatus.Dbno };
        ArcSensedPlayer dead = Standing(60) with { Target = 2, Status = PlayerStateStatus.Dead };
        Assert.Equal([Player, 1UL], Hits(null, Standing(60), downed, dead).Players.Select(hit => hit.Target));
    }

    [Fact]
    public void A_wall_shields_players_and_arcs_behind_it()
    {
        CollisionWorld wall = Wall(300);
        ArcBlastBody ball = new(4, new Vector3D(150, 0, 28.5), 28.5);
        Assert.Empty(Hits(wall, Standing(150)).Players);
        Assert.Single(Hits(wall, Standing(-150)).Players);
        Assert.Empty(new ArcBlast(wall, s_capsule).Resolve(Blast, s_origin, [], [ball]).Arcs);
        Assert.Single(new ArcBlast(null, s_capsule).Resolve(Blast, s_origin, [], [ball]).Arcs);

        ArcExplosion through = Blast with { Area = Blast.Area with { Occluded = false } };
        Assert.Single(new ArcBlast(wall, s_capsule).Resolve(through, s_origin, [Standing(150)], []).Players);
    }

    [Theory]
    [InlineData(300, false, false, true)]
    [InlineData(300, true, false, false)]
    [InlineData(300, true, true, true)]
    [InlineData(100, false, true, false)]
    public void A_wave_without_damage_reaches_the_bodies_its_sphere_touches(double radius, bool wall, bool throughWalls, bool reaches)
    {
        ArcBlastBody ball = new(4, new Vector3D(250, 0, 28.5), 28.5);
        BlastReach reach = new ArcBlast(wall ? Wall(300) : null, s_capsule).Around(s_origin, radius, throughWalls, [Standing(200)], [ball]);
        Assert.Equal(reaches ? [new ReachedPlayer(Player, new Vector3D(200, 0, 63.5))] : [], reach.Players);
        Assert.Equal(reaches ? [new ReachedArc(4, new Vector3D(250, 0, 0))] : [], reach.Arcs);
    }

    [Fact]
    public void Collision_that_does_not_block_the_damage_shields_nobody() =>
        Assert.Single(Hits(Wall(300, CollisionChannelMask.Of(GameCollisionChannels.PlayerPawn)), Standing(150)).Players);

    [Fact]
    public void Low_cover_shields_a_crouched_player_but_not_the_head_of_a_standing_one()
    {
        CollisionWorld cover = Wall(105);
        Assert.Single(Hits(cover, Standing(150)).Players);
        Assert.Empty(Hits(cover, Standing(150) with { Crouched = true }).Players);
    }

    [Theory]
    [InlineData(300, 150, null, 0)]
    [InlineData(105, 150, null, 0.3)]
    [InlineData(105, 150, 0.4, 0.4)]
    [InlineData(20, 150, null, 1)]
    [InlineData(20, 150, 0.4, 1)]
    [InlineData(300, 60, null, 1)]
    public void Cover_takes_part_of_a_blast_from_a_ball(double height, double x, double? head, double share)
    {
        // Behind the low wall only the line to the head is clear, which some blasts weigh in their own way; one who touches the
        // ball has no cover from it.
        BlastSource source = new(50, 1, 1, 0.9) { Lines = head is { } own ? new BlastLines(0.5, own, 0.1) : null };
        ArcExplosion ball = Blast with { Area = Blast.Area with { Source = source } };
        IReadOnlyList<ArcBlastPlayerHit> hits = new ArcBlast(Wall(height), s_capsule).Resolve(ball, new Vector3D(0, 0, 52), [Standing(x)], []).Players;
        Assert.Equal(share, hits.Count == 0 ? 0 : hits[0].Share, 1e-3);
    }

    [Fact]
    public void A_ball_runs_into_whom_it_touches_on_its_way_and_not_through_a_wall()
    {
        ArcSensedPlayer[] players = [Standing(150), Standing(400) with { Target = 1 }, Standing(150) with { Target = 2, Status = PlayerStateStatus.Dead }];
        Assert.Empty(Touched(null, 30));
        Assert.Equal([Player], Touched(null, 45));
        Assert.Equal([Player, 1UL], Touched(null, 300));
        Assert.Empty(Touched(Wall(300), 45));
        return;

        List<ulong> Touched(CollisionWorld? collision, double to)
        {
            List<(ulong Target, Vector3D Middle)> hits = [];
            new ArcBlast(collision, s_capsule).Ram(new Vector3D(0, 0, 52), new Vector3D(to, 0, 52), 75, players, hits);
            return [.. hits.Select(hit => hit.Target)];
        }
    }

    [Fact]
    public void An_arc_takes_the_share_for_the_distance_to_its_surface()
    {
        ArcBlastBody[] arcs = [new(1, new Vector3D(0, 100, 28.5), 50), new(2, new Vector3D(0, 340, 28.5), 70), new(3, new Vector3D(0, 340, 28.5), 30)];
        IReadOnlyList<ArcBlastArcHit> hits = new ArcBlast(null, s_capsule).Resolve(Blast, s_origin, [], arcs).Arcs;

        Assert.Equal([1, 2], hits.Select(hit => hit.Index));
        Assert.Equal(1, hits[0].Share, Precision);
        Assert.Equal(0.9, hits[1].Share, Precision);
        Assert.Equal(new Vector3D(0, 1, 0), hits[0].Direction);
    }

    [RealDataFact]
    public void On_the_dam_nearly_everything_that_stops_a_player_shields_from_a_blast_too()
    {
        MapCollision map = RealMaps.Collision(GameNames.Maps.Dam);
        BodyPlacement[] solid = [.. map.Placements.Where(placement => placement.Flags.Blocks(GameCollisionChannels.PlayerPawn))];
        double players = solid.Count(placement => placement.Flags.Blocks(ArcExplosionDefaults.OcclusionTraceChannel)
            && map.Bodies[placement.BodyIndex] is { } body && (body.UsesSimpleAsComplex || body.ComplexMeshes.Length > 0)) / (double)solid.Length;
        double arcs = solid.Count(placement => placement.Flags.Blocks(ArcExplosionDefaults.PartOcclusionTraceChannel)) / (double)solid.Length;
        Assert.True(players > 0.9 && arcs > 0.9, $"of {solid.Length} solid placements, {players:P1} shield players and {arcs:P1} shield ARCs");
    }

    [Fact]
    public void Solid_synthetic_wall_blocks_blast_to_player_behind_it_but_not_in_front()
    {
        CollisionWorld wall = Wall(height: 300);
        ArcSensedPlayer inFront = Standing(50) with { Target = 1 };
        ArcSensedPlayer behind = Standing(250) with { Target = 2 };

        ArcBlastHits hits = Hits(wall, inFront, behind);

        Assert.Contains(hits.Players, hit => hit.Target == inFront.Target);
        Assert.DoesNotContain(hits.Players, hit => hit.Target == behind.Target);
    }

    private static ArcSensedPlayer Standing(double x) => new(Player, new Vector3D(x, 0, 0), default, CharacterStance.Stand, false, LocoMode.Still, null);

    private static ArcBlastHits Hits(CollisionWorld? collision, params ArcSensedPlayer[] players) => new ArcBlast(collision, s_capsule).Resolve(Blast, s_origin, players, []);

    /// <summary>A wide wall 1 m along the X axis, 20 cm thick, of the given height.</summary>
    private static CollisionWorld Wall(double height, PlacementFlags? flags = null)
    {
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        CollisionBody box = SyntheticMaps.Body("wall", boxes: [SyntheticMaps.Box(new Vector3(10, 1000, (float)height / 2))]) with { TraceFlag = CollisionTraceFlag.SimpleAsComplex };
        builder.AddPlacement(builder.AddBody(box), cell, SyntheticMaps.At(100, 0, height / 2), flags ?? s_solid);
        return new CollisionWorld(builder.Build());
    }
}
