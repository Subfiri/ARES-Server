using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Navigation;
using Ares.Raid.World.Sight;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.Tests.World;

/// <summary>How a giant chooses between its moves and attacks, with made-up ones.</summary>
public sealed class ArcMoveChoiceTests
{
    private const double Tick = 1.0 / 30;
    private const ulong Target = 7;
    private const int Blow = 3;
    private const int Beam = 4;

    private readonly Facts _facts = new();
    private double _now;

    [Fact]
    public void The_highest_score_wins_and_the_lowest_of_its_scores_counts()
    {
        ArcMoveChoice choice = Choice(
            Attack("Weak", Blow, Always(0.9), Always(0.2)),
            Attack("Strong", Beam, Always(0.5), Always(0.4)));
        Assert.False(Next(choice));
        Assert.Equal("Strong", choice.Doing);
        Assert.Equal(Beam, choice.Attack.CapabilityId);
    }

    [Fact]
    public void Factors_multiply_the_lowest_score()
    {
        ArcMoveChoice choice = Choice(
            Attack("Halved", Blow, Always(0.8)) with { Factors = [Always(0.5)] },
            Attack("Whole", Beam, Always(0.5)));
        _ = Next(choice);
        Assert.Equal("Whole", choice.Doing);
    }

    [Fact]
    public void An_attack_that_cannot_be_used_is_not_chosen()
    {
        _facts.States[Blow] = ArcAttackState.Unusable;
        ArcMoveChoice choice = Choice(Attack("Blow", Blow), Attack("Beam", Beam, Always(0.1)));
        _ = Next(choice);
        Assert.Equal("Beam", choice.Doing);
    }

    [Theory]
    [InlineData(false, "Turn")]
    [InlineData(true, "Blow")]
    public void It_shoots_at_someone_it_did_not_notice_only_over_a_clear_line(bool clear, string expected)
    {
        _facts.Clear = clear;
        ArcMoveChoice choice = Choice(
            Attack("Blow", Blow, By(ArcMoveMeasure.ClearShot, (0, 0), (0.9, 1))),
            new ArcMove("Turn", [Always(0.05)], []) { Turn = new ArcMoveTurn(10, 0.5, 5, false) });
        Assert.False(Next(choice, new Vector3D(12000, 0, 0), sees: false));
        Assert.Equal(expected, choice.Doing);
    }

    [Fact]
    public void It_sees_a_move_through_whatever_its_target_does()
    {
        ArcMoveChoice choice = Choice(
            new ArcMove("Near", [By(ArcMoveMeasure.Distance, (0, 1), (5000, 0))], []) { Trip = Trip() },
            new ArcMove("Far", [By(ArcMoveMeasure.Distance, (0, 0), (5000, 1))], []) { Trip = Trip() });
        Assert.True(Next(choice, new Vector3D(1000, 0, 0)));
        Assert.Equal("Near", choice.Doing);
        Double3 goal = Assert.NotNull(choice.Goal);

        // Its target runs far away: only once it is there, it chooses again.
        for (int tick = 0; tick < 30; tick++)
        {
            Assert.True(Next(choice, new Vector3D(5000, 0, 0)));
            Assert.Equal(("Near", goal), (choice.Doing, choice.Goal));
        }

        Assert.True(Next(choice, new Vector3D(5000, 0, 0), ground: goal));
        Assert.Equal("Far", choice.Doing);
    }

    [Fact]
    public void An_attack_is_asked_for_until_it_starts_and_lasts_until_it_is_over()
    {
        ArcMoveChoice choice = Choice(Attack("Blow", Blow));
        _ = Next(choice);
        Assert.Equal(Blow, choice.Attack.CapabilityId);
        _facts.States[Blow] = ArcAttackState.Runs;
        _ = Next(choice);
        Assert.Equal(("Blow", null), (choice.Doing, choice.Attack.CapabilityId));
        _facts.States[Blow] = ArcAttackState.Cools;
        _ = Next(choice);
        Assert.Equal(("Blow", null), (choice.Doing, choice.Attack.CapabilityId));

        // Over, it is the best there is again.
        _facts.States[Blow] = ArcAttackState.Ready;
        _ = Next(choice);
        Assert.Equal(("Blow", Blow), (choice.Doing, choice.Attack.CapabilityId));
    }

