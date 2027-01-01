using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.Tests.World;

/// <summary>The traps raiders put down, without a client: whom they notice, when they do something and which go first when there are too many.</summary>
public sealed class WorldTrapsTests
{
    private const long Owner = 1;
    private const long Mate = 2;
    private const long Stranger = 3;
    private const double Tick = 1.0 / 30;
    private const string Item = "Trap";

    private readonly Surroundings _raid = new();

    [Fact]
    public void One_trap_too_many_takes_the_oldest_away_but_remains_first()
    {
        WorldTraps traps = Raid(most: 2);
        _ = Place(traps, TrapKind.WhiteFlag);
        _ = Place(traps, TrapKind.Remains);
        _ = Place(traps, TrapKind.WhiteFlag);
        Assert.Equal([0, 2], traps.Live);
        _ = Place(traps, TrapKind.WhiteFlag);
        Assert.Equal([2, 3], traps.Live);
    }

    [Fact]
    public void A_coil_that_breaks_with_no_room_left_is_still_gone()
    {
        WorldTraps traps = Raid(most: 1);
        _ = Place(traps, TrapKind.SurgeCoil);
        Assert.True(traps.Hit(0, 1000, Stranger, 0));
        _ = Place(traps, TrapKind.SurgeCoil);
        Run(traps, 0, 5);
        Assert.True(traps.All[0].Gone);
        Assert.Equal(TrapKind.Remains, traps.All[Assert.Single(traps.Live)].Kind);
    }

    [Fact]
    public void Traps_in_an_area_are_taken_away()
    {
        WorldTraps traps = Raid();
        _ = Place(traps, TrapKind.Deadline);
        _ = Place(traps, TrapKind.WhiteFlag, 5000);
        traps.Clear(place => place.X < 1000);
        Assert.Equal([1], traps.Live);
        Run(traps, 0, Deadlines.Fuse + 1);
        Assert.Empty(_raid.Effects);
    }

