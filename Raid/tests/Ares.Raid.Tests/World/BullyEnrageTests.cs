using Ares.Common.GameData;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

public sealed class BullyEnrageTests
{
    private static ArcExplosion SelfDestructExplosion() => new(
        CapabilityId: 6,
        Name: "SelfDestruct",
        PartIds: [0],
        RequiredIntactness: 1,
        RequireTargetToStart: false,
        StateMachineClass: "/Game/Pioneer/Enemies/Tarragon/Capabilities/SelfDestruct/CSM_Tarragon_SelfDestruct.CSM_Tarragon_SelfDestruct_C",
        WindUpSeconds: 3,
        WindDownSeconds: 2,
        AbilityClass: "/Game/Pioneer/Enemies/Tarragon/Capabilities/SelfDestruct/GA_Tarragon_SelfDestruct.GA_Tarragon_SelfDestruct_C",
        TimerSeconds: 0,
        DamageEffect: "/Game/Pioneer/Enemies/Shared/Capabilities/SelfDestruct/GE_Shared_Shockwave_Damage.GE_Shared_Shockwave_Damage_C",
        Damage: [new ArcAttackDamage(0, 85)],
        Area: new BlastArea("", 2500, [], Occluded: true),
        DestroyedPartIds: [0],
        ReadySeconds: 0)
    {
        RaisedBy = 150,
    };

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
    public void Head_break_enrages_once_and_emits_one_fire_patch_with_max_flames()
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

        BullyFirePatchEvent patch = Assert.Single(emitted);
        Assert.Equal(BullyEnrage.FirePatchMaxFlames, patch.MaxFlames);
        Assert.Equal(BullyEnrage.FirePatchSeconds, patch.EndsAt - patch.SpawnedAt, 6);
    }

    [Fact]
    public void Self_destruct_winds_up_for_three_seconds_and_explodes_once()
    {
        ArcExplosion explosion = SelfDestructExplosion();
        BullyEnrageState state = new();
        Assert.False(state.StartSelfDestruct(5.0, explosion));

        Assert.True(state.OnPartBroken(BullyEnrage.EnragePartId, 10.0));
        Assert.True(state.StartSelfDestruct(10.0, explosion));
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
        Assert.True(state.StartSelfDestruct(10.0, SelfDestructExplosion()));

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
    }
}
