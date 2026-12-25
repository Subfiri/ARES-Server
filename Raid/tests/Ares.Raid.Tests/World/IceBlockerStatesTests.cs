using System.Numerics;
using Ares.Common.Maps;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using static Ares.Raid.Tests.World.Collision.SyntheticMaps;

namespace Ares.Raid.Tests.World;

/// <summary>Server-side state, damage/melting, collision gating, reset, and diagnostics for Pendola Pass ice blockers.</summary>
public sealed class IceBlockerStatesTests
{
    private const string Cell = "/Game/Pioneer/Maps/FrozenTrail_01/FrozenTrail_01_P/_Generated_/CellA";

    [Fact]
    public void Starts_all_fourteen_walls_intact_and_blocking()
    {
        IceBlockerStates states = new(PendolaWalls());

        Assert.Equal(IceBlockerStates.PendolaWallCount, states.Count);
        Assert.Equal(14, states.BlockingCount);
        Assert.Equal(0, states.ClearedCount);
        Assert.All(Enumerable.Range(0, states.Count), index =>
        {
            Assert.Equal(IceBlockerState.Intact, states.StateOf(index));
            Assert.Equal(IceBlockerRules.Default.MaxHealth, states.HealthOf(index));
            Assert.True(states.IsBlocking(index));
        });
    }

