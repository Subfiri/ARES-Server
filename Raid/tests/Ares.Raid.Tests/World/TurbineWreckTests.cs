using Ares.Common.GameData;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.Tests.World;

/// <summary>A Turbine that is shot to pieces: what comes off it, when it dies and what its wreck looks like.</summary>
public sealed class TurbineWreckTests
{
    // One of the cores and the cover over it.
    private const int Core = 2;
    private const int Cover = 3;

    // The first plate of its first side.
    private const int Plate = 18;

    private const double Floor = TurbineFight.Floor;

    [Fact]
    public void It_dies_once_its_body_is_destroyed()
    {
        TurbineFight fight = new();
        fight.Run(1);
        fight.Hurt(TurbineArc.FramePartId, 3000);
        Assert.False(fight.Arcs.IsWreck(fight.Turbine));
        fight.Hurt(TurbineArc.FramePartId, 1000);
        Assert.True(fight.Arcs.IsWreck(fight.Turbine));
    }

    [Fact]
    public void A_core_has_to_lose_its_cover_first_and_counts_as_a_weak_point()
    {
        TurbineFight fight = new();
        ArcDamageModel model = fight.Arcs.Health(fight.Turbine)!.Model;
        Assert.True(model.Parts[Core].Critical);
        Assert.Equal((600.0, 50.0), (model.Parts[Core].MaxHealth, model.Parts[Cover].MaxHealth));
        fight.Hurt(Cover, 50);
        fight.Hurt(Core, 600);
        IReadOnlyList<double> health = fight.Arcs.Health(fight.Turbine)!.Health;
        Assert.Equal((0.0, 0.0), (health[Core], health[Cover]));
        Assert.True(health[TurbineArc.FramePartId] > 0);
    }

    [Fact]
    public void An_explosion_much_smaller_than_it_only_hurts_its_body()
    {
        TurbineFight fight = new();
        fight.Run(1);
        double[] before = [.. fight.Arcs.Health(fight.Turbine)!.Health];
        JumpMineBlast blast = PartBlastTests.Thrown("DA_Item_HomingMissileGrenade");
        Vector3D place = fight.Pose.Location;
        ArcExplosion explosion = new(0, "Seeker Grenade", [], 0, false, "", 0, 0, "", 0, "", [blast.Damage!], blast.Area, []);
        Assert.NotNull(fight.Arcs.Explode(explosion, place, new RoundShooter(1, 7, TurbineFight.Target, place, true), fight.Now));

        IReadOnlyList<double> health = fight.Arcs.Health(fight.Turbine)!.Health;
        Assert.InRange(health[TurbineArc.FramePartId], 1, before[TurbineArc.FramePartId] - 1);
        Assert.Equal(before[1..], health.Skip(1));
    }

    [Fact]
    public void Its_spinner_slows_down_with_its_health()
    {
        TurbineFight fight = new();
        fight.Run(1);
        double whole = Spins(fight)[0].CyclesPerSecond;
        fight.Hurt(TurbineArc.SpinnerPartId, 2500);
        fight.Run(0.1);
        double half = Spins(fight)[0].CyclesPerSecond;
        Assert.Equal(0.5, whole, 0.01);
        Assert.InRange(half, 0.2, 0.26);
        Assert.Equal(-0.1, Spins(fight)[1].CyclesPerSecond, 0.01);
    }

    [Fact]
    public void A_plate_shot_off_falls_to_the_ground_and_is_searched_there()
    {
        TurbineFight fight = new();
        fight.Run(1);
        Assert.NotNull(fight.Arcs.Break(fight.Turbine, fight.Arcs.Health(fight.Turbine)!.Model.Parts[Plate].Bone));
        fight.Run(8);
        int index = Enumerable.Range(0, WorldArcs.SearchedParts(fight.Turbine)).Single(each => fight.Arcs.SearchedPartId(fight.Turbine, each) == Plate);
        Vector3D fell = fight.Arcs.WreckLocation(fight.Turbine, index);
        Assert.InRange(fell.Z - Floor, -20, 250);
        Assert.True(fight.Arcs.Kill(fight.Turbine));
        fight.Run(12);
        Assert.InRange(ArcRoutes.Distance(fell, fight.Arcs.WreckLocation(fight.Turbine, index)), 0, 1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Destroyed_in_the_air_or_on_the_ground_it_falls_apart_into_eleven_parts_to_search(bool landed)
    {
        TurbineFight fight = new();
        fight.Until(() => landed ? fight.Landing == ArcLandingState.Landed : fight.Now >= 5, 150);
        Assert.True(fight.Arcs.Kill(fight.Turbine));
        fight.Run(20);
        Assert.True(fight.Arcs.WreckAndPartsAtRest(fight.Turbine));
        Assert.Equal(11, WorldArcs.SearchedParts(fight.Turbine));
        Vector3D[] places = [.. Enumerable.Range(0, 11).Select(index => fight.Arcs.WreckLocation(fight.Turbine, index))];
        Assert.All(places, place => Assert.InRange(place.Z - Floor, -60, 900));
        Assert.All(places, place => Assert.InRange(ArcRoutes.Distance(place, fight.Pose.Location), 0, 2500));
        Assert.All(places, (place, index) => Assert.All(places[..index], other => Assert.True(ArcRoutes.Distance(place, other) > 50)));
    }

    [Fact]
    public void With_two_legs_gone_it_does_not_land_any_more()
    {
        TurbineFight fight = new();
        ArcDamageModel model = fight.Arcs.Health(fight.Turbine)!.Model;
        foreach (ArcLandingLegParts leg in Arcs.Turbine.Landing!.Legs.Take(2))
        {
            Assert.NotNull(fight.Arcs.Break(fight.Turbine, model.Parts[leg.Upper].Bone));
        }

        bool landed = false;
        fight.Until(() => landed |= fight.Landing != ArcLandingState.InAir, 120, required: false);
        Assert.False(landed);
        Assert.False(fight.Arcs.IsWreck(fight.Turbine));
    }

    private static IReadOnlyList<ArcSpin> Spins(TurbineFight fight) => ArcSpins.Read(fight.Arcs.State(fight.Turbine)[TurbineArc.SpinsSlot].Value).Spins;
}
