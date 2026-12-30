using Ares.Common.Maps;
using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>How the walls of ice break, burn and freeze again.</summary>
public sealed class IceBlockerStatesTests
{
    private const double Delay = IceBlockerClasses.DefaultRefreezeDelay;
    private const double FlashFreezeDelay = IceBlockerClasses.DefaultFlashFreezeRefreezeDelay;
    private const double Step = IceBlockerClasses.DefaultRefreezeAmount;
    private const double Interval = IceBlockerClasses.DefaultRefreezeInterval;

    private static readonly IceBlockerView s_whole = new(100, IceBlockerState.Complete, IceBlockerCollision.Full, 1, 1, IceBlockerHealthChange.Heal);

    [Theory]
    [InlineData(ArcDamageType.Blunt, 40, 90)]
    [InlineData(ArcDamageType.Melee, 40, 80)]
    [InlineData(ArcDamageType.Thermal, 40, 30)]
    [InlineData(ArcDamageType.Explosive, 40, 60)]
    [InlineData(ArcDamageType.Shock, 40, 60)]
    public void A_wall_resists_each_kind_of_damage_in_its_own_way(ArcDamageType type, double damage, double left)
    {
        IceBlockerStates walls = new([Wall(), Wall("Other")]);
        Assert.Equal(s_whole, walls.View(0));

        Assert.True(walls.Hurt(0, type, damage, 0));

        // Fire melts the wall and everything else cracks it.
        double share = left / 100;
        bool fire = type == ArcDamageType.Thermal;
        Assert.Equal(new IceBlockerView(left, IceBlockerState.Damaged, share > 0.5 ? IceBlockerCollision.Full : IceBlockerCollision.Half, fire ? 1 : share, fire ? share : 1,
            fire ? IceBlockerHealthChange.Fire : IceBlockerHealthChange.Physical), walls.View(0));
        Assert.Equal(s_whole, walls.View(1));
    }

    [Fact]
    public void A_wall_blocks_with_its_upper_part_from_half_its_health_down_and_not_at_all_without_any()
    {
        IceBlockerStates walls = new([Wall()]);
        Assert.True(walls.Hurt(0, ArcDamageType.Explosive, 49, 0));
        Assert.Equal(IceBlockerCollision.Full, walls.View(0).Collision);
        Assert.Empty(walls.TakeGone());

        Assert.True(walls.Hurt(0, ArcDamageType.Explosive, 1, 0));
        Assert.Equal(IceBlockerCollision.Half, walls.View(0).Collision);
        Assert.Equal([(0, DoorPartKind.WholeIceWall)], walls.TakeGone());
        Assert.Empty(walls.TakeGone());

        Assert.True(walls.Hurt(0, ArcDamageType.Explosive, 1000, 0));
        Assert.Equal(new IceBlockerView(0, IceBlockerState.Destroyed, IceBlockerCollision.None, 0, 0, IceBlockerHealthChange.Physical), walls.View(0));
        Assert.Equal([(0, DoorPartKind.HalfIceWall)], walls.TakeGone());
        Assert.False(walls.Hurt(0, ArcDamageType.Explosive, 1000, 0));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(double.NaN)]
    public void What_is_no_damage_leaves_a_wall_whole(double damage)
    {
        IceBlockerStates walls = new([Wall()]);
        Assert.False(walls.Hurt(0, ArcDamageType.Explosive, damage, 0));
        Assert.Equal(s_whole, walls.View(0));
    }