    [Theory]
    [InlineData(0.0, 2.0, 25.0)]
    [InlineData(-10.0, 2.0, 25.0)]
    [InlineData(double.NaN, 2.0, 25.0)]
    [InlineData(100.0, -1.0, 25.0)]
    [InlineData(100.0, double.PositiveInfinity, 25.0)]
    [InlineData(100.0, 2.0, -5.0)]
    [InlineData(100.0, 2.0, double.NaN)]
    public void Rules_reject_invalid_values(double maxHealth, double fireMultiplier, double meltPerSecond) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new IceBlockerRules(maxHealth, fireMultiplier, meltPerSecond));

    [Fact]
    public void Finds_walls_by_id_and_actor()
    {
        IceBlockerStates states = new(PendolaWalls());

        Assert.Equal(3, states.FindById("ice-3"));
        Assert.Equal(7, states.FindByActor(Cell, "IceBlockerActor_7"));
        Assert.Equal(-1, states.FindById("missing"));
        Assert.Equal(-1, states.FindByActor(Cell, "MissingActor"));
    }

    [Theory]
    [InlineData(IceBlockerDamageKind.Physical)]
    [InlineData(IceBlockerDamageKind.Explosive)]
    public void Non_fire_damage_transitions_intact_to_damaged_to_broken(IceBlockerDamageKind kind)
    {
        IceBlockerStates states = new([new IceBlockerPlacement("ice-0", Cell, "IceBlockerActor_0", 0)], new IceBlockerRules(100, meltPerSecond: 25));

        IceBlockerHitOutcome first = states.ApplyDamage(0, 40, kind);
        Assert.Equal(new IceBlockerHitOutcome(true, IceBlockerState.Intact, IceBlockerState.Damaged, 60, false), first);
        Assert.True(states.IsBlocking(0));
        Assert.Empty(states.TakeGone());

        IceBlockerHitOutcome second = states.ApplyDamage(0, 80, kind);
        Assert.Equal(new IceBlockerHitOutcome(true, IceBlockerState.Damaged, IceBlockerState.Broken, 0, true), second);
        Assert.False(states.IsBlocking(0));
        Assert.Equal(0, states.BlockingCount);
        Assert.Equal(1, states.ClearedCount);
        Assert.Equal([0], states.TakeGone());
        Assert.Empty(states.TakeGone());
    }

    [Fact]
    public void Fire_damage_scales_by_multiplier_and_melts_the_wall()
    {
        IceBlockerStates states = new([new IceBlockerPlacement("ice-0", Cell, "IceBlockerActor_0", 0)], new IceBlockerRules(100, 2.5, 25));

        IceBlockerHitOutcome partial = states.ApplyDamage(0, 20, IceBlockerDamageKind.Fire);
        Assert.Equal(new IceBlockerHitOutcome(true, IceBlockerState.Intact, IceBlockerState.Damaged, 50, false), partial);
        Assert.True(states.IsBlocking(0));

        IceBlockerHitOutcome melted = states.ApplyDamage(0, 20, IceBlockerDamageKind.Fire);
        Assert.Equal(new IceBlockerHitOutcome(true, IceBlockerState.Damaged, IceBlockerState.Melted, 0, true), melted);
        Assert.False(states.IsBlocking(0));
        Assert.Equal([0], states.TakeGone());
    }

    [Fact]
    public void Continuous_melting_clears_a_wall_over_time()
    {
        IceBlockerStates states = new([new IceBlockerPlacement("ice-0", Cell, "IceBlockerActor_0", 2)], new IceBlockerRules(100, meltPerSecond: 25));

        IceBlockerHitOutcome first = states.Melt(0, 1.5);
        Assert.Equal(new IceBlockerHitOutcome(true, IceBlockerState.Intact, IceBlockerState.Damaged, 62.5, false), first);

        IceBlockerHitOutcome second = states.Melt(0, 3.0);
        Assert.Equal(new IceBlockerHitOutcome(true, IceBlockerState.Damaged, IceBlockerState.Melted, 0, true), second);
        Assert.Equal([2], states.TakeGone());
    }

    [Fact]
    public void Repeated_hits_and_melts_after_clearing_are_ignored()
    {
        IceBlockerStates states = new([new IceBlockerPlacement("ice-0", Cell, "IceBlockerActor_0", 0)], new IceBlockerRules(50, meltPerSecond: 25));

        Assert.True(states.ApplyDamage(0, 50).JustCleared);
        Assert.Equal([0], states.TakeGone());

        IceBlockerHitOutcome afterDamage = states.ApplyDamage(0, 100);
        Assert.Equal(new IceBlockerHitOutcome(false, IceBlockerState.Broken, IceBlockerState.Broken, 0, false), afterDamage);

        IceBlockerHitOutcome afterFire = states.ApplyDamage(0, 100, IceBlockerDamageKind.Fire);
        Assert.Equal(new IceBlockerHitOutcome(false, IceBlockerState.Broken, IceBlockerState.Broken, 0, false), afterFire);

        IceBlockerHitOutcome afterMelt = states.Melt(0, 10);
        Assert.Equal(new IceBlockerHitOutcome(false, IceBlockerState.Broken, IceBlockerState.Broken, 0, false), afterMelt);
        Assert.Empty(states.TakeGone());
    }

    [Fact]
    public void Non_positive_and_non_finite_inputs_do_not_change_state()
    {
        IceBlockerStates states = new([new IceBlockerPlacement("ice-0", Cell, "IceBlockerActor_0")], new IceBlockerRules(100, meltPerSecond: 25));

        Assert.False(states.ApplyDamage(0, 0).Applied);
        Assert.False(states.ApplyDamage(0, -10).Applied);
        Assert.False(states.ApplyDamage(0, double.NaN).Applied);
        Assert.False(states.ApplyDamage(0, double.PositiveInfinity).Applied);
        Assert.False(states.Melt(0, 0).Applied);
        Assert.False(states.Melt(0, -1).Applied);
        Assert.False(states.Melt(0, double.NaN).Applied);

        Assert.Equal(IceBlockerState.Intact, states.StateOf(0));
        Assert.Equal(100, states.HealthOf(0));
    }

    [Fact]
    public void Unlinked_blockers_do_not_emit_gone_placements()
    {
        IceBlockerStates states = new([new IceBlockerPlacement("ice-unlinked", Cell, "IceBlockerActor_Unlinked")]);

        Assert.True(states.ApplyDamage(0, 200).JustCleared);
        Assert.Empty(states.TakeGone());
    }

    [Fact]
    public void Reset_and_snapshot_reflect_current_state()
    {
        IceBlockerStates states = new(
            [
                new IceBlockerPlacement("ice-0", Cell, "IceBlockerActor_0", 0),
                new IceBlockerPlacement("ice-1", Cell, "IceBlockerActor_1", 1),
            ],
            new IceBlockerRules(100, meltPerSecond: 25));

        states.ApplyDamage(0, 25);
        states.ApplyDamage(1, 100);

        IReadOnlyList<IceBlockerSnapshot> beforeReset = states.Snapshot();
        Assert.Equal(0.25, beforeReset[0].DamageFraction, 6);
        Assert.True(beforeReset[0].IsBlocking);
        Assert.Equal(1.0, beforeReset[1].DamageFraction, 6);
        Assert.False(beforeReset[1].IsBlocking);
        Assert.Equal(IceBlockerState.Broken, beforeReset[1].State);

        states.Reset(1);
        Assert.Equal(IceBlockerState.Intact, states.StateOf(1));
        Assert.Equal(100, states.HealthOf(1));
        Assert.Empty(states.TakeGone());

        states.ResetAll();
        Assert.Equal(2, states.BlockingCount);
        Assert.Equal(0, states.ClearedCount);
        Assert.Equal(IceBlockerState.Intact, states.StateOf(0));
        Assert.Equal(100, states.HealthOf(0));
    }

    [Fact]
    public void Collision_world_blocks_until_ice_wall_is_broken_or_melted_and_restores_on_reset()
    {
        MapCollisionBuilder builder = Builder();
        int cell = builder.AddCell(Cell, []);
        int wall = builder.AddBody(Body("ice-wall", boxes: [Box(new Vector3(10, 100, 100))]));
        builder.AddPlacement(wall, cell, At(0, 0, 0), PlacementFlags.BlocksPawn);
        builder.AddPlacement(wall, cell, At(0, 2000, 0), PlacementFlags.BlocksPawn);
        MapCollision map = builder.Build();

        IceBlockerStates states = new([new IceBlockerPlacement("ice-0", Cell, "IceBlockerActor_0", 0)], new IceBlockerRules(100, meltPerSecond: 25));
        CollisionWorld world = new(map)
        {
            IceBlockers = new IceBlockerCollision(map, states),
        };

        Assert.True(Blocked(world, 0));
        Assert.True(Blocked(world, 2000));

        states.ApplyDamage(0, 50);
        Assert.True(Blocked(world, 0));
        Assert.Empty(world.TakeGone());

        states.ApplyDamage(0, 25, IceBlockerDamageKind.Fire);
        Assert.False(Blocked(world, 0));
        Assert.True(Blocked(world, 2000));
        Assert.Equal([0], world.TakeGone());
        Assert.Empty(world.TakeGone());

        states.Reset(0);
        Assert.True(Blocked(world, 0));
    }

    private static IceBlockerPlacement[] PendolaWalls() =>
        [.. Enumerable.Range(0, IceBlockerStates.PendolaWallCount).Select(index => new IceBlockerPlacement($"ice-{index}", Cell, $"IceBlockerActor_{index}", index))];

    private static bool Blocked(CollisionWorld world, double y) =>
        world.Raycast(new Vector3D(-200, y, 0), Vector3.UnitX, 400, PlacementFlags.BlocksPawn) is not null;
}
