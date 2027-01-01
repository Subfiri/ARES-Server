using System.Numerics;
using Ares.Common.Game.Players;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Inventory;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.Tests.World;

/// <summary>The mines raiders put down, without a client: who sets them off, how they jump and when they burst.</summary>
public sealed class WorldMinesTests
{
    private const long Owner = 1;
    private const long Mate = 2;
    private const long Stranger = 3;
    private const double Tick = 1.0 / 30;
    private const double Fast = 300;

    private static readonly JumpMineTrigger s_trigger = new(3, 500, 160, 0.15, 800, 0.8, 5, true);

    private readonly List<MineVisitor> _near = [];
    private readonly List<RaidMine> _bursts = [];
    private bool _wall;

    // How often the mines asked who is near.
    private int _looks;

    [Fact]
    public void An_armed_mine_that_notices_somebody_jumps_a_moment_later_and_bursts_as_its_fuse_ends()
    {
        WorldMines mines = Raid();
        Place(mines);
        _near.Add(Beside(Stranger));

        mines.Advance(2.9);
        Assert.Equal(MinePhase.Standing, mines.All[0].Phase);
        mines.Advance(3);
        Assert.Equal((MinePhase.Triggered, 3.0), (mines.All[0].Phase, mines.All[0].Since));
        mines.Advance(3.14);
        Assert.Equal(MinePhase.Triggered, mines.All[0].Phase);
        mines.Advance(3.2);
        Assert.Equal((MinePhase.Flying, 3.15), (mines.All[0].Phase, Math.Round(mines.All[0].Since, 6)));
        Assert.True(mines.All[0].Velocity.Z > 700);
        mines.Advance(3.94);
        Assert.Empty(_bursts);
        mines.Advance(3.96);

        RaidMine burst = Assert.Single(_bursts);
        Assert.Equal((MinePhase.Burst, 3.95), (burst.Phase, Math.Round(burst.Since, 6)));
        Assert.True(burst.Gone);
        Assert.Empty(mines.Live);
        mines.Advance(10);
        Assert.Single(_bursts);
    }

    /// <summary>Slowed down by one part per second, a mine turns back about two metres up.</summary>
    [Theory]
    [InlineData(1, 200, 225)]
    [InlineData(0, 315, 335)]
    public void A_mine_flies_slowed_by_gravity_and_by_the_operators_rule(double slowing, double lowest, double highest)
    {
        WorldMines mines = Raid(slowing: slowing);
        Place(mines);
        mines.Hit(0, 100, Stranger, 0);
        double top = 0;
        for (double at = 0; at < 0.94; at += Tick)
        {
            mines.Advance(at);
            top = Math.Max(top, mines.All[0].Location.Z);
        }

        Assert.InRange(top, lowest, highest);
    }

    [Theory]
    [InlineData(Owner, Fast, 100, false, false)]
    [InlineData(Mate, Fast, 100, false, false)]
    [InlineData(Stranger, 150, 100, false, false)]
    [InlineData(Stranger, Fast, 540, false, false)]
    [InlineData(Stranger, Fast, 100, true, false)]
    [InlineData(Stranger, Fast, 520, false, true)]
    [InlineData(null, Fast, 100, false, true)]
    public void Only_a_foe_or_an_arc_that_moves_near_and_in_sight_sets_a_mine_off(long? who, double speed, double away, bool wall, bool sets)
    {
        WorldMines mines = Raid();
        Place(mines);
        _wall = wall;
        _near.Add(Beside(who, away, speed));
        mines.Advance(5);

        Assert.Equal(sets, mines.All[0].Phase != MinePhase.Standing);
    }

    [Fact]
    public void A_mine_bursts_early_on_what_is_above_it()
    {
        WorldMines under = Raid(DeployPlacementTests.World(new DeployPlacementTests.Slab(new Vector3D(0, 0, 110), new Vector3(500, 500, 10), 0)));
        Place(under);
        Assert.InRange(Flight(under), 90, 100);

        // Somebody who stands over it: their capsule begins 60 cm up.
        _bursts.Clear();
        _near.Add(new MineVisitor(Owner, new Vector3D(0, 0, 150), 30, 90, 0));
        WorldMines below = Raid();
        Place(below);
        Assert.InRange(Flight(below), 55, 61);
    }

    [Fact]
    public void A_mine_on_a_wall_jumps_away_from_the_wall()
    {
        WorldMines mines = Raid();
        Place(mines, rotation: new Rotator(-90, 0, 0));
        mines.Hit(0, 100, Stranger, 0);
        mines.Advance(0.3);

        Assert.InRange(mines.All[0].Location.X, 80, 130);
        Assert.InRange(mines.All[0].Location.Z, -20, 0);
    }

