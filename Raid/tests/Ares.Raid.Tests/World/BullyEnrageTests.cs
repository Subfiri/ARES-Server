using Ares.Raid.World.Enemies.Abilities;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.Tests.World;

public sealed class BullyEnrageTests
{
    [Fact]
    public void Non_head_part_break_does_not_enrage()
    {
        BullyEnrageState state = new();

        Assert.False(state.OnPartBroken(38, 10.0));
        Assert.Equal(BullyEnragePhase.Calm, state.Phase);
        Assert.False(state.IsEnraged);
        Assert.Null(state.EnragedAt);
    }

    [Fact]
    public void Head_break_enrages_once_and_emits_capped_fire_patches()
    {
        BullyEnrageState state = new();

        Assert.True(state.OnPartBroken(BullyEnrage.EnragePartId, 10.0));
        Assert.False(state.OnPartBroken(BullyEnrage.EnragePartId, 11.0));
        Assert.Equal(BullyEnragePhase.Enraged, state.Phase);
        Assert.True(state.IsEnraged);
        Assert.Equal(10.0, state.EnragedAt);

        List<BullyFirePatchEvent> emitted = [];
        for (int step = 0; step < 20; step++)
        {
            double now = 10.0 + (step * BullyEnrage.FirePatchBurnInterval);
            Assert.False(state.Advance(now, dead: false, out IReadOnlyList<BullyFirePatchEvent> patches));
            emitted.AddRange(patches);
        }

        Assert.Equal(BullyEnrage.FirePatchMaxFlames, emitted.Count);
        Assert.All(emitted, patch => Assert.Equal(BullyEnrage.FirePatchSeconds, patch.EndsAt - patch.SpawnedAt, 6));
    }

    [Fact]
    public void Self_destruct_winds_up_for_three_seconds_and_explodes_once()
    {
        BullyEnrageState state = new();
        Assert.False(state.StartSelfDestruct(5.0));

        Assert.True(state.OnPartBroken(BullyEnrage.EnragePartId, 10.0));
        Assert.True(state.StartSelfDestruct(10.0));
        Assert.Equal(BullyEnragePhase.SelfDestructWindingUp, state.Phase);

        Assert.False(state.Advance(12.9, dead: false, out _));
        Assert.Equal(BullyEnragePhase.SelfDestructWindingUp, state.Phase);

        Assert.True(state.Advance(13.0, dead: false, out _));
        Assert.Equal(BullyEnragePhase.Exploded, state.Phase);

        Assert.False(state.Advance(14.0, dead: false, out _));
        Assert.Equal(BullyEnragePhase.Exploded, state.Phase);
    }

    [Fact]
    public void Death_during_self_destruct_wind_up_cancels_explosion()
    {
        BullyEnrageState state = new();
        Assert.True(state.OnPartBroken(BullyEnrage.EnragePartId, 10.0));
        Assert.True(state.StartSelfDestruct(10.0));

        Assert.False(state.Advance(11.0, dead: true, out _));
        Assert.Equal(BullyEnragePhase.Stopped, state.Phase);
        Assert.False(state.Advance(20.0, dead: true, out _));
    }

    [Fact]
    public void Constants_match_extracted_tarragon_values()
    {
        Assert.Equal(20, BullyEnrage.EnragePartId);
        Assert.Equal(1, BullyEnrage.EnragedEmotionalState);
        Assert.Equal(8, BullyEnrage.FirePatchMaxFlames);
        Assert.Equal(6.0, BullyEnrage.FirePatchSeconds);
        Assert.Equal(0.5, BullyEnrage.FirePatchBurnInterval);
        Assert.Equal(400.0, BullyEnrage.FirePatchMinThrowSpeed);
        Assert.Equal(2000.0, BullyEnrage.FirePatchMaxThrowSpeed);
        Assert.Equal(75.0, BullyEnrage.FirePatchMinPitchDegrees);
        Assert.Equal(85.0, BullyEnrage.FirePatchMaxPitchDegrees);
        Assert.Equal(500.0, BullyEnrage.ProximityBurnRadius);
        Assert.Equal(1.125, BullyEnrage.ProximityBurnDamage);
        Assert.Equal(3.0, BullyEnrage.SelfDestructWindUpSeconds);
        Assert.Equal(2500.0, BullyEnrage.SelfDestructRadius);
        Assert.Equal(85.0, BullyEnrage.SelfDestructDamage);
        Assert.Equal(150.0, BullyEnrage.SelfDestructRaisedBy);
        Assert.Equal(990000.0, BullyEnrage.SelfDestructShockwaveForce);
        Assert.Equal(5.0, BullyEnrage.SelfDestructLaunchCharactersForce);
        Assert.Equal(5.0, BullyEnrage.SelfDestructDirectionMultiplier);
    }
}
