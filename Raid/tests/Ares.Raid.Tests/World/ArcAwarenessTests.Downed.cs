using Ares.Raid.World.Enemies;
using Ares.Raid.World.Sight;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests.World;

/// <content>Players who go down: in a raid of players against players and ARCs, and in one against the ARCs only.</content>
public sealed partial class ArcAwarenessTests
{
    private const double Crawl = 95;

    private static readonly Vector3D s_ahead = new(1000, 0, 0);

    [Theory]
    [InlineData(Crawl)]
    [InlineData(0)]
    public void A_target_that_goes_down_ends_the_fight_at_once_but_keeps_it_alert_for_about_40_seconds(double speed)
    {
        ArcAwareness wasp = Fighting(Still(s_ahead));

        List<(double Time, int Alertness, ulong Target, int Awareness)> after = [];
        for (int step = 1; step * Look <= 70; step++)
        {
            double time = step * Look;
            wasp.Look(s_wasp, [Downed(speed, time)], null, 1 + time);
            after.Add((time, wasp.Alertness, wasp.Target, wasp.Awareness));
        }

        Assert.DoesNotContain(after, look => look.Alertness == ArcAiState.Combat);
        Assert.All(after.Where(look => look.Time <= 19), look => Assert.Equal((ArcAiState.Alert, Player, ArcAiState.FullAwareness), (look.Alertness, look.Target, look.Awareness)));
        Assert.Contains(after, look => look is { Alertness: ArcAiState.Alert, Awareness: > 0 and < ArcAiState.FullAwareness });
        Assert.InRange(after.First(look => look.Alertness == ArcAiState.Idle).Time, 38, 42);

        // However long they crawl on right in front of it, it does not notice them again.
        Assert.All(after.Where(look => look.Time > 45), look => Assert.Equal((ArcAiState.Idle, 0UL, 0), (look.Alertness, look.Target, look.Awareness)));
    }

    [Fact]
    public void A_target_that_dies_or_is_hidden_is_forgotten_at_once()
    {
        foreach (bool hunted in (bool[])[false, true])
        {
            foreach (ArcSensedPlayer gone in (ArcSensedPlayer[])
                [Downed(Crawl) with { Status = PlayerStateStatus.Dead, HuntedDowned = hunted }, Downed(Crawl) with { Covered = true, HuntedDowned = hunted }])
            {
                ArcAwareness wasp = Fighting(Still(s_ahead));
                wasp.Look(s_wasp, [Downed(Crawl) with { HuntedDowned = hunted }], null, 1 + Look);
                wasp.Look(s_wasp, [gone], null, 1 + (2 * Look));
                Assert.Equal((ArcAiState.Idle, 0UL, 0), (wasp.Alertness, wasp.Target, wasp.Awareness));
                Assert.Null(wasp.Perception.LastKnownLocation);
            }
        }
    }

    [Fact]
    public void Against_the_arcs_only_it_fights_on_while_a_downed_player_crawls_and_stops_once_they_lie_still()
    {
        ArcAwareness wasp = Fighting(Still(s_ahead));
        (_, double? combat) = Watch(wasp, time => Downed(Crawl, time) with { HuntedDowned = true }, 15, start: 1);
        Assert.Equal(Look, combat!.Value, 1e-9);
        Assert.Equal((ArcAiState.Combat, Player, true), (wasp.Alertness, wasp.Target, wasp.Perception.TargetVisible));

        // The average of their speed falls below what counts as moving within some seconds.
        double? ended = null;
        double? idle = null;
        for (int step = 1; step * Look <= 60; step++)
        {
            wasp.Look(s_wasp, [Downed(0) with { HuntedDowned = true }], null, 16 + (step * Look));
            ended ??= wasp.Alertness < ArcAiState.Combat ? step * Look : null;
            idle ??= wasp.Alertness == ArcAiState.Idle ? step * Look : null;
        }

        Assert.InRange(ended!.Value, 2, 6);
        Assert.InRange(idle!.Value, 35, 50);

        // Crawling on, they are noticed again.
        (_, double? again) = Watch(wasp, time => Downed(Crawl, time) with { HuntedDowned = true }, 30, start: 76);
        Assert.InRange(again!.Value, 2, 25);
    }