    [Fact]
    public void Enough_damage_sets_off_a_mine_that_is_not_armed_yet()
    {
        WorldMines mines = Raid();
        Place(mines);
        Assert.True(mines.Hit(0, 4, Owner, 1));
        Assert.Equal(MinePhase.Standing, mines.All[0].Phase);
        Assert.True(mines.Hit(0, 1, Mate, 1));
        Assert.Equal(MinePhase.Triggered, mines.All[0].Phase);
        Assert.False(mines.Hit(0, 1, Mate, 1));
        Assert.False(mines.Disarm(0, 1));
        mines.Advance(2);
        Assert.Single(_bursts);
    }

    [Fact]
    public void A_disarmed_mine_is_gone_and_never_bursts()
    {
        WorldMines mines = Raid();
        Place(mines);
        Assert.True(mines.Disarm(0, 4));
        Assert.Equal((MinePhase.Disarmed, true), (mines.All[0].Phase, mines.All[0].Gone));
        Assert.Empty(mines.Live);

        Assert.False(mines.Disarm(0, 4));
        Assert.False(mines.Hit(0, 10, Stranger, 4));
        _near.Add(Beside(Stranger));
        mines.Advance(5);
        Assert.Equal(MinePhase.Disarmed, mines.All[0].Phase);
        Assert.Empty(_bursts);
    }

    [Fact]
    public void A_mine_without_friendly_fire_takes_damage_from_its_owner_but_not_from_their_squad()
    {
        WorldMines mines = Raid();
        Place(mines, friendlyFire: false);

        Assert.False(mines.Hit(0, 10, Mate, 1));
        Assert.Equal(s_trigger.Health, mines.All[0].Health);
        Assert.True(mines.Hit(0, 10, Owner, 1));
    }

    [Fact]
    public void One_mine_more_than_the_raid_may_have_takes_the_oldest_away()
    {
        WorldMines mines = Raid(most: 2);
        Place(mines);
        Place(mines);
        RaidMine newest = Place(mines);

        Assert.Equal([1, 2], mines.Live);
        Assert.Equal((2, MinePhase.Removed), (newest.Index, mines.All[0].Phase));
        Assert.Empty(_bursts);
    }

    [Fact]
    public void A_disarmed_mine_does_not_count_and_one_that_was_set_off_never_gives_way()
    {
        WorldMines mines = Raid(most: 3);
        Place(mines);
        Place(mines);
        Place(mines);
        Assert.True(mines.Hit(0, 100, Stranger, 0));
        Assert.True(mines.Disarm(2, 0));

        Place(mines);
        Assert.Equal([0, 1, 3], mines.Live);
        Place(mines);
        Assert.Equal([0, 3, 4], mines.Live);

        // With all of them set off there is one more until they burst.
        Assert.True(mines.Hit(3, 100, Stranger, 0));
        Assert.True(mines.Hit(4, 100, Stranger, 0));
        Place(mines);
        Assert.Equal([0, 3, 4, 5], mines.Live);
        mines.Advance(2);
        Assert.Equal(3, _bursts.Count);
        Assert.Equal([5], mines.Live);
    }

    [Fact]
    public void Nobody_is_looked_for_while_no_mine_watches_or_flies()
    {
        WorldMines mines = Raid();
        Place(mines);
        Place(mines);
        Assert.True(mines.Disarm(1, 0));
        mines.Advance(2.9);
        Assert.Equal(0, _looks);
        mines.Advance(3);
        Assert.Equal(1, _looks);

        Assert.True(mines.Disarm(0, 3));
        mines.Advance(4);
        Assert.Equal(1, _looks);
    }

    private WorldMines Raid(CollisionWorld? collision = null, int most = 10, double slowing = 1) => new(collision, new MineRules(most, 10000, slowing, false, new ArcStunRules(7, 1, 0.3), true), Near,
        (owner, other) => owner == other || (owner is Owner or Mate && other is Owner or Mate), (_, _) => !_wall, _bursts.Add);

    private List<MineVisitor> Near()
    {
        _looks++;
        return _near;
    }

    // Sets off the only mine at once and says how high it bursts, which is before its fuse ends.
    private double Flight(WorldMines mines)
    {
        mines.Hit(0, 100, Stranger, 0);
        mines.Advance(0.5);
        return Assert.Single(_bursts).Location.Z;
    }

    private static RaidMine Place(WorldMines mines, Rotator rotation = default, bool friendlyFire = true) => mines.Place(new RoundShooter(Owner, 7, 0, default, false),
        new PlacedMine(Mine(friendlyFire), new DeployPlacement(default, rotation), 0), 0);

    private static JumpMineDefinition Mine(bool friendlyFire) => new("Mine", "/Game/Test/BP_Item.BP_Item_C", "/Game/Test/BP_Mine.BP_Mine_C", 1, 0, true, true, true,
        new DeployPlacementRules(400), s_trigger with { FriendlyFire = friendlyFire }, new JumpMineBurst());

    // A raider, or an ARC, whose capsule's middle is this far from the mine and level with it.
    private static MineVisitor Beside(long? who, double away = 200, double speed = Fast) => new(who, new Vector3D(away, 0, 0), 30, 90, speed);
}
