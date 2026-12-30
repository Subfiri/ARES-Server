using Ares.Common.Game.Raids;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

public sealed class DistantLandingsTests
{
    private const double FullTime = 1800;

    private static readonly DistantLandingRules s_rules = new(true, 16.5, true, 180, 240, true, 25);

    private static readonly DistantLandingsPlacement s_placement = new("/Game/Cell", "Manager", new Vector3D(1000, 2000, -300))
    {
        Landings =
        [
            new DistantLanding(new Vector3D(150000, 100000, 5000), 300, 50000, false, 16.5),
            new DistantLanding(new Vector3D(140000, 70000, 6000), 120, 50000, false, 16.5),
            new DistantLanding(new Vector3D(50000, 0, -4000), 1.25, 20000, true, 16.5),
        ],
    };

    [Fact]
    public void Places_are_on_the_circle_around_their_centre_and_differ_between_raids()
    {
        HashSet<Vector3D> places = [];
        for (int seed = 0; seed < 50; seed++)
        {
            DistantLandings landings = new(s_placement, s_rules, seed);
            RolledLanding first = landings.Rolled[0];
            Assert.Equal(50000, Flat(first.Place, new Vector3D(151000, 102000, 0)), 3);
            Assert.Equal(4700, first.Place.Z);
            double direction = Math.Atan2(first.Place.Y - 2000, first.Place.X - 1000) * 180 / Math.PI;
            Assert.InRange(first.Yaw - direction, -45, 45);
            places.Add(first.Place);

            Assert.All(landings.Flights, flight => Assert.InRange(flight.Height, 100000, 500000));
            Assert.Equal(0, landings.Flights[0].After);
            Assert.InRange(landings.Flights[1].After, 180, 240);
            Assert.Equal(1500000, Flat(landings.Smoke!.Location, s_placement.Location), 3);
            Quaternion turn = landings.Smoke.Rotation;
            Assert.Equal(1, (turn.X * turn.X) + (turn.Y * turn.Y) + (turn.Z * turn.Z) + (turn.W * turn.W), 9);
        }

        Assert.Equal(50, places.Count);
        Assert.Equal(new DistantLandings(s_placement, s_rules, 7).Rolled, new DistantLandings(s_placement, s_rules, 7).Rolled);
    }

    [Fact]
    public void The_smoke_column_stays_out_of_the_parts_of_the_horizon_it_may_not_stand_in()
    {
        DistantLandingsPlacement placement = s_placement with { SmokeExclusions = [new HorizonRange(0, 0.5), new HorizonRange(0.75, 1)] };
        for (int seed = 0; seed < 50; seed++)
        {
            SmokeColumn smoke = new DistantLandings(placement, s_rules, seed).Smoke!;
            double share = Math.Atan2(smoke.Location.Y - 2000, smoke.Location.X - 1000) / Math.Tau;
            Assert.InRange(share < 0 ? share + 1 : share, 0.5, 0.75);
        }
    }

    [Fact]
    public void Each_landing_starts_once_early_enough_to_hit_at_its_time()
    {
        DistantLandings landings = new(s_placement, s_rules, 1);
        List<(int Landing, double TimeLeft)> starts = [];
        for (int tick = 0; tick <= FullTime * 30; tick++)
        {
            double timeLeft = FullTime - (tick / 30.0);
            int before = landings.Starts.Count;
            landings.Advance(timeLeft, tick / 30.0, []);
            starts.AddRange(landings.Starts.Skip(before).Select(landing => (landing, timeLeft)));
        }

        Assert.Equal([0, 1, 2], starts.Select(start => start.Landing));
        Assert.All(starts.Zip([316.5, 136.5, 17.75]), pair => Assert.InRange(pair.First.TimeLeft, pair.Second - 0.05, pair.Second));
        Assert.Equal(0, landings.BeganAt);
    }