    [Fact]
    public void A_broken_wall_freezes_again_step_by_step()
    {
        IceBlockerStates walls = new([Wall()]);
        Assert.True(walls.Hurt(0, ArcDamageType.Explosive, 100, 10));
        walls.Advance(10 + Delay - 0.1);
        Assert.Equal(IceBlockerState.Destroyed, walls.View(0).State);

        walls.Advance(10 + Delay);
        Assert.Equal((IceBlockerState.Resetting, 0.0, IceBlockerCollision.None), Shown(walls));

        // A step after each interval, also when several pass at once. The upper part is there from the first one on.
        walls.Advance(10 + Delay + Interval);
        Assert.Equal(new IceBlockerView(Step, IceBlockerState.Resetting, IceBlockerCollision.Half, Step / 100, Step / 100, IceBlockerHealthChange.Heal), walls.View(0));
        const double Half = 10 + Delay + (50 / Step * Interval);
        walls.Advance(Half);
        Assert.Equal((IceBlockerState.Resetting, 50.0, IceBlockerCollision.Half), Shown(walls));
        _ = walls.TakeGone();
        walls.Advance(Half + Interval);
        Assert.Equal((IceBlockerState.Resetting, 50 + Step, IceBlockerCollision.Full), Shown(walls));

        // What rested on the upper part rests on the whole wall now, but it is another body.
        Assert.Equal([(0, DoorPartKind.HalfIceWall)], walls.TakeGone());

        walls.Advance(Half + (50 / Step * Interval));
        Assert.Equal(s_whole, walls.View(0));
        walls.Advance(Half + 1000);
        Assert.Equal(s_whole, walls.View(0));
    }

    [Fact]
    public void Damage_starts_the_wait_anew_and_stops_a_wall_that_freezes_again()
    {
        IceBlockerStates walls = new([Wall()]);
        Assert.True(walls.Hurt(0, ArcDamageType.Explosive, 60, 0));
        Assert.True(walls.Hurt(0, ArcDamageType.Explosive, 10, 100));
        walls.Advance(Delay + 99);
        Assert.Equal((IceBlockerState.Damaged, 30.0, IceBlockerCollision.Half), Shown(walls));
        walls.Advance(100 + Delay + Interval);
        Assert.Equal((IceBlockerState.Resetting, 30 + Step, IceBlockerCollision.Half), Shown(walls));

        Assert.True(walls.Hurt(0, ArcDamageType.Thermal, 4, 101 + Delay));
        walls.Advance(100 + (2 * Delay));
        Assert.Equal((IceBlockerState.Damaged, 23 + Step, IceBlockerCollision.Half), Shown(walls));
    }

    /// <summary>The cracks of a wall do not come back worse when it heals, and heal no further than its health does.</summary>
    [Fact]
    public void A_wall_looks_no_worse_than_its_health_while_it_freezes_again()
    {
        IceBlockerStates walls = new([Wall()]);
        Assert.True(walls.Hurt(0, ArcDamageType.Explosive, 20, 0));
        Assert.True(walls.Hurt(0, ArcDamageType.Thermal, 20, 0));
        Assert.Equal((45.0, 0.8, 0.45), (walls.View(0).Health, walls.View(0).Cracks, walls.View(0).Melting));

        walls.Advance(Delay + (40 / Step * Interval));
        Assert.Equal((85.0, 0.85, 0.85), (walls.View(0).Health, walls.View(0).Cracks, walls.View(0).Melting));
    }

    [Fact]
    public void In_a_flash_freeze_a_wall_freezes_again_sooner()
    {
        bool[] cold = [false];
        IceBlockerStates walls = new([Wall(), Wall("Outside") with { Location = new Vector3D(5000, 0, 0) }], place => cold[0] && place.X < 1000);
        Assert.True(walls.Hurt(0, ArcDamageType.Explosive, 100, 0));
        Assert.True(walls.Hurt(1, ArcDamageType.Explosive, 100, 0));
        walls.Advance(100);

        // One that comes over a wall that waits already leaves it the shorter wait, and no more once it is over.
        cold[0] = true;
        walls.Advance(101);
        walls.Advance(110);
        cold[0] = false;
        walls.Advance(101 + FlashFreezeDelay - 1);
        Assert.Equal(IceBlockerState.Destroyed, walls.View(0).State);
        walls.Advance(101 + FlashFreezeDelay);
        Assert.Equal((IceBlockerState.Resetting, IceBlockerState.Destroyed), (walls.View(0).State, walls.View(1).State));

        // One that comes just before the wait is over anyway does not lengthen it.
        IceBlockerStates late = new([Wall()], _ => cold[0]);
        Assert.True(late.Hurt(0, ArcDamageType.Explosive, 60, 0));
        late.Advance(Delay - 5);
        cold[0] = true;
        late.Advance(Delay - 4);
        late.Advance(Delay);
        Assert.Equal(IceBlockerState.Resetting, late.View(0).State);

        // Damage while there is one starts the shorter wait.
        Assert.True(late.Hurt(0, ArcDamageType.Explosive, 10, 1000));
        late.Advance(1000 + FlashFreezeDelay - 1);
        Assert.Equal(IceBlockerState.Damaged, late.View(0).State);
        late.Advance(1000 + FlashFreezeDelay);
        Assert.Equal(IceBlockerState.Resetting, late.View(0).State);
    }