    [Fact]
    public void Some_attacks_let_it_choose_again_while_they_cool_down()
    {
        ArcMove blow = Attack("Blow", Blow) with { Attack = new ArcMoveAttack(Blow) { UntilCooling = true } };
        ArcMoveChoice choice = Choice(blow, Attack("Beam", Beam, Always(0.5)));
        _ = Next(choice);
        _facts.States[Blow] = ArcAttackState.Runs;
        _ = Next(choice);
        Assert.Equal("Blow", choice.Doing);
        _facts.States[Blow] = ArcAttackState.Cools;
        _ = Next(choice);
        Assert.Equal("Beam", choice.Doing);
    }

    [Fact]
    public void An_attack_that_does_not_start_is_given_up()
    {
        ArcMoveChoice choice = Choice(
            Attack("Blow", Blow, By(ArcMoveMeasure.SinceLast, (0, 0), (10, 1))),
            Attack("Beam", Beam, Always(0.5)));
        _ = Next(choice);
        Assert.Equal("Blow", choice.Doing);
        Run(choice, 0.6);
        Assert.Equal("Beam", choice.Doing);
    }

    [Fact]
    public void It_turns_to_its_target_first()
    {
        ArcMoveChoice choice = Choice(Attack("Blow", Blow) with { Turn = new ArcMoveTurn(10, 0.5, 5, Anyway: false) });
        Vector3D beside = new(0, 3000, 0);
        _ = Next(choice, beside);
        Assert.Null(choice.Attack.CapabilityId);
        Assert.Equal("Blow", choice.Doing);

        // It has to face it for half a second.
        Run(choice, 0.4, beside, ahead: new Double3(0, 1, 0));
        Assert.Null(choice.Attack.CapabilityId);
        Run(choice, 0.2, beside, ahead: new Double3(0, 1, 0));
        Assert.Equal(Blow, choice.Attack.CapabilityId);
    }

    [Theory]
    [InlineData(true, Blow)]
    [InlineData(false, null)]
    public void One_that_never_gets_to_face_it_gives_up_or_attacks_anyway(bool anyway, int? asked)
    {
        ArcMoveChoice choice = Choice(Attack("Blow", Blow, By(ArcMoveMeasure.SinceLast, (0, 0), (100, 1))) with { Turn = new ArcMoveTurn(10, 0.5, 2, anyway) });
        Run(choice, 2.2, new Vector3D(0, 3000, 0));
        Assert.Equal(asked, choice.Attack.CapabilityId);
    }

    [Fact]
    public void With_too_few_legs_it_attacks_without_turning()
    {
        ArcMoveChoice choice = Choice(Attack("Blow", Blow) with { Turn = new ArcMoveTurn(10, 0.5, 5, Anyway: false) { LeastLegs = 4 } });
        _ = Next(choice, new Vector3D(0, 3000, 0), legs: 3);
        Assert.Equal(Blow, choice.Attack.CapabilityId);
    }

    [Fact]
    public void Without_a_place_for_the_best_move_it_does_the_next_best()
    {
        // Nowhere is as far away as the first one asks for.
        ArcPlaces nowhere = GiantShape.Ring(ArcPlaceOf.Self, 2000, 3000);
        nowhere = nowhere with { Tests = [nowhere.Tests[0] with { Least = 9000 }] };
        ArcMoveChoice choice = Choice(
            new ArcMove("Nowhere", [Always(1)], []) { Trip = Trip() with { Places = nowhere } },
            new ArcMove("Somewhere", [Always(0.1)], []) { Trip = Trip() });
        Assert.True(Next(choice));
        Assert.Equal("Somewhere", choice.Doing);
    }

