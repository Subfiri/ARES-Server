using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>What sets off the mines that come up with buried loot, and what stops them.</summary>
public sealed class BuriedMinesTests
{
    private const double Countdown = 10;
    private const double Health = 20;
    private const long Raider = 42;

    private static readonly Vector3D s_place = new(1000, 2000, 300);

    private readonly BuriedMines _mines = new(Mine());
    private readonly List<MineVisitor> _visitors = [];

    [Fact]
    public void A_mine_counts_down_under_a_raider_and_goes_off_at_the_end()
    {
        BuriedMine mine = Lay();
        Advance(1);
        Assert.Equal(StepOnMineState.Armed, State(mine));

        _visitors.Add(At(0));
        Advance(2);
        Assert.Equal(StepOnMineState.Triggered, State(mine));
        Advance(2 + Countdown - 0.1);
        Assert.False(_mines.TryTakeBlast(out _));
        Advance(2 + Countdown);

        Assert.True(_mines.TryTakeBlast(out BuriedMine? blast));
        Assert.Equal((mine.Index, StepOnMineState.Detonated), (blast.Index, State(mine)));
        Assert.False(_mines.TryTakeBlast(out _));
        Assert.True(_mines.Present(mine.Index, 2 + Countdown));
        Assert.False(_mines.Present(mine.Index, 2 + Countdown + BuriedMines.GoneAfter));
    }

    [Fact]
    public void Stepping_off_sets_it_off_at_once()
    {
        BuriedMine mine = Lay();
        _visitors.Add(At(0));
        Advance(1);
        _visitors[0] = At(500);
        Advance(2);

        Assert.Equal(StepOnMineState.Detonated, State(mine));
        Assert.True(_mines.TryTakeBlast(out _));
    }

    [Fact]
    public void One_raider_may_step_off_while_another_stays_on()
    {
        BuriedMine mine = Lay();
        _visitors.AddRange([At(0), At(20) with { Player = Raider + 1 }]);
        Advance(1);
        _visitors.RemoveAt(0);
        Advance(2);

        Assert.Equal(StepOnMineState.Triggered, State(mine));
    }

    [Fact]
    public void Neither_an_ARC_nor_a_raider_above_it_steps_on_it()
    {
        BuriedMine mine = Lay();
        _visitors.AddRange([At(0) with { Player = null }, At(0) with { Centre = s_place with { Z = s_place.Z + 400 } }]);
        Advance(1);

        Assert.Equal(StepOnMineState.Armed, State(mine));
    }

    [Fact]
    public void A_disarmed_mine_never_goes_off()
    {
        BuriedMine mine = Lay();
        _visitors.Add(At(0));
        Advance(1);
        Assert.True(_mines.Disarm(mine.Index, 5));
        Assert.False(_mines.Disarm(mine.Index, 5));
        _visitors.Clear();
        Advance(100);

        Assert.Equal(StepOnMineState.Disarmed, State(mine));
        Assert.False(_mines.TryTakeBlast(out _));
        Assert.True(_mines.Present(mine.Index, 100));
    }

    [Fact]
    public void One_raider_at_a_time_disarms_it_also_while_it_counts_down()
    {
        BuriedMine mine = Lay();
        Assert.True(_mines.Hold(mine.Index, Raider, 1));
        Assert.False(_mines.Hold(mine.Index, Raider + 1, 1));
        _visitors.Add(At(0));
        Advance(2);
        Assert.Equal((StepOnMineState.Triggered, new TakeBackHold(Raider, 1)), (State(mine), _mines.All[mine.Index].Hold));

        _mines.Release(Raider + 1);
        Assert.False(_mines.Hold(mine.Index, Raider + 1, 2));
        _mines.Release(Raider);
        Assert.True(_mines.Hold(mine.Index, Raider + 1, 2));

        _visitors.Clear();
        Advance(3);
        Assert.Equal((StepOnMineState.Detonated, null), (State(mine), _mines.All[mine.Index].Hold));
        Assert.False(_mines.Hold(mine.Index, Raider, 3));
    }

    [Fact]
    public void Enough_bullets_destroy_it_without_a_blast()
    {
        BuriedMine mine = Lay();
        _mines.Hit(mine.Index, Health - 1, 1);
        Assert.Equal(StepOnMineState.Armed, State(mine));
        _mines.Hit(mine.Index, 1, 2);
        Assert.Equal(StepOnMineState.Destroyed, State(mine));

        _visitors.Add(At(0));
        Advance(3);
        Assert.False(_mines.TryTakeBlast(out _));
        Assert.False(_mines.Present(mine.Index, 2 + BuriedMines.GoneAfter));
    }

    [Fact]
    public void Without_the_table_there_are_none()
    {
        BuriedMines none = new(null);
        Assert.Null(none.Lay(s_place, default, 0));
        none.Advance(1, () => throw new InvalidOperationException("nobody is asked for"));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_world_times_are_ignored(double badWorld)
    {
        Assert.Null(_mines.Lay(s_place, new Rotator(0, 45, 0), badWorld));
        Assert.Empty(_mines.All);

        BuriedMine mine = Lay();
        _visitors.Add(At(0));
        Advance(badWorld);
        Assert.Equal(StepOnMineState.Armed, State(mine));
        Assert.Equal(0, _mines.All[mine.Index].Since);

        Assert.False(_mines.Disarm(mine.Index, badWorld));
        Assert.Equal(StepOnMineState.Armed, State(mine));

        _mines.Hit(mine.Index, Health, badWorld);
        Assert.Equal(Health, _mines.All[mine.Index].Health);
        Assert.Equal(StepOnMineState.Armed, State(mine));

        Assert.False(_mines.Present(mine.Index, badWorld));
    }

    private static StepOnMine Mine() => new("/Game/Synthetic/Mine.Mine_C", Countdown, Health, new MineTouch(new Vector3D(0, 0, 60), 55, 100),
        new BunkerInteraction(StandardInteractionType.Hold, 3, 0.5, null), new HuskPlace(default, 0), new BlastArea("Area", 300, [], Occluded: true), default,
        new ArcAttackDamage(ArcDamageType.Explosive, 30));

    private static MineVisitor At(double away) => new(Raider, s_place with { X = s_place.X + away, Z = s_place.Z + 90 }, 30, 90, 0);

    private BuriedMine Lay()
    {
        BuriedMine? mine = _mines.Lay(s_place, new Rotator(0, 45, 0), 0);
        Assert.NotNull(mine);
        return mine;
    }

    private StepOnMineState State(BuriedMine mine) => _mines.All[mine.Index].State;

    private void Advance(double world) => _mines.Advance(world, () => _visitors);
}
