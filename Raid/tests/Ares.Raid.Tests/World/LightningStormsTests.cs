using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>Where and when the lightning storms of a round strike, over open ground.</summary>
public sealed class LightningStormsTests
{
    private const double Precision = 1e-6;
    private const double Tick = 0.05;

    // Bolts that only go for whom they aim at: a storm each second until a lone player's square and the four next to it have one, a bolt every five.
    private static readonly LightningStorm s_aimed = new(new LightningImpact("Effect", [new ArcAttackDamage(ArcDamageType.Shock, 10)], new BlastArea("Area", 300, [], false)))
    {
        WarningSeconds = 2,
        StrikeSpreadSeconds = 0,
        StormEverySeconds = 1,
        StormSeconds = new NumberRange(1000, 1000),
        BoltEverySeconds = new NumberRange(5, 5),
        StormOffset = 0,
        MostStorms = 5,
        FewestStrikes = 0,
        MostStrikes = 0,
        PlayerChance = 100,
        ArcChance = 0,
        SafeSeconds = 90,
        WideSeconds = 0,
    };

    [Fact]
    public void Storms_form_one_after_another_over_the_squares_with_players_and_next_to_them()
    {
        LightningStorms storms = Storms(s_aimed with { MostStorms = 20, PlayerChance = 0 }, [Player(1)]);
        storms.Advance(0);
        Assert.Equal(0, storms.Count);
        for (int second = 1; second <= 3; second++)
        {
            storms.Advance(second);
            Assert.Equal(second, storms.Count);
        }

        Run(storms, 3, 30);
        Assert.Equal(5, storms.Count);
    }

    [Fact]
    public void No_more_storms_form_than_the_round_allows_and_each_passes()
    {
        List<LightningTarget> players = [Player(1)];
        LightningStorms storms = Storms(s_aimed with { MostStorms = 2, StormSeconds = new NumberRange(10, 10), PlayerChance = 0 }, players);
        Run(storms, 0, 9);
        Assert.Equal(2, storms.Count);

        players.Clear();
        Run(storms, 9, 30);
        Assert.Equal(0, storms.Count);
    }

    [Fact]
    public void A_bolt_shows_where_it_strikes_before_it_does()
    {
        LightningStorms storms = Storms(s_aimed with { MostStorms = 1, StrikeSpreadSeconds = 0.4, FewestStrikes = 4, MostStrikes = 4 }, [Player(1)]);
        Assert.Empty(Run(storms, 0, 5.9));
        Assert.Empty(storms.Bolts);

        double announced = 5.9;
        while (storms.Bolts.Count == 0)
        {
            Assert.Empty(storms.Advance(announced += Tick));
        }

        LightningBolt bolt = Assert.Single(storms.Bolts);
        Assert.Equal((1, 4), (bolt.Id, bolt.Strikes.Count));
        Assert.Equal(announced + 2, bolt.StrikesAt, Precision);
        Assert.All(bolt.Strikes, strike => Assert.InRange(strike.Frames, 0, 12));
        Assert.Equal(bolt.Strikes.Average(strike => strike.Place.X), bolt.Center.X, Precision);

        Assert.Empty(Run(storms, announced, bolt.StrikesAt - Tick));
        Assert.Equal(bolt.Strikes.OrderBy(strike => strike.Place.X), Run(storms, bolt.StrikesAt - Tick, bolt.EndsAt + Tick).OrderBy(strike => strike.Place.X));
        Assert.Empty(storms.Bolts);
    }

    [Fact]
    public void Bolts_are_numbered_in_order_and_the_same_seed_rolls_the_same()
    {
        List<LightningBolt> first = Announced(Storms(s_aimed, [Player(1)]), 60);
        Assert.Equal(Enumerable.Range(1, first.Count), first.Select(bolt => (int)bolt.Id));
        Assert.True(first.Count > 5);
        Assert.Equal(first.Select(bolt => bolt.Center), Announced(Storms(s_aimed, [Player(1)]), 60).Select(bolt => bolt.Center));
    }

    [Fact]
    public void It_spares_a_player_who_just_spawned()
    {
        Assert.Empty(Announced(Storms(s_aimed, [Player(1) with { Alive = 89 }]), 60));
        Assert.NotEmpty(Announced(Storms(s_aimed, [Player(1) with { Alive = 90 }]), 60));
    }

    [Fact]
    public void It_misses_a_player_who_stands_by_a_little_and_by_more_right_after_another_strike()
    {
        LightningTarget player = Player(1);
        List<LightningBolt> bolts = Announced(Storms(s_aimed with { WideSeconds = 7 }, [player]), 60);
        Assert.InRange(Distance(player.Feet, bolts[0].Center), 350, 500);

        // A bolt comes every five seconds, each while the player is still harder to hit because of the one before.
        Assert.All(bolts.Skip(1), bolt => Assert.InRange(Distance(player.Feet, bolt.Center), 1500, 2500));
        Assert.All(Announced(Storms(s_aimed, [player]), 60), bolt => Assert.InRange(Distance(player.Feet, bolt.Center), 350, 500));
    }

    [Theory]
    [InlineData(200, 400)]
    [InlineData(700, 900)]
    public void It_strikes_ahead_of_a_player_who_runs_and_to_a_side(double speed, double ahead)
    {
        LightningTarget player = Player(1) with { Velocity = new Vector3D(0, speed, 0) };
        List<LightningBolt> bolts = Announced(Storms(s_aimed, [player]), 60);
        Assert.NotEmpty(bolts);
        foreach (LightningBolt bolt in bolts)
        {
            Assert.Equal(ahead, Distance(player.Feet, bolt.Center), Precision);
            double side = Math.Abs(90 - (Math.Atan2(bolt.Center.Y - player.Feet.Y, bolt.Center.X - player.Feet.X) * 180 / Math.PI));
            Assert.InRange(side, 5, 45);
        }
    }