    [Theory]
    [InlineData(400, new int[0], new[] { 0, 1, 2 })]
    [InlineData(310, new[] { 0 }, new[] { 0, 1, 2 })]
    [InlineData(290, new int[0], new[] { 1, 2 })]
    [InlineData(125, new[] { 1 }, new[] { 1, 2 })]
    [InlineData(60, new int[0], new[] { 2 })]
    [InlineData(5, new[] { 2 }, new[] { 2 })]
    [InlineData(0, new int[0], new int[0])]
    public void A_jump_of_the_clock_starts_at_most_the_landing_still_falling_and_leaves_the_later_ones(double to, int[] atOnce, int[] all)
    {
        DistantLandings landings = new(s_placement, s_rules, 1);
        landings.Advance(FullTime, 0, []);
        landings.Advance(to, 1, []);
        Assert.Equal(atOnce, landings.Starts);
        for (double timeLeft = to; timeLeft > -95; timeLeft -= 0.05)
        {
            landings.Advance(timeLeft, 2, []);
        }

        Assert.Equal(all, landings.Starts);
    }

    [Fact]
    public void A_landing_starts_again_once_the_clock_is_moved_back_before_it()
    {
        DistantLandings landings = new(s_placement, s_rules, 1);
        foreach (double timeLeft in (double[])[FullTime, 316, 315, 318, 316, 130, 317, 316])
        {
            landings.Advance(timeLeft, 0, []);
        }

        Assert.Equal([0, 0, 1, 0], landings.Starts);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Non_finite_elapsed_is_rejected_and_non_finite_advance_is_ignored(double badValue)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new DistantLandings(s_placement, s_rules, 1, elapsed: badValue));

