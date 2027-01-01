using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.Tests.World;

/// <summary>The body of the Queen and the Matriarch that forces move, on level ground.</summary>
public sealed class GiantBodyTests
{
    private const double Tick = 1.0 / 30;

    public static TheoryData<string> Giants => [nameof(Arcs.Queen), nameof(Arcs.Matriarch)];

    [Theory]
    [MemberData(nameof(Giants))]
    public void It_goes_as_fast_as_told_and_swings_past_where_it_stops(string name)
    {
        IArcRig body = Body(name);
        Run(body, 15, () => new ArcStrideOrder(body.Location + new Double3(3000, 0, 0), 1000, 30000, null));
        Assert.InRange(body.Velocity.X, 850, 1050);

        // It is too heavy to stop at once: it swings on, and back again.
        double stopped = body.Location.X;
        (double farthest, double back) = (stopped, double.PositiveInfinity);
        Run(body, 15, static () => ArcStrideOrder.Stand(), () =>
        {
            farthest = Math.Max(farthest, body.Location.X);
            back = farthest > stopped + 100 ? Math.Min(back, body.Location.X) : back;
        });
        Assert.InRange(farthest - stopped, 200, 700);
        Assert.InRange(back - stopped, -300, -20);
        Assert.InRange(body.Location.X - stopped, -60, 60);
        Assert.InRange(body.Velocity.Length(), 0, 30);
    }

    [Theory]
    [MemberData(nameof(Giants))]
    public void Without_strength_it_drops_onto_its_legs_and_gets_up_again(string name)
    {
        IArcRig body = Body(name);
        Run(body, 5, static () => ArcStrideOrder.Stand());
        double stood = body.Location.Z;
        Run(body, 2, static () => ArcStrideOrder.Stand() with { Weak = true });
        double dropped = body.Location.Z;
        Assert.InRange(dropped, 150, stood - 150);
        Run(body, 3, static () => ArcStrideOrder.Stand() with { Weak = true });
        Assert.InRange(body.Location.Z, dropped - 30, dropped + 30);
        Run(body, 5, static () => ArcStrideOrder.Stand());
        Assert.InRange(body.Location.Z, stood - 100, stood + 100);
    }

    [Theory]
    [MemberData(nameof(Giants))]
    public void It_limps_on_without_one_leg_and_stands_on_three_of_a_side(string name)
    {
        IArcRig body = Body(name);
        int[] side = [.. Enumerable.Range(0, body.Legs.Count).Where(leg => body.Legs[leg].Rest.Y < 0)];
        Assert.Equal(3, side.Length);
        Run(body, 5, static () => ArcStrideOrder.Stand());
        double stood = body.Location.Z;
        Lose(body, side[..1]);
        double from = body.Location.X;
        Run(body, 20, () => new ArcStrideOrder(body.Location + new Double3(3000, 0, 0), 500, 30000, null));
        Assert.InRange(body.Location.X - from, 4000, 11000);
        Assert.InRange(body.Tilt, 0, 25);

        // Each leg carries a third of it.
        Lose(body, side);
        Run(body, 10, static () => ArcStrideOrder.Stand());
        Assert.InRange(body.Location.Z, 0.8 * stood, 1.1 * stood);
        Assert.InRange(body.Tilt, 0, 25);
    }

    [Theory]
    [MemberData(nameof(Giants))]
    public void Dead_it_falls_from_where_it_was_going_and_lies_still(string name)
    {
        IArcRig body = Body(name);
        Run(body, 10, () => new ArcStrideOrder(body.Location + new Double3(3000, 0, 0), 1000, 30000, null));
        double from = body.Location.X;
        (int steps, double before, double fastest) = (0, body.Location.Z, 0);
        for (; steps < 30 * 20 && !body.AtRest; steps++)
        {
            body.Fall(Tick);
            fastest = Math.Max(fastest, before - body.Location.Z);
            before = body.Location.Z;
        }

        Assert.InRange(steps * Tick, 0.5, 15);
        Assert.InRange(body.Location.X - from, 100, 3000);
        double belly = ((ArcWalkingProfile)ShippedContent.Value.ArcProfiles[Arcs.Find(name)!].Movement!).Belly;
        Assert.InRange(body.Location.Z, belly - 5, belly + 5);
        Assert.InRange(body.Tilt, 0, 5);

        // It falls as fast as anything does, not at once.
        Assert.InRange(fastest / Tick, 300, 1500);
    }

    private static void Lose(IArcRig body, int[] legs)
    {
        int[] gone = [.. legs.SelectMany(leg => new[] { body.Legs[leg].UpperPartId, body.Legs[leg].LowerPartId })];
        body.Break(part => !gone.Contains(part));
    }

    private static void Run(IArcRig body, double seconds, Func<ArcStrideOrder> order, Action? after = null)
    {
        for (int step = 0; step < seconds / Tick; step++)
        {
            body.Step(Tick, order());
            after?.Invoke();
        }
    }

    private static IArcRig Body(string name)
    {
        ArcClass type = Arcs.Find(name)!;
        ArcWalker walker = TestGameData.Data.ArcWalkers.ByClass[type.Class.Class];
        Assert.SkipWhen(walker.Gait is null, "The game data was extracted before it had how giants walk");
        IArcRig body = ArcWalking.RigOf((ArcWalkingProfile)ShippedContent.Value.ArcProfiles[type].Movement!, walker, null, null);
        body.Place(default, 0);
        return body;
    }
}
