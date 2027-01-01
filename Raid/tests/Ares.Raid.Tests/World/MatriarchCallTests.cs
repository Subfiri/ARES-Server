using Ares.Raid.World.Enemies;
using Ares.Raid.World.Navigation;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Vector3 = System.Numerics.Vector3;

namespace Ares.Raid.Tests.World;

/// <summary>The calls with which the Matriarch brings other ARCs to its side.</summary>
public sealed class MatriarchCallTests
{
    private static readonly CapabilityStatePath s_windUp = Call("mobility").States.WindUp;

    [Fact]
    public void It_calls_fast_arcs_first_which_land_between_it_and_its_target()
    {
        WalkerYard yard = Yard();
        yard.Player(9000);
        yard.Fight();
        yard.Until(() => yard.Arcs.ArrivalsPending > 0, 5);
        Assert.InRange(yard.Now, 2, 3);
        Vector3D[] places = [.. yard.Arcs.Arrivals.Select(arrival => arrival.Location)];
        Assert.Equal(6, places.Length);
        Vector3D ahead = yard.Pose.Location with { X = yard.Pose.Location.X + 5000 };
        Assert.All(places, place => Assert.InRange(Level(place, ahead), 0, 1300));
        yard.Until(() => yard.Arcs.ArrivalsPending == 0, 7);
        Assert.Equal(["fireball", "fireball", "fireball", "hornet", "hornet", "leaper"], Called(yard));
        Assert.Equal([Call("mobility").CapabilityId], Started(yard));
    }

    [Fact]
    public void Its_calls_bring_others_when_the_target_is_far_away()
    {
        WalkerYard yard = Yard();
        yard.Player(17000);
        yard.Fight();
        yard.Until(() => yard.Arcs.ArrivalsPending > 0, 5);
        yard.Until(() => yard.Arcs.ArrivalsPending == 0, 7);
        Assert.Equal(["hornet", "hornet", "rocketeer", "wasp", "wasp", "wasp"], Called(yard));
    }

    [Fact]
    public void None_lands_near_a_player_who_stands_where_the_group_comes_down()
    {
        WalkerYard yard = Yard();
        yard.Player(5000);
        yard.Fight();
        Vector3D[] places = Places(yard);
        Assert.Equal(6, places.Length);
        Assert.InRange(Level(yard.Players[0].Location, yard.Pose.Location with { X = yard.Pose.Location.X + 5000 }), 0, 300);
        Assert.All(places, place => Assert.True(Level(place, yard.Players[0].Location) >= 1000));
    }

    [Fact]
    public void None_lands_near_a_player_who_vanished_either()
    {
        WalkerYard free = Yard();
        free.Player(8000);
        free.Fight();
        Vector3D taken = Places(free)[0];

        WalkerYard yard = Yard();
        yard.Player(8000);
        yard.Vanished.Add(taken);
        yard.Fight();
        Vector3D[] places = Places(yard);
        Assert.NotEmpty(places);
        Assert.All(places, place => Assert.True(Level(place, taken) >= 1000));
    }

    [Fact]
    public void None_lands_in_a_building_beside_where_the_group_comes_down()
    {
        // Its wall is 5 m to the left of the way to the player.
        WalkerYard yard = new(Arcs.Matriarch, shutIn: false, (new Vector3D(WalkerYard.Place.X + 6000, WalkerYard.Place.Y + 3500, WalkerYard.FloorHeight + 1000), new Vector3(3000, 3000, 1000)));
        yard.Player(9000);
        yard.Fight();
        Vector3D[] places = Places(yard);
        Assert.Equal(6, places.Length);
        Assert.All(places, place => Assert.True(place.Y < WalkerYard.Place.Y + 500));
        Assert.True(places.Max(place => place.Z) < WalkerYard.FloorHeight + 1000);
    }

    [Fact]
    public void Those_on_the_ground_land_only_where_they_can_walk_away()
    {
        Dictionary<string, IGroundPaths> ways = Arcs.All.Select(arc => arc.GroundAgent).OfType<string>().Distinct().ToDictionary(agent => agent, IGroundPaths (_) => new RockBeside());
        WalkerYard yard = new(Arcs.Matriarch, shutIn: false, null, ways);
        yard.Player(9000);
        yard.Fight();
        yard.Until(() => yard.Arcs.ArrivalsPending > 0, 5);
        Vector3D[] places = [.. yard.Arcs.Arrivals.Where(arrival => arrival.Class.GroundAgent is not null).Select(arrival => arrival.Location)];
        Assert.Equal(4, places.Length);
        Assert.All(places, place => Assert.True(place.Y <= RockBeside.Edge));
    }