    [Theory]
    [InlineData(Stranger, false, true)]
    [InlineData(Stranger, true, false)]
    [InlineData(Mate, false, false)]
    [InlineData(Owner, false, false)]
    public void A_noisemaker_rings_for_a_foe_in_its_sight(long who, bool wall, bool rings)
    {
        WorldTraps traps = Raid();
        _ = Place(traps, TrapKind.Noisemaker);
        _raid.Visitors.Add(Beside(who));
        _raid.Wall = wall;
        Run(traps, 0, 1);
        Assert.Equal(rings, traps.All[0].Rings);
        Assert.Equal(rings, _raid.Effects.Contains(TrapEffect.Noise));
        Assert.False(_raid.LookedForArcs);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_wall_keeps_a_surge_coil_from_giving_shocks(bool wall)
    {
        WorldTraps traps = Raid();
        _ = Place(traps, TrapKind.SurgeCoil);
        _raid.Visitors.Add(Beside(Owner));
        _raid.Wall = wall;
        Run(traps, 0, SurgeCoils.ArmDelay + 0.3);
        Assert.Equal(wall ? 0 : 1, _raid.Effects.Count(effect => effect == TrapEffect.Shock));
    }

    [Fact]
    public void A_surge_coil_gives_one_shock_for_all_a_raid_that_stood_still_missed()
    {
        WorldTraps traps = Raid();
        _ = Place(traps, TrapKind.SurgeCoil);
        _raid.Visitors.Add(Beside(Stranger));
        traps.Advance(SurgeCoils.ArmDelay + 10);
        traps.Advance(SurgeCoils.ArmDelay + 10 + Tick);
        Assert.Single(_raid.Effects);
        traps.Advance(SurgeCoils.ArmDelay + 10 + SurgeCoils.Interval);
        Assert.Equal(2, _raid.Effects.Count);
    }

    [Fact]
    public void The_wave_of_a_deadline_follows_its_explosion_from_the_same_place_above_the_ground()
    {
        WorldTraps traps = Raid();
        _ = Place(traps, TrapKind.Deadline);
        Run(traps, 0, Deadlines.Fuse + 1);
        Assert.Equal([TrapEffect.Burst, TrapEffect.Wave], _raid.Effects);
        Assert.Equal(_raid.Places[0], _raid.Places[1]);
        Assert.True(_raid.Places[0].Z > 0);
    }

    [Fact]
    public void The_remote_of_a_raider_fires_their_flares_and_nobody_elses()
    {
        WorldTraps traps = Raid();
        _ = Place(traps, TrapKind.RemoteFlare);
        Run(traps, 0, 1);
        Assert.Equal((false, true), (traps.Waits(Stranger, Item), traps.Waits(Owner, Item)));
        Assert.Equal((0, 1), (traps.Trigger(Stranger, Item, 1), traps.Trigger(Owner, Item, 1)));
        Assert.False(traps.Waits(Owner, Item));
        Run(traps, 1, 1 + RemoteFlares.Delay - 0.1);
        Assert.Empty(_raid.Effects);
        Run(traps, 1 + RemoteFlares.Delay, 2);
        Assert.Equal(TrapEffect.Flare, Assert.Single(_raid.Effects));
        Assert.Equal(TrapKind.Remains, traps.All[Assert.Single(traps.Live)].Kind);
    }

    [Fact]
    public void A_fireworks_box_launches_all_its_rockets_after_the_remote_and_is_gone()
    {
        WorldTraps traps = Raid();
        _ = Place(traps, TrapKind.Fireworks);
        Assert.Equal(1, traps.Trigger(Owner, Item, 0));
        Run(traps, 0, FireworksBoxes.LongestStart + ((FireworksBoxes.Rockets + 1) * FireworksBoxes.Interval));
        Assert.Equal((true, FireworksBoxes.Rockets), (traps.All[0].Gone, traps.All[0].Calls.Count));
    }

    [Theory]
    [InlineData(GrenadeTraps.Tolerance - 1, false)]
    [InlineData(GrenadeTraps.Tolerance + 1, true)]
    public void A_change_of_its_laser_sets_a_grenade_trap_off(double change, bool goesOff)
    {
        WorldTraps traps = Raid();
        _ = Place(traps, TrapKind.Grenade);
        _raid.Visitors.Add(Beside(Mate));
        Run(traps, 0, GrenadeTraps.ArmDelay + 0.5);
        Assert.Equal((_raid.Laser, 0), (traps.All[0].Laser, _raid.Effects.Count));
        _raid.Laser -= change;
        Run(traps, GrenadeTraps.ArmDelay + 0.5, GrenadeTraps.ArmDelay + 1);
        Assert.Equal(goesOff, _raid.Effects.Contains(TrapEffect.Burst));
    }

    [Fact]
    public void Whoever_stood_in_the_laser_as_it_went_on_sets_a_grenade_trap_off_by_vanishing()
    {
        WorldTraps traps = Raid();
        _ = Place(traps, TrapKind.Grenade);
        _raid.Visitors.Add(Beside(Mate));
        Run(traps, 0, GrenadeTraps.ArmDelay + 0.5);
        _raid.Visitors.Clear();
        _raid.Laser += 100;
        Run(traps, GrenadeTraps.ArmDelay + 0.5, GrenadeTraps.ArmDelay + 1);
        Assert.Equal([TrapEffect.Burst], _raid.Effects);
    }

    [Fact]
    public void Nobody_is_looked_for_while_no_trap_has_anything_to_do()
    {
        WorldTraps traps = Raid();
        Run(traps, 0, 1);
        _ = Place(traps, TrapKind.WhiteFlag);
        _ = Place(traps, TrapKind.SurgeCoil);
        Run(traps, 0, SurgeCoils.ArmDelay - 0.1);
        Assert.Equal(0, _raid.Looks);
    }

    private WorldTraps Raid(int most = 10) => new(most, _raid, new Random(1));

    private static void Run(WorldTraps traps, double from, double until)
    {
        for (double at = from; at < until; at += Tick)
        {
            traps.Advance(at);
        }
    }

    private static RaidTrap Place(WorldTraps traps, TrapKind kind, double at = 0)
    {
        DeployableTrapDefinition trap = new(Item, "/Game/Test/BP_Item.BP_Item_C", 1, "/Game/Test/BP_Trap.BP_Trap_C", 1, 0, true, true, true, new DeployPlacementRules(400), [], 800, 40);
        Vector3D place = new(at, 0, 0);
        return traps.Place(new RoundShooter(Owner, 7, 0, place, false), trap, kind, place, default, 0);
    }

    private static MineVisitor Beside(long? who) => new(who, new Vector3D(200, 0, 0), 30, 90, 0);

    /// <summary>A raid of an owner with a squadmate, strangers and maybe a wall around every trap.</summary>
    private sealed class Surroundings : ITrapSurroundings
    {
        public List<MineVisitor> Visitors { get; } = [];

        public List<TrapEffect> Effects { get; } = [];

        public List<Vector3D> Places { get; } = [];

        public bool Wall { get; set; }

        public bool LookedForArcs { get; private set; }

        public int Looks { get; private set; }

        public IReadOnlyList<MineVisitor> Near(Vector3D place, double reach, bool arcs)
        {
            Looks++;
            LookedForArcs |= arcs;
            return [.. Visitors.Where(visitor => WorldMines.Distance(place, visitor) <= reach)];
        }

        public bool AreFriends(long owner, long other) => owner == other || (owner is Owner or Mate && other is Owner or Mate);

        public bool Sees(Vector3D from, Vector3D to) => !Wall;

        public double Laser { get; set; } = 300;

        public double LaserLength(Vector3D from, Vector3D way, double longest) => Laser;

        public void Take(RaidTrap trap, TrapEffect effect, Vector3D place, double world)
        {
            Effects.Add(effect);
            Places.Add(place);
        }
    }
}
