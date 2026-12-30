using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Sight;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests.World.Navigation;

public sealed class SmokeSightBlockerTests
{
    [Fact]
    public void SightVolume_blocks_segments_crossing_starting_or_ending_inside_sphere()
    {
        SightVolume smoke = new(new Vector3D(500, 0, 100), 350);

        Assert.True(smoke.Blocks(new Vector3D(0, 0, 100), new Vector3D(1000, 0, 100)));
        Assert.True(smoke.Blocks(new Vector3D(500, 0, 100), new Vector3D(1000, 0, 100)));
        Assert.True(smoke.Blocks(new Vector3D(0, 0, 100), new Vector3D(500, 0, 100)));
        Assert.False(smoke.Blocks(new Vector3D(0, 600, 100), new Vector3D(1000, 600, 100)));
        Assert.False(new SightVolume(new Vector3D(500, 0, 100), 0).Blocks(new Vector3D(0, 0, 100), new Vector3D(1000, 0, 100)));
    }

    [Fact]
    public void Smoke_volumes_block_sight_lines_while_active_and_clear_on_expiry()
    {
        SmokeGrenadeVolumes smoke = new();
        SightLines lines = new(collision: null, blockers: null, () => smoke.Active);
        Vector3D eye = new(0, 0, 100);
        Vector3D target = new(1000, 0, 100);

        Assert.Equal(1, lines.Clearness(eye, target, concealmentLength: 0));

        SmokeGrenadeCloud cloud = smoke.Spread(new Vector3D(500, 0, 100), radius: 350, seconds: 20, world: 10);
        Assert.Equal(30, cloud.EndsAt);
        Assert.Single(smoke.Live);
        Assert.Single(smoke.Active);
        Assert.True(smoke.Blocks(eye, target));
        Assert.Equal(0, lines.Clearness(eye, target, concealmentLength: 0));

        smoke.Advance(29.9);
        Assert.Equal(0, lines.Clearness(eye, target, concealmentLength: 0));

        smoke.Advance(30);
        Assert.Empty(smoke.Live);
        Assert.Empty(smoke.Active);
        Assert.False(smoke.Blocks(eye, target));
        Assert.Equal(1, lines.Clearness(eye, target, concealmentLength: 0));
    }

    [Fact]
    public void Arc_loses_sight_through_active_smoke_and_sees_again_after_dissipation()
    {
        SmokeGrenadeVolumes smoke = new();
        SightLines lines = new(collision: null, blockers: null, () => smoke.Active);
        ArcPose wasp = new(new Vector3D(0, 0, 500), default, 0, 0, true);
        ArcSensedPlayer player = new(7, new Vector3D(1500, 0, 0), default, CharacterStance.Stand, false, LocoMode.Sprinting, 0);
        ArcAwareness hidden = new(ArcAiStates.Wasp);

        smoke.Spread(new Vector3D(750, 0, 250), radius: 350, seconds: 20, world: 0);
        for (double time = 0; time <= 5; time += 0.1)
        {
            smoke.Advance(time);
            hidden.Look(wasp, [player], lines, time);
        }

        Assert.Equal(ArcAiState.Idle, hidden.Alertness);
        Assert.Equal(0, hidden.Awareness);

        double? spottedAt = null;
        for (double time = 20; time <= 30; time += 0.1)
        {
            smoke.Advance(time);
            hidden.Look(wasp, [player], lines, time);
            if (hidden.Alertness != ArcAiState.Idle)
            {
                spottedAt = time;
                break;
            }
        }

        Assert.NotNull(spottedAt);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Advance_ignores_non_finite_world_times(double badWorld)
    {
        SmokeGrenadeVolumes smoke = new();
        smoke.Spread(new Vector3D(500, 0, 100), radius: 350, seconds: 20, world: 10);

        smoke.Advance(badWorld);
        Assert.Single(smoke.Live);
        Assert.Single(smoke.Active);
    }
}
