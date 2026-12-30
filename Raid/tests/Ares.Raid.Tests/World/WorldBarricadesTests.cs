using System.Numerics;
using Ares.Common.Game.Inventory;
using Ares.Common.Maps;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Inventory;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>The barricades of a raid: how one is held, what it takes, when it is gone, and that it is in the way until then.</summary>
public sealed class WorldBarricadesTests
{
    private const string Package = "/Game/Barricade";

    private static readonly RoundShooter s_owner = new(1, 100, 0, default, false);
    private static readonly RoundShooter s_ally = new(2, 101, 0, default, false);
    private static readonly RoundShooter s_enemy = new(3, 102, 0, default, false);

    /// <summary>A barricade 40 cm thick, 320 cm wide and 370 cm high whose shapes are those of <see cref="Package"/>.</summary>
    internal static BarricadeDefinition Definition { get; } = new(
        "DA_Item_Barricade", "/Game/Item.Item_C", $"{Package}.Barricade_C", 1, 0.5, true, true, true,
        new DeployPlacementRules(500, AlignWithAim: true, MostSlope: Barricades.MostSlope, GroundTrace: 350),
        new BarricadeFit(370, 100, new LocalBox(new Vector3D(0, 0, 200), new Vector3D(80, 160, 200)), new LocalBox(new Vector3D(0, 0, -10), new Vector3D(40, 300, 200)),
            [new Vector3D(8, -157, 16), new Vector3D(8, 156, 16)]),
        500, true, 0.1)
    {
        Fold = new BarricadeFold(new BunkerInteraction(StandardInteractionType.Hold, 5, 0.5, null), new Vector3D(0, 0, 200), 1, 1, "DA_Item_Barricade", 1),
    };

    [Fact]
    public void A_barricade_is_put_up_by_holding_the_button()
    {
        HandItemUse use = Assert.IsType<HandItemUse>(HandItemUse.Of(new ItemTraits(999) { Barricade = Definition }));
        Assert.Same(Definition, use.Barricade);
        Assert.Equal((true, 1.0, true, true, true, 0.5), (use.PutsDown, use.HoldDuration, use.Consumes, use.WalkOnPrimaryUse, use.BlockSprintDuringPrimaryUse, use.Cooldown));
    }

    [Fact]
    public void One_more_than_can_stand_takes_the_oldest_away()
    {
        WorldBarricades barricades = new(null, 2, (_, _) => false);
        RaidBarricade[] placed = [.. Enumerable.Range(1, 3).Select(at => barricades.Place(s_owner, Definition, default, at))];

        Assert.Equal([BarricadePhase.Removed, BarricadePhase.Standing, BarricadePhase.Standing], placed.Select(barricade => barricades.All[barricade.Index].Phase));
        Assert.Equal([1, 2], barricades.Live.Select(barricade => barricade.Index));
    }