    [Fact]
    public void A_bolt_goes_for_one_player_of_a_party_and_waits_for_a_busy_one()
    {
        LightningTarget[] players = [Player(1), Player(2) with { Party = 1 }, Player(3) with { Respite = 0.9 }];
        List<LightningBolt> bolts = Announced(Storms(s_aimed, players), 60);
        Assert.NotEmpty(bolts);
        Assert.All(bolts, bolt =>
        {
            Assert.Equal(2, bolt.Strikes.Count);
            Assert.Equal([0, 27], bolt.Strikes.Select(strike => (int)strike.Frames).Order());
        });
        Assert.All(Announced(Storms(s_aimed with { MostPlayers = 1 }, players), 60), bolt => Assert.Single(bolt.Strikes));
    }

    [Fact]
    public void It_goes_for_an_arc_near_enough_and_then_leaves_it_alone_for_a_while()
    {
        // Without players no storm forms: this one stands over a storm point.
        ArcBlastBody[] arcs = [new(4, new Vector3D(1000, 0, 700), 50), new(5, new Vector3D(9000, 0, 700), 50), new(6, new Vector3D(50000, 0, 0), 50)];
        LightningStorms storms = new(s_aimed with { PlayerChance = 0, ArcChance = 100, ArcCooldownSeconds = 1000 }, [new StormPoint("Cell", "Point", default, 10000)], null,
            () => [], () => arcs, 3);
        List<LightningBolt> bolts = Announced(storms, 60);
        Assert.Equal(1, storms.Count);
        Assert.Equal([1000, 9000], bolts.Select(bolt => Assert.Single(bolt.Strikes).Place.X).Order());
        Assert.All(bolts, bolt => Assert.Equal(700, bolt.Center.Z));
    }

    [Fact]
    public void Every_so_often_a_strike_leaves_fossilized_lightning_in_front_of_a_player_outdoors()
    {
        LightningStorm rules = s_aimed with { PlayerChance = 0, Fossil = "Fossil", FossilEverySeconds = 10 };
        LightningTarget player = Player(1) with { Yaw = Math.PI / 2 };
        List<LightningBolt> bolts = Announced(Storms(rules, [player]), 45);
        Assert.Equal(4, bolts.Count);
        Assert.All(bolts, bolt =>
        {
            LightningStrike strike = Assert.Single(bolt.Strikes);
            Assert.Equal((true, 0), (strike.LeavesFossil, strike.Frames));
            Assert.InRange(Distance(player.Feet, strike.Place), 1000, 2500);
            Assert.InRange(Math.Atan2(strike.Place.Y - player.Feet.Y, strike.Place.X - player.Feet.X) * 180 / Math.PI, 30, 150);
        });
        Assert.Empty(Announced(Storms(rules, [player with { Indoors = true }]), 45));
        Assert.Empty(Announced(Storms(rules with { Fossil = null }, [player]), 45));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Advance_ignores_non_finite_and_backward_timestamps_without_poisoning_schedule(double badTime)
    {
        LightningStorms storms = Storms(s_aimed with { MostStorms = 2, PlayerChance = 0 }, [Player(1)]);
        Assert.Empty(storms.Advance(badTime));
        Assert.Equal(0, storms.Count);

        Assert.Empty(storms.Advance(0));
        Assert.Empty(storms.Advance(1));
        Assert.Equal(1, storms.Count);

        // Non-finite and backward times must not break the next valid tick.
        Assert.Empty(storms.Advance(badTime));
        Assert.Empty(storms.Advance(0.5));
        Assert.Empty(storms.Advance(2));
        Assert.Equal(2, storms.Count);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(-5.0)]
    public void Invalid_respite_clamps_to_zero_frames_instead_of_wrapping(double badRespite)
    {
        LightningTarget player = Player(1) with { Respite = badRespite };
        List<LightningBolt> bolts = Announced(Storms(s_aimed with { MostStorms = 1, StrikeSpreadSeconds = 0 }, [player]), 20);
        Assert.NotEmpty(bolts);
        Assert.All(bolts, bolt => Assert.Equal((byte)0, Assert.Single(bolt.Strikes).Frames));
    }

    private static LightningTarget Player(long id) => new(id, id, new Vector3D(20000, 20000, 100), default, 0, 1000, false, 0);

    private static LightningStorms Storms(LightningStorm rules, IReadOnlyList<LightningTarget> players) => new(rules, [], null, () => players, () => [], 3);

    // Advances to a time tick by tick; returns every strike that hit.
    private static List<LightningStrike> Run(LightningStorms storms, double from, double until)
    {
        List<LightningStrike> hits = [];
        for (int step = 1; from + (step * Tick) <= until + Precision; step++)
        {
            hits.AddRange(storms.Advance(from + (step * Tick)));
        }

        return hits;
    }

    // The bolts of some seconds, in the order they are shown.
    private static List<LightningBolt> Announced(LightningStorms storms, double seconds)
    {
        List<LightningBolt> bolts = [];
        for (int step = 0; step * Tick <= seconds; step++)
        {
            storms.Advance(step * Tick);
            bolts.AddRange(storms.Bolts.Where(bolt => bolts.Count == 0 || bolt.Id > bolts[^1].Id));
        }

        return bolts;
    }

    private static double Distance(Vector3D from, Vector3D to) => Math.Sqrt(((to.X - from.X) * (to.X - from.X)) + ((to.Y - from.Y) * (to.Y - from.Y)));
}