    [Theory]
    [InlineData("matriarch", 0)]
    [InlineData("bombardier", 2)]
    public void A_call_whose_target_is_lost_before_it_is_out_breaks_off_unless_it_lands_around_the_caller(string name, int coming)
    {
        WalkerYard yard = new(Arcs.Find(name)!, shutIn: false);
        yard.Player(9000);
        yard.Fight();
        yard.Run(1);
        Assert.Single(yard.Started(), capability => yard.Arc.Class.Backup!.Value.Calls.Any(call => call.Ability.CapabilityId == capability));
        Assert.True(yard.Arcs.ForceAlertness(yard.Arc, new ArcForcedAlertness(ArcAiState.Idle, 0)));
        yard.Run(2);
        Assert.Equal(coming, yard.Arcs.ArrivalsPending);
        if (coming > 0)
        {
            return;
        }

        // It costs no pause.
        yard.Fight();
        yard.Until(() => yard.Arcs.ArrivalsPending == 6, 4);
    }

    [Fact]
    public void It_uses_one_call_after_the_other_once_enough_of_the_called_are_gone()
    {
        WalkerYard yard = Yard();
        yard.Player(9000);
        yard.Fight();
        (double first, string[] fast) = Next(yard, 5);
        KillCalled(yard);
        (double second, string[] close) = Next(yard, 100);
        KillCalled(yard);
        (double third, string[] strong) = Next(yard, 100);
        KillCalled(yard);

        // It winds up for two seconds before each.
        Assert.InRange(second - first, 90, 93);
        Assert.InRange(third - second, 90, 93);
        Assert.Equal(6, fast.Length);
        Assert.Equal(["bastion", "tick", "tick", "tick", "tick", "tick", "tick", "wasp", "wasp", "wasp"], close);
        Assert.Equal(["bastion", "bombardier", "leaper", "rocketeer"], strong);

        // The strongest call is followed by the longest pause.
        yard.Run(280);
        Assert.Empty(Called(yard));
        (double fourth, string[] again) = Next(yard, 30);
        Assert.InRange(fourth - third, 300, 303);
        Assert.Equal(fast, again);
    }

    [Fact]
    public void It_calls_no_more_while_those_it_called_are_too_dangerous()
    {
        // Without what explodes: that also kills the ARCs around the player.
        WalkerYard yard = new(Arcs.Matriarch, shutIn: false,
            static build => build with { Profile = build.Profile with { Shooting = null, Shockwaves = [], Jump = null, Stomp = null } });
        yard.Player(9000);
        yard.Fight();
        _ = Next(yard, 5);
        yard.Run(150);
        Assert.Equal(6, Called(yard).Length);
        Assert.Single(Started(yard));

        // A Hornet less is not enough; without the Leaper they are few enough, and it waits a while longer.
        yard.Arcs.Kill(Living(yard).First(arc => arc.Class == Arcs.Hornet));
        yard.Run(30);
        Assert.Single(Started(yard));
        yard.Arcs.Kill(Living(yard).Single(arc => arc.Class == Arcs.Leaper));
        yard.Run(19);
        Assert.Single(Started(yard));
        yard.Until(() => Started(yard).Count == 2, 2);
        Assert.Equal(Call("closeRange").CapabilityId, Started(yard)[^1]);
    }

    [Fact]
    public void It_calls_no_one_without_a_fight()
    {
        WalkerYard yard = Yard();
        yard.Run(60);
        Assert.Empty(Started(yard));
        Assert.Single(yard.Arcs.All);
    }

    [Fact]
    public void Stunned_it_breaks_off_its_call_and_starts_it_again_afterwards()
    {
        WalkerYard yard = Yard();
        yard.Player(9000);
        yard.Fight();
        yard.Until(() => yard.States().Contains(s_windUp), 2);
        yard.Run(1);
        Assert.True(yard.Arcs.Stun(yard.Arc, yard.Now + 12, 1));
        yard.Run(11.9);
        Assert.Empty(Called(yard));
        Assert.Equal(0, yard.Arcs.ArrivalsPending);
        yard.Until(() => yard.Arcs.ArrivalsPending == 6, 5);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(3, 6)]
    public void No_one_comes_to_a_dead_one(double seconds, int pending)
    {
        WalkerYard yard = Yard();
        yard.Player(9000);
        yard.Fight();
        yard.Run(seconds);
        Assert.Equal(pending, yard.Arcs.ArrivalsPending);
        Assert.True(yard.Arcs.Kill(yard.Arc));
        yard.Run(120);
        Assert.Empty(Called(yard));
        Assert.Equal(0, yard.Arcs.ArrivalsPending);
    }