        DistantLandings landings = new(s_placement, s_rules, 1);
        landings.Advance(badValue, 10, []);
        landings.Advance(FullTime, badValue, []);
        Assert.Null(landings.BeganAt);
        Assert.Equal(0, landings.FlightsStarted);
        Assert.Empty(landings.Starts);
        Assert.Empty(landings.Events);
    }

    [Fact]
    public void Turned_off_or_without_the_actor_a_raid_has_none()
    {
        DistantLandings off = new(s_placement, s_rules with { Landings = false, SkyLights = false, SmokeColumn = false }, 1);
        DistantLandings missing = new(null, s_rules, 1);
        foreach (DistantLandings landings in (DistantLandings[])[off, missing])
        {
            landings.Advance(FullTime, 0, []);
            landings.Advance(316, 1, []);
            Assert.Empty(landings.Starts);
            Assert.True(landings is { Lights: null, Flights.Count: 0, Smoke: null, Rolled.Count: 0, Events.Count: 0 });
        }
    }

    [Fact]
    public void The_lights_fly_at_the_start_and_once_more_whatever_the_clock_shows()
    {
        DistantLandings landings = new(s_placement, s_rules, 1);
        Assert.Null(landings.Lights);
        landings.Advance(FullTime, 20, []);
        Assert.Same(landings.Flights[0], landings.Lights);

        // The raid's clock is moved, the flight still comes at its own time.
        double second = 20 + landings.Flights[1].After;
        landings.Advance(1000, second - 0.1, []);
        Assert.Equal(1, landings.FlightsStarted);
        landings.Advance(1700, second, []);
        Assert.Same(landings.Flights[1], landings.Lights);
        landings.Advance(1500, second + 1000, []);
        Assert.Equal(2, landings.FlightsStarted);

        string[] logged = [.. landings.Events.Where(entry => entry.Name == DistantLandings.LightsEventName).Select(entry => entry.Text)];
        Assert.Equal(2, logged.Length);
        Assert.StartsWith("1/2 starts 0 s into the raid, for 60 s, from heading ", logged[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Each_start_is_logged_with_the_time_left_the_place_and_the_distance_to_each_player()
    {
        DistantLandings landings = new(s_placement, s_rules, 1);
        landings.Advance(FullTime, 0, []);
        Vector3D place = landings.Rolled[0].Place;
        landings.Advance(316.4, 1, [new LandingWitness(42, place with { X = place.X + 150000 }), new LandingWitness(43, place with { Z = place.Z + 2000 })]);
        landings.Advance(17.7, 2, [new LandingWitness(42, place)]);

        Assert.Equal(
            [
                FormattableString.Invariant($"1/3 starts with 316.4 s left, hits in 16.5 s, ({place.X:0},{place.Y:0},{place.Z:0}); players: 42 at 1500 m, 43 at 20 m"),
                "3/3 starts with 17.7 s left, hits in 16.5 s, 200 m in front of each player; players: 42 at 200 m",
            ],
            landings.Events.Where(entry => entry.Name == DistantLandings.EventName).Select(entry => entry.Text));
    }

    [Fact]
    public void A_client_gets_the_actor_with_its_cell_then_a_call_for_each_landing()
    {
        (ScriptedPlayer session, DistantLandingCatalog catalog) = Session();
        double at = Play(session, 500);
        ChannelBunch open = Assert.Single(Landings(session));
        Assert.True(open.Opened);
        Assert.Equal(catalog.OpenBunch(session.Raid.Landings, open.Sequence!.Value).Payload, open.Payload);

        // Each call starts the landing after the one the client counted last, so nothing else is needed.
        _ = ((double[])[317, 316.4, 200, 137, 136.4, 18, 17.7, 1, 0]).Aggregate(at, (time, timeLeft) => Play(session, timeLeft, time));

        Assert.Equal([0, 1, 2], session.Raid.Landings.Starts);
        Assert.Equal([Text(open), Text(catalog.StartBunch()), Text(catalog.StartBunch()), Text(catalog.StartBunch())], Landings(session).Select(Text));
    }

    [Fact]
    public void After_a_jump_or_a_step_back_the_client_is_told_which_landing_comes_next()
    {
        (ScriptedPlayer session, DistantLandingCatalog catalog) = Session();
        double at = Play(session, 500);
        session.Sent.Clear();

        // Over the first landing to the second one, then back to the first.
        at = Play(session, 130, at);
        at = Play(session, 320, at);
        Play(session, 316, at);
        Assert.Equal([Text(catalog.BeforeBunch(1)), Text(catalog.StartBunch()), Text(catalog.BeforeBunch(0)), Text(catalog.StartBunch())], Landings(session).Select(Text));
    }

    [Fact]
    public void A_late_client_is_not_shown_past_landings_and_gets_the_next_one_right()
    {
        (ScriptedPlayer session, DistantLandingCatalog catalog) = Session();
        double at = Play(session, 500);
        at = Play(session, 316, at);
        ScriptedPlayer late = new(session, 43);
        late.Possess();
        late.ReportVisible((catalog.Placement.Cell, true, false));
        at = Play(late, 250, at);
        ChannelBunch open = Assert.Single(Landings(late));
        Assert.Equal(catalog.OpenBunch(session.Raid.Landings, open.Sequence!.Value).Payload, open.Payload);

        at = Play(late, 137, at);
        Play(late, 136, at);
        Assert.Equal([0, 1], session.Raid.Landings.Starts);
        Assert.Equal([Text(open), Text(catalog.StartBunch())], Landings(late).Select(Text));
    }

    [Fact]
    public void The_actor_closes_with_its_cell_and_opens_again_with_the_landings_so_far()
    {
        (ScriptedPlayer session, DistantLandingCatalog catalog) = Session();
        double at = Play(session, 316, Play(session, 500));
        session.Sent.Clear();
        session.ReportVisible((catalog.Placement.Cell, false, false));
        at = Play(session, 300, at);
        Assert.Equal(Bunches.LevelUnloaded, Assert.Single(Landings(session)).CloseReason);

        // The second landing starts while the client has no actor for it.
        at = Play(session, 137, at);
        at = Play(session, 136, at);
        session.Sent.Clear();
        session.ReportVisible((catalog.Placement.Cell, true, false));
        at = Play(session, 100, at);
        Assert.True(Assert.Single(Landings(session)).Opened);
        session.Sent.Clear();
        at = Play(session, 18, at);
        Play(session, 17.7, at);
        Assert.Equal([Text(catalog.StartBunch())], Landings(session).Select(Text));
    }

    [Fact]
    public void A_player_who_left_the_raid_gets_no_landing()
    {
        (ScriptedPlayer session, _) = Session();
        double at = Play(session, 500);
        Assert.Equal(AdminRefusal.None, session.Channels.Extract());
        at = Play(session, 400, at);
        Assert.True(session.Member.Departed);
        session.Sent.Clear();
        Play(session, 316, at);
        Assert.Equal([0], session.Raid.Landings.Starts);
        Assert.Empty(Landings(session));
        Assert.EndsWith("players: none", session.Raid.Landings.Events[^1].Text, StringComparison.Ordinal);
    }

    [Fact]
    public void The_second_flight_of_the_lights_reaches_a_client_that_has_the_actor_and_one_that_comes_after_it()
    {
        (ScriptedPlayer session, DistantLandingCatalog catalog) = Session();
        double at = Play(session, 1000);
        string open = Text(Assert.Single(Landings(session)));
        double second = at + session.Raid.Landings.Flights[1].After;
        Play(session, 1000, second);
        DistantLandings landings = session.Raid.Landings;
        Assert.Equal(2, landings.FlightsStarted);
        Assert.Equal([open, Text(catalog.LightsBunch(landings))], Landings(session).Select(Text));

        // The flight the client gets carries its own start, on the clock the raid began on.
        Dictionary<string, object?> values = Decoded(catalog.LightsBunch(landings));
        Assert.Equal(landings.BeganAt + landings.Flights[1].After, values[$"{PropertyNames.DistantLightsData}.{PropertyNames.StartTime}"]);
        Assert.Equal(landings.Flights[1].Angle, values[$"{PropertyNames.DistantLightsData}.{PropertyNames.NormalizedStartingAngle}"]);

        ScriptedPlayer late = new(session, 43);
        late.Possess();
        late.ReportVisible((catalog.Placement.Cell, true, false));
        Play(late, 900, second + 1);
        ChannelBunch opened = Assert.Single(Landings(late));
        Assert.Equal(catalog.OpenBunch(landings, opened.Sequence!.Value).Payload, opened.Payload);
    }

    private static (ScriptedPlayer Session, DistantLandingCatalog Catalog) Session()
    {
        Assert.SkipWhen(TestGameData.Dam.DistantLandings.IsEmpty, "The game data was extracted without the distant landings");
        ScriptedPlayer session = new();
        session.Possess();
        DistantLandingCatalog catalog = session.Raid.LandingCatalog!;
        session.ReportVisible((catalog.Placement.Cell, true, false));
        return (session, catalog);
    }

    // Moves the raid's clock to a time left, then lets the raid run for a few ticks.
    private static double Play(ScriptedPlayer session, double timeLeft, double at = 100)
    {
        Assert.True(session.Operator.SetTimeLeft(timeLeft));
        for (int step = 0; step < 4; step++)
        {
            at += 0.03;
            session.Raid.Tick(at);
            session.Service(at);
        }

        return at;
    }

    private static List<ChannelBunch> Landings(ScriptedPlayer session) => [.. session.Sent.Where(bunch => bunch.Channel == ChannelLayout.DistantLandings)];

    private static Dictionary<string, object?> Decoded(ChannelBunch bunch) =>
        new PropertyCodec(new ValueCodec(GameReplication.Catalog, [KnownEnums.NetRole])).Decode(
            new PropertyLayout(GameReplication.Catalog, ClassPaths.DistantArcActivityManager),
            ActorContentBlock.Read(new BitReader(bunch.Payload, bunch.PayloadBits)), swapActorRoles: false);

    private static string Text(ChannelBunch bunch) => $"{bunch.PayloadBits}:{Convert.ToHexStringLower(bunch.Payload)}";

    private static double Flat(Vector3D a, Vector3D b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));
}