    [Fact]
    public void It_falls_apart_a_moment_after_its_health_is_gone()
    {
        WorldBarricades barricades = new(null, 4, (_, _) => false);
        int index = barricades.Place(s_owner, Definition, default, 0).Index;
        Assert.False(barricades.Hurt(index, 0, s_enemy, 1));
        Assert.False(barricades.Hurt(index + 1, 10, s_enemy, 1));
        Assert.True(barricades.Hurt(index, 250, null, 1));
        barricades.Advance(2);
        Assert.Equal((BarricadePhase.Standing, 250.0), (barricades.All[index].Phase, barricades.All[index].Health));

        Assert.True(barricades.Hurt(index, 300, s_enemy, 2));
        barricades.Advance(2.05);
        Assert.Equal((BarricadePhase.Breaking, 0.0), (barricades.All[index].Phase, barricades.All[index].Health));
        Assert.False(barricades.Hurt(index, 10, s_enemy, 2.06));
        barricades.Advance(2.15);
        Assert.Equal(BarricadePhase.Broken, barricades.All[index].Phase);
        Assert.Empty(barricades.Live);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void Only_with_friendly_fire_does_the_squad_hurt_it(bool friendlyFire, bool hurt)
    {
        WorldBarricades barricades = new(null, 4, (owner, other) => owner <= 2 && other <= 2);
        int index = barricades.Place(s_owner, Definition with { FriendlyFire = friendlyFire }, default, 0).Index;

        Assert.Equal((hurt, hurt), (barricades.Hurt(index, 10, s_ally, 1), barricades.Hurt(index, 10, s_owner, 1)));
        Assert.True(barricades.Hurt(index, 10, s_enemy, 1));
        Assert.True(barricades.Hurt(index, 10, null, 1));
    }

    [Fact]
    public void It_is_in_the_way_until_it_falls_apart()
    {
        CollisionWorld world = World();
        WorldBarricades barricades = new(world, 4, (_, _) => false);
        Vector3D middle = new(1000, 2000, 100);
        Assert.False(ArrivalCollisionTests.Blocked(world, middle));

        // At a quarter turn it is as wide along X as it was along Y.
        RaidBarricade placed = barricades.Place(s_owner, Definition, new DeployPlacement(middle with { Z = 0 }, new Rotator(0, 90, 0)), 0);
        Assert.Single(placed.Bodies);
        Assert.True(ArrivalCollisionTests.Blocked(world, middle));
        Assert.True(ArrivalCollisionTests.Blocked(world, middle with { X = middle.X + 150 }));
        Assert.False(ArrivalCollisionTests.Blocked(world, middle with { Y = middle.Y + 150 }));
        CollisionHit hit = world.Raycast(middle with { Y = middle.Y - 500 }, Vector3.UnitY, 1000, PlacementFlags.BlocksPawn)!.Value;
        Assert.True(world.IsRaised(hit));
        Assert.Equal(480, hit.Distance, 3);
        Assert.False(world.IsRaised(world.Raycast(middle with { X = 0 }, -Vector3.UnitZ, 1000, PlacementFlags.BlocksPawn)!.Value));
        Assert.Empty(world.TakeGone());

        Assert.True(barricades.Hurt(placed.Index, 500, null, 1));
        Assert.True(ArrivalCollisionTests.Blocked(world, middle));
        barricades.Advance(1.2);
        Assert.False(ArrivalCollisionTests.Blocked(world, middle));
        Assert.Equal(placed.Bodies, world.TakeGone());
        Assert.True(world.Touches(placed.Bodies, middle, middle, 5));
        Assert.Empty(world.TakeGone());
    }

    [Fact]
    public void Each_barricade_stands_for_itself()
    {
        CollisionWorld world = World();
        WorldBarricades barricades = new(world, 2, (_, _) => false);
        RaidBarricade[] placed = [.. Enumerable.Range(0, 3).Select(index => barricades.Place(s_owner, Definition, new DeployPlacement(new Vector3D(index * 1000, 0, 0), default), index))];

        Assert.Equal([false, true, true], placed.Select(barricade => ArrivalCollisionTests.Blocked(world, barricade.Location with { Z = 100 })));
        Assert.Equal(3, placed.SelectMany(barricade => barricade.Bodies).Distinct().Count());
    }

    /// <summary>Game data from before the shapes were read still works.</summary>
    [Fact]
    public void Without_shapes_it_is_not_in_the_way()
    {
        CollisionWorld world = new(new CollisionTrees(ArrivalCollisionTests.Ground()));
        Assert.Empty(new WorldBarricades(world, 4, (_, _) => false).Place(s_owner, Definition, default, 0).Bodies);
        Assert.False(ArrivalCollisionTests.Blocked(world, new Vector3D(0, 0, 100)));
    }

    [Fact]
    public void A_barricade_is_known_by_its_actor()
    {
        Assert.Equal([0, 5], ((int[])[0, 5]).Select(index => BarricadeBunches.IndexOf(BarricadeBunches.Guid(index))));
        Assert.All((ulong[])[0, BarricadeBunches.Guid(0) + 2, MineBunches.Guid(0)], guid => Assert.Null(BarricadeBunches.IndexOf(guid)));
        Assert.Equal([0, 5], ((int[])[0, 5]).Select(index => BarricadeBunches.IndexOfInteraction(BarricadeBunches.FoldInteraction(index))));
        Assert.All((ulong[])[0, 4, BarricadeBunches.Guid(0), BarricadeBunches.Guid(1), MineBunches.DisarmInteraction(0)], guid => Assert.Null(BarricadeBunches.IndexOfInteraction(guid)));
    }

    [Fact]
    public void A_raider_dismantles_it_and_the_way_is_free_once_it_has_folded_up()
    {
        CollisionWorld world = World();
        WorldBarricades barricades = new(world, 4, (_, _) => false);
        Vector3D middle = new(1000, 2000, 100);
        int index = barricades.Place(s_owner, Definition, new DeployPlacement(middle with { Z = 0 }, default), 0).Index;
        Assert.False(barricades.Hold(index, 1, 0.5));
        Assert.False(barricades.Hold(index + 1, 1, 0.5));
        Assert.Empty(barricades.Advance(1));

        Assert.True(barricades.Hold(index, 3, 1));
        Assert.False(barricades.Hold(index, 1, 1));
        Assert.Empty(barricades.Advance(6.4));
        Assert.Equal((CurrentInteractionState.Ongoing, 3), (barricades.All[index].Interaction, barricades.All[index].Hold?.Player));

        Assert.Empty(barricades.Advance(6.5));
        Assert.Equal((CurrentInteractionState.SuccessDisabled, 3), (barricades.All[index].Interaction, barricades.All[index].Folding?.By));
        Assert.False(barricades.Hold(index, 1, 6.6));
        Assert.Empty(barricades.Advance(7.4));
        Assert.True(ArrivalCollisionTests.Blocked(world, middle));

        Assert.Equal(index, Assert.Single(barricades.Advance(7.5)).Index);
        Assert.Equal((BarricadePhase.Dismantled, true), (barricades.All[index].Phase, barricades.All[index].Gone));
        Assert.False(ArrivalCollisionTests.Blocked(world, middle));
        Assert.Empty(barricades.Live);
        Assert.Empty(barricades.Advance(8));
    }

    [Fact]
    public void Who_lets_go_starts_anew()
    {
        WorldBarricades barricades = new(null, 4, (_, _) => false);
        int index = Unfolded(barricades);
        Assert.True(barricades.Hold(index, 3, 1));
        barricades.Release(1);
        Assert.Equal(CurrentInteractionState.Ongoing, barricades.All[index].Interaction);
        barricades.Release(3);
        Assert.True(barricades.Hold(index, 1, 5));

        Assert.Empty(barricades.Advance(10.4));
        Assert.Null(barricades.All[index].Folding);
        Assert.Empty(barricades.Advance(10.5));
        Assert.Equal(1, barricades.All[index].Folding?.By);
    }

    [Fact]
    public void One_that_breaks_or_makes_room_for_another_is_not_dismantled()
    {
        WorldBarricades barricades = new(null, 2, (_, _) => false);
        int broken = Unfolded(barricades);
        int removed = Unfolded(barricades);
        Assert.True(barricades.Hold(broken, 1, 1));
        Assert.True(barricades.Hurt(broken, 500, null, 2));
        Assert.Equal((CurrentInteractionState.Disabled, null), (barricades.All[broken].Interaction, barricades.All[broken].Hold));
        Assert.Empty(barricades.Advance(2.1));

        Assert.True(barricades.Hold(removed, 1, 3));
        _ = Unfolded(barricades);
        _ = Unfolded(barricades);
        Assert.Empty(barricades.Advance(20));
        Assert.Equal([BarricadePhase.Broken, BarricadePhase.Removed], barricades.All.Take(2).Select(barricade => barricade.Phase));
        Assert.All(barricades.All.Take(2), barricade => Assert.Null(barricade.Hold));
    }

    /// <summary>It stands until it has folded up, so it can still break. What comes first counts.</summary>
    [Theory]
    [InlineData(7, BarricadePhase.Broken)]
    [InlineData(7.45, BarricadePhase.Dismantled)]
    public void One_that_folds_up_can_still_break(double shotAt, BarricadePhase end)
    {
        WorldBarricades barricades = new(null, 4, (_, _) => false);
        int index = Unfolded(barricades);
        Assert.True(barricades.Hold(index, 1, 1));
        _ = barricades.Advance(6.5);
        Assert.True(barricades.Hurt(index, 500, null, shotAt));

        RaidBarricade[] dismantled = [.. ((double[])[7.2, 7.5, 8]).SelectMany(barricades.Advance)];
        Assert.Equal((end, end == BarricadePhase.Dismantled ? 1 : 0), (barricades.All[index].Phase, dismantled.Length));
    }

    /// <summary>Game data from before this was read still works.</summary>
    [Fact]
    public void Without_what_the_game_says_about_it_nobody_dismantles_it()
    {
        WorldBarricades barricades = new(null, 4, (_, _) => false);
        int index = barricades.Place(s_owner, Definition with { Fold = null }, default, 0).Index;
        Assert.Empty(barricades.Advance(10));
        Assert.False(barricades.Hold(index, 1, 10));
    }

    // A barricade that was put up at 0 and has unfolded by 1.
    private static int Unfolded(WorldBarricades barricades)
    {
        int index = barricades.Place(s_owner, Definition, default, 0).Index;
        Assert.Empty(barricades.Advance(1));
        return index;
    }

    // A floor, and the shapes of a barricade.
    private static CollisionWorld World()
    {
        MapCollisionBuilder shapes = SyntheticMaps.Builder();
        shapes.AddPlacement(shapes.AddBody(SyntheticMaps.Body("barricade", boxes: [SyntheticMaps.Box(new Vector3(20, 160, 185))])), shapes.AddCell(Package, []),
            SyntheticMaps.At(0, 0, 185), PlacementFlags.BlocksPawn);
        return new CollisionWorld(new CollisionTrees(ArrivalCollisionTests.Ground(), shapes.Build()));
    }
}