    [Fact]
    public void It_fires_its_missiles_while_its_call_winds_down()
    {
        WalkerYard yard = Yard();
        Assert.SkipWhen(TestGameData.Arc(Arcs.Matriarch).Weapon is null, "The game data was extracted before it had the Matriarch's missiles");
        yard.Player(9000);
        yard.Fight();
        yard.Run(25);
        AbilityStates states = Call("mobility").States;
        Assert.Contains(states.WindDown, yard.States());
        Assert.DoesNotContain(states.Idle, yard.States());
        Assert.True(yard.States().Count(state => state == MatriarchMissiles.States.Shot) >= 3);
    }

    [Fact]
    public void It_stomps_while_its_call_winds_down()
    {
        WalkerYard yard = Yard();
        Assert.SkipWhen(TestGameData.Arc(Arcs.Matriarch).Stomp is null, "The game data was extracted before it had stomps");
        yard.Player(1700, 400);
        yard.Fight();
        yard.Run(25);
        AbilityStates states = Call("mobility").States;
        Assert.Contains(states.WindDown, yard.States());
        Assert.DoesNotContain(states.Idle, yard.States());
        Assert.Contains(Arcs.Matriarch.Stomp!.States.Active, yard.States());
    }

    // She stays where she is, so a player stays as far from her.
    private static WalkerYard Yard() => new(Arcs.Matriarch, shutIn: false, WalkerYard.StaysThere);

    private static ArcAbility Call(string name) => Arcs.Matriarch.Backup!.Value.Calls.Single(call => call.Name == name).Ability;

    // Runs until the next call is out and all it brings arrived: when it went out, and whom it brought.
    private static (double At, string[] Arcs) Next(WalkerYard yard, double seconds)
    {
        yard.Until(() => yard.Arcs.ArrivalsPending > 0, seconds);
        double at = yard.Now;
        yard.Until(() => yard.Arcs.ArrivalsPending == 0, 7);
        return (at, Called(yard));
    }

    // Runs until the first call is out: where those it brings will land.
    private static Vector3D[] Places(WalkerYard yard)
    {
        yard.Until(() => yard.Arcs.ArrivalsPending > 0, 5);
        return [.. yard.Arcs.Arrivals.Select(arrival => arrival.Location)];
    }

    private static void KillCalled(WalkerYard yard) => Array.ForEach([.. Living(yard)], arc => Assert.True(yard.Arcs.Kill(arc)));

    private static IEnumerable<WorldArc> Living(WalkerYard yard) => yard.Arcs.All.Where(arc => arc.Index != yard.Arc.Index && !arc.Destroyed && !yard.Arcs.IsWreck(arc));

    private static string[] Called(WalkerYard yard) => [.. Living(yard).Select(arc => arc.Class.Name).Order(StringComparer.Ordinal)];

    // The capability of each call it started.
    private static List<byte> Started(WalkerYard yard) =>
        [.. yard.Started().Where(capability => Arcs.Matriarch.Backup!.Value.Calls.Any(call => call.Ability.CapabilityId == capability))];

    private static double Level(Vector3D from, Vector3D to) => double.Hypot(from.X - to.X, from.Y - to.Y);

    // Flat ground, but on one side the top of a rock that nothing gets away from.
    private sealed class RockBeside : IGroundPaths
    {
        public static double Edge => WalkerYard.Place.Y + 600;

        public IReadOnlyList<Vector3D> Find(Vector3D from, Vector3D to) => [to];

        public Vector3D? Nearest(Vector3D point, double maxDistance) => point with { Z = WalkerYard.FloorHeight };

        public Vector3D? Start(Vector3D near, IReadOnlyList<Vector3D> places, double maxDistance) => near;

        public GroundSpot? Spot(Vector3D point, double maxDistance, int? piece) => new GroundSpot(point with { Z = WalkerYard.FloorHeight }, point.Y > Edge ? 1 : 0);

        public bool IsRoomy(int piece) => piece == 0;
    }
}