    [Fact]
    public void A_player_who_stands_still_does_not_make_it_stand_still()
    {
        // As soon as one is over, the other is the better one.
        ArcMoveChoice choice = Choice(
            new ArcMove("One", [By(ArcMoveMeasure.SinceLast, (0, 0), (10, 1))], []) { Trip = Trip() },
            new ArcMove("Other", [By(ArcMoveMeasure.SinceLast, (0, 0), (10, 1))], []) { Trip = Trip() });
        List<string?> done = [];
        Double3 ground = default;
        for (int move = 0; move < 6; move++)
        {
            Assert.True(Next(choice, ground: ground));
            done.Add(choice.Doing);
            ground = choice.Goal!.Value;
        }

        Assert.Equal(3, done.Count(static name => name == "One"));
        Assert.Equal(3, done.Count(static name => name == "Other"));
    }

    [Fact]
    public void Damage_counts_for_as_long_as_the_score_looks_back()
    {
        ArcMoveChoice choice = Choice(
            Attack("Angry", Blow, By(ArcMoveMeasure.Hurt, (0, 0), (100, 1)) with { Seconds = 5 }),
            Attack("Calm", Beam, Always(0.5)));
        _facts.States[Beam] = ArcAttackState.Unusable;
        _ = Next(choice);
        Assert.Null(choice.Doing);
        choice.Hurt(_now, 60);
        choice.Hurt(_now, 60);
        Run(choice, 1.1);
        Assert.Equal("Angry", choice.Doing);

        choice.Drop(_now);
        _facts.States[Beam] = ArcAttackState.Ready;
        _facts.States[Blow] = ArcAttackState.Ready;
        _now += 5;
        _ = Next(choice);
        Assert.Equal("Calm", choice.Doing);
    }

    [Fact]
    public void Its_shield_stays_down_during_some_moves()
    {
        ArcMoveChoice choice = Choice(Attack("Blow", Blow) with { KeepsShieldDown = true });
        Assert.False(choice.Attack.KeepsShieldDown);
        _ = Next(choice);
        Assert.True(choice.Attack.KeepsShieldDown);
    }

    [Fact]
    public void Calm_it_goes_from_place_to_place_and_rests_at_each()
    {
        ArcMoveChoice choice = Choice(Attack("Blow", Blow));
        Assert.True(Next(choice, null));
        Double3 goal = Assert.NotNull(choice.Goal);
        Assert.InRange(goal.Length(), (GiantShape.Around / 2) - 1, GiantShape.Around + 1);
        Assert.False(Next(choice, null, ground: goal));
        for (double rested = Tick; rested < GiantShape.Rest - 0.1; rested += Tick)
        {
            Assert.False(Next(choice, null, ground: goal));
        }

        Run(choice, 0.3, null, ground: goal);
        Assert.NotNull(choice.Goal);
        Assert.NotEqual(goal, choice.Goal);
    }

    [Fact]
    public void An_attack_it_began_on_its_way_goes_on_once_it_is_there()
    {
        ArcMoveChoice choice = Choice(new ArcMove("Both", [Always(1)], []) { Trip = Trip(), Attack = new ArcMoveAttack(Beam) }, Attack("Blow", Blow, Always(0.9)));
        Assert.True(Next(choice));
        Double3 goal = Assert.NotNull(choice.Goal);
        _facts.States[Beam] = ArcAttackState.Runs;
        Assert.True(Next(choice));
        for (int step = 0; step < 30; step++)
        {
            Assert.False(Next(choice, goal));
            Assert.Equal("Both", choice.Doing);
            Assert.Null(choice.Attack.CapabilityId);
        }

        _facts.States[Beam] = ArcAttackState.Unusable;
        _ = Next(choice, goal);
        Assert.NotEqual(goal, choice.Goal);
    }

    [Fact]
    public void Where_it_cannot_go_anywhere_it_still_attacks()
    {
        ArcMoveChoice choice = Choice(new ArcMove("Trip", [Always(1)], []) { Trip = Trip() }, Attack("Blow", Blow, Always(0.5)));
        Assert.False(Next(choice, new Vector3D(3000, 0, 0), stays: true));
        Assert.Equal("Blow", choice.Doing);
    }

    [Fact]
    public void Many_places_on_a_map_take_it_a_few_steps_to_look_through()
    {
        ArcMoveChoice choice = Choice(new OpenGround(), Attack("Blow", Blow));
        int steps = 1;
        for (; !Next(choice, null); steps++)
        {
            Assert.Null(choice.Goal);
            Assert.InRange(steps, 0, 10);
        }

        Assert.InRange(steps, 2, 10);
        Assert.InRange(Assert.NotNull(choice.Goal).Length(), (GiantShape.Around / 2) - 1, GiantShape.Around + 1);
    }

