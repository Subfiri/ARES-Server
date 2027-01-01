using Ares.Raid.World.Onboarding;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World.Onboarding;

/// <summary>What the raider on the roof does once somebody woke them (<see cref="RoofRaider"/>).</summary>
public sealed class RoofRaiderTests
{
    private const long Player = 42;
    private const double Woken = 10;

    private static readonly RooftopRaider s_design = new("", "", RooftopRaiderClasses.Blueprint, default, default, [], 50, "", 15, 0.85, 3, 3.2, 12, 3.3, 66);

    [Fact]
    public void They_shoot_a_few_seconds_after_they_woke_and_then_every_second()
    {
        RoofRaider raider = new(s_design, 1, 1);
        Assert.False(raider.Ready(1000));

        raider.Wake(Player, Woken);
        raider.Wake(43, Woken + 1);
        Assert.Equal(Player, raider.Target);
        Assert.False(raider.Ready(Woken + 3.1));
        Assert.True(raider.Ready(Woken + 3.2));

        _ = raider.Shoot(Woken + 3.2);
        Assert.Equal(1, raider.Shots);
        Assert.False(raider.Ready(Woken + 4.1));
        Assert.True(raider.Ready(Woken + 4.3));
    }

    [Fact]
    public void Most_shots_hit_until_three_have()
    {
        int first = 0;
        for (int seed = 0; seed < 1000; seed++)
        {
            RoofRaider raider = new(s_design, 1, seed);
            raider.Wake(Player, 0);
            first += raider.Shoot(4) ? 1 : 0;
            for (int shot = 0; shot < 50; shot++)
            {
                _ = raider.Shoot(5 + shot);
            }

            Assert.Equal((51, 3), (raider.Shots, raider.Landed));
        }

        Assert.InRange(first, 800, 900);
    }

    [Fact]
    public void The_scene_ends_their_shooting_and_then_them()
    {
        RoofRaider raider = new(s_design, 1, 1);
        raider.Wake(Player, Woken);

        raider.Advance(Woken + 11.9);
        Assert.True(raider.Ready(Woken + 11.9));
        Assert.False(raider.Ready(Woken + 12));
        raider.Advance(Woken + 15.2);
        Assert.False(raider.Dead);
        raider.Advance(Woken + 15.3);
        Assert.True(raider.Dead);
        Assert.Empty(raider.Taken);

        raider.Hurt(Player, Shot(100), Woken + 16);
        Assert.Empty(raider.Taken);
    }

    [Fact]
    public void A_shot_wakes_them_and_enough_of_them_kill()
    {
        RoofRaider raider = new(s_design, 1, 1);
        raider.Advance(1000);
        raider.Hurt(Player, Shot(20), Woken);
        Assert.Equal((Woken, Player, 30.0), (raider.WokenAt, raider.Target, raider.Health));
        raider.Hurt(Player, Shot(0), Woken + 1);
        raider.Hurt(Player, Shot(20), Woken + 1);
        Assert.False(raider.Dead);
        raider.Hurt(Player, Shot(20), Woken + 2);

        Assert.True(raider.Dead);
        Assert.False(raider.Ready(Woken + 5));
        Assert.Equal([(50, 30), (30, 10), (10, 0)], raider.Taken.Select(hit => (hit.Before, hit.After)));
    }

    [Fact]
    public void A_single_shot_that_is_strong_enough_kills()
    {
        RoofRaider raider = new(s_design, 1, 1);
        raider.Hurt(Player, Shot(60), Woken);

        Assert.Equal((true, 0), (raider.Dead, raider.Health));
        Assert.False(raider.Ready(Woken + 5));
    }

    [Fact]
    public void Any_hit_during_the_scene_kills()
    {
        RoofRaider raider = new(s_design, 1, 1);
        raider.Wake(Player, Woken);
        raider.Hurt(Player, Shot(1), Woken + 12.5);

        Assert.True(raider.Dead);
        Assert.Equal(0, Assert.Single(raider.Taken).After);
    }

    private static RoofRaiderHit Shot(double damage) => new(7, damage, default, default, default);
}