    [Fact]
    public void A_wall_on_fire_melts_until_the_fire_goes_out()
    {
        BurningEffect fire = BurningEffects.IncendiaryRounds;
        double period = fire.Definition.Period;
        double seconds = Assert.NotNull(fire.Definition.Duration);
        double burn = fire.Damage * (1 - IceBlockerClasses.DefaultFireResistAmount);
        IceBlockerStates walls = new([Wall()]);
        walls.Ignite(0, fire, 0);
        walls.Advance(period / 2);
        Assert.Equal(s_whole, walls.View(0));
        walls.Advance(period);
        Assert.Equal(100 - burn, walls.View(0).Health, 1e-6);

        // Another round halfway through a period keeps it burning in the same rhythm.
        walls.Ignite(0, fire, 1.5 * period);
        walls.Advance(2 * period);
        Assert.Equal(100 - (2 * burn), walls.View(0).Health, 1e-6);
        walls.Advance(seconds + 100);
        Assert.Equal(100 - (Math.Floor((seconds / period) + 1.5 + 1e-6) * burn), walls.View(0).Health, 1e-6);
        Assert.Equal((IceBlockerHealthChange.Fire, 1.0), (walls.View(0).Change, walls.View(0).Cracks));

        // A broken wall has nothing left to burn.
        Assert.True(walls.Hurt(0, ArcDamageType.Explosive, 100, 200));
        walls.Ignite(0, fire, 200);
        walls.Advance(300);
        Assert.Equal(0, walls.View(0).Health);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_world_time_or_damage_does_not_poison_wall_state(double badValue)
    {
        IceBlockerStates walls = new([Wall()]);

        Assert.False(walls.Hurt(0, ArcDamageType.Explosive, 40, badValue));
        Assert.False(walls.Hurt(0, ArcDamageType.Explosive, badValue, 0));
        walls.Ignite(0, BurningEffects.IncendiaryRounds, badValue);
        walls.Advance(badValue);
        Assert.Equal(s_whole, walls.View(0));

        // After valid damage, non-finite Advance/Ignite must not prevent normal refreeze.
        Assert.True(walls.Hurt(0, ArcDamageType.Explosive, 60, 10));
        walls.Ignite(0, BurningEffects.IncendiaryRounds, badValue);
        walls.Advance(badValue);
        Assert.Equal((IceBlockerState.Damaged, 40.0, IceBlockerCollision.Half), Shown(walls));

        walls.Advance(10 + Delay);
        Assert.Equal(IceBlockerState.Resetting, walls.View(0).State);
    }

    private static (IceBlockerState State, double Health, IceBlockerCollision Collision) Shown(IceBlockerStates walls) => (walls.View(0).State, walls.View(0).Health, walls.View(0).Collision);

    /// <summary>A wall with what the class of all walls says.</summary>
    /// <param name="actor">Its name.</param>
    /// <returns>The wall.</returns>
    internal static IceBlocker Wall(string actor = "Wall") => new("/Game/Cell", actor, default, IceBlockerClasses.DefaultMaxHealth, IceBlockerClasses.DefaultBluntResistAmount,
        IceBlockerClasses.DefaultMeleeResistAmount, IceBlockerClasses.DefaultFireResistAmount, Delay, FlashFreezeDelay, Step, Interval);
}