    [Fact]
    public void Against_the_arcs_only_an_upright_player_it_identified_comes_before_a_nearer_downed_one()
    {
        ArcAwareness wasp = Fighting(Still(s_ahead));
        ArcSensedPlayer upright = Still(new Vector3D(2500, 300, 0)) with { Target = Other };
        ArcSensedPlayer downed = Downed(Crawl) with { HuntedDowned = true };
        wasp.Look(s_wasp, [downed, upright], null, 1 + Look);
        Assert.Equal((ArcAiState.Combat, Player), (wasp.Alertness, wasp.Target));

        wasp.Provoke(Other, upright.Location, s_wasp, 1.15);
        for (int step = 2; step <= 40; step++)
        {
            wasp.Look(s_wasp, [downed, upright], null, 1 + (step * Look));
            Assert.Equal((ArcAiState.Combat, Other), (wasp.Alertness, wasp.Target));
        }

        // Alone again, the downed one is all that is left.
        wasp.Look(s_wasp, [downed], null, 5.1);
        wasp.Look(s_wasp, [downed], null, 5.7);
        Assert.Equal((ArcAiState.Combat, Player), (wasp.Alertness, wasp.Target));
    }

    [Fact]
    public void An_upright_player_it_becomes_aware_of_takes_over_from_a_downed_one()
    {
        ArcAwareness wasp = Fighting(Still(s_ahead));
        ArcSensedPlayer upright = Still(new Vector3D(1400, 0, 0)) with { Target = Other };
        double? taken = null;
        double? combat = null;
        for (int step = 1; step * Look <= 10; step++)
        {
            wasp.Look(s_wasp, [Downed(Crawl), upright], null, 1 + (step * Look));
            taken ??= wasp.Target == Other ? step * Look : null;
            combat ??= wasp.Alertness == ArcAiState.Combat ? step * Look : null;
        }

        Assert.InRange(taken!.Value, Look, 2);
        Assert.InRange(combat!.Value, 5, 7);
    }

    [Fact]
    public void A_revived_player_is_a_target_like_any_other_once_it_sees_them()
    {
        ArcAwareness wasp = Fighting(Still(s_ahead));
        Watch(wasp, time => Downed(Crawl, time), 10, start: 1);
        Assert.Equal(ArcAiState.Alert, wasp.Alertness);

        // Up again behind a wall, they are not identified by what it knew of them before.
        SightLines wall = new(Wall(), null);
        Vector3D hidden = new(3000, 0, 0);
        Assert.Null(Watch(wasp, _ => Still(hidden), 5, wall, 11).Combat);

        // In sight they are, as usual.
        Assert.InRange(Watch(wasp, _ => Still(s_ahead), 10, start: 16).Combat!.Value, 3, 7);
    }

    [Fact]
    public void A_downed_player_neither_draws_it_into_combat_with_what_they_left_behind_nor_is_passed_on_to_its_group()
    {
        ArcAwareness wasp = Fighting(Still(s_ahead));
        wasp.Look(s_wasp, [Downed(0)], null, 1.1);
        Assert.Null(wasp.Share(2.5));

        // Something they threw before goes off at it.
        wasp.Provoke(Player, s_ahead, s_wasp, 2.6);
        Assert.Equal(ArcAiState.Alert, wasp.Alertness);
        wasp.Look(s_wasp, [Downed(0)], null, 2.7);
        Assert.Equal((ArcAiState.Alert, Player), (wasp.Alertness, wasp.Target));
    }

    // In combat with a player a second after it was hit by them.
    private static ArcAwareness Fighting(ArcSensedPlayer player)
    {
        ArcAwareness wasp = new(Profile);
        wasp.Provoke(player.Target, player.Location, s_wasp, 0);
        Watch(wasp, _ => player, 1);
        Assert.Equal((ArcAiState.Combat, player.Target), (wasp.Alertness, wasp.Target));
        return wasp;
    }

    // Down ahead of it, crawling about there at a speed since a time ago.
    private static ArcSensedPlayer Downed(double speed, double seconds = 0) =>
        Moving(s_ahead with { Y = speed * Math.Min(seconds, 2) }, new Vector3D(0, speed, 0), LocoMode.Still) with { Stance = CharacterStance.Dbno, Status = PlayerStateStatus.Dbno };
}