    private static ArcMoveScore Always(double score) => new(ArcMoveMeasure.Always, GiantShape.Always(score));

    private static ArcMoveScore By(ArcMoveMeasure measure, params (double At, double Score)[] keys) =>
        new(measure, [.. keys.Select(static key => new FloatCurveKey((float)key.At, (float)key.Score, CurveInterpolation.Linear, 0, 0))]);

    private static ArcMove Attack(string name, int capability, params ArcMoveScore[] scores) => new(name, scores, []) { Attack = new ArcMoveAttack(capability) };

    private static ArcTrip Trip() => new(500, 100, GiantShape.Ring(ArcPlaceOf.Self, 2000, 3000));

    private ArcMoveChoice Choice(params ArcMove[] combat) => Choice(null, combat);

    private ArcMoveChoice Choice(IGroundPaths? paths, params ArcMove[] combat)
    {
        ArcWalker walker = GiantShape.Choosing(combat);
        IArcTreader body = Assert.IsType<IArcTreader>(ArcWalking.RigOf((ArcWalkingProfile)ShippedContent.Value.ArcProfiles[Arcs.Queen].Movement!, walker, null, null), exactMatch: false);
        body.Place(default, 0);
        return new ArcMoveChoice(walker.Moves!, new ArcTripPlaces(new SightLines(null, null), paths, new Random(1)), body) { Facts = _facts };
    }

    private void Run(ArcMoveChoice choice, double seconds, Vector3D? target, Double3 ground = default, Double3? ahead = null)
    {
        for (double ran = 0; ran < seconds; ran += Tick)
        {
            _ = Next(choice, target, ground, ahead);
        }
    }

    private void Run(ArcMoveChoice choice, double seconds) => Run(choice, seconds, new Vector3D(3000, 0, 0));

    private bool Next(ArcMoveChoice choice) => Next(choice, new Vector3D(3000, 0, 0));

    private bool Next(ArcMoveChoice choice, Double3 ground) => Next(choice, new Vector3D(3000, 0, 0), ground);

    // One step on: in combat with a target in sight, or calm without one.
    private bool Next(ArcMoveChoice choice, Vector3D? target, Double3 ground = default, Double3? ahead = null, int legs = 6, bool sees = true, bool stays = false)
    {
        _now += Tick;
        ArcPerception perception = target is { } seen
            ? new ArcPerception(ArcAiState.Combat, Target, seen, sees, seen, _now, null, false) { LastSeenTime = _now, LastSeenVelocity = default(Vector3D) }
            : ArcPerception.None;
        ArcPlaceSeeker seeker = new(ground, ground, ahead ?? new Double3(1, 0, 0), default, target is { } place ? Double3.From(place) : null, default);
        return choice.Next(_now, perception, new ArcMoveState(legs, false) { Seeker = seeker, Stays = stays });
    }

    /// <summary>A map that is level ground everywhere.</summary>
    private sealed class OpenGround : IGroundPaths
    {
        public IReadOnlyList<Vector3D> Find(Vector3D from, Vector3D to) => [from, to];

        public Vector3D? Nearest(Vector3D point, double maxDistance) => point;

        public Vector3D? Start(Vector3D near, IReadOnlyList<Vector3D> places, double maxDistance) => null;

        public GroundSpot? Spot(Vector3D point, double maxDistance, int? piece) => new GroundSpot(point, 0);
    }

    /// <summary>A raid in which every attack is ready until a test says otherwise.</summary>
    private sealed class Facts : IArcMoveFacts
    {
        public Dictionary<int, ArcAttackState> States { get; } = [];

        public bool Guarded => false;

        public double TouchedAt => double.NegativeInfinity;

        public bool Clear { get; set; }

        public int Crowd(ulong target) => 0;

        public bool ClearTo(ulong target) => Clear;

        public ArcAttackState StateOf(int capabilityId) => States.GetValueOrDefault(capabilityId, ArcAttackState.Ready);
    }
}
