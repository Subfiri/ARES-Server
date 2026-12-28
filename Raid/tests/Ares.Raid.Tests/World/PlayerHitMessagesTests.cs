using Ares.Common.Game.Players;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.Tests.World;

public sealed class PlayerHitMessagesTests
{
    private static readonly NetObjectReference s_causer = new(11);
    private static readonly NetObjectReference s_instigator = new(22);
    private static readonly NetObjectReference s_character = new(33);
    private static readonly NetGameplayTag s_tag = new(19, 8);

    private static PlayerHitReport SampleHit() => new(
        new PlayerDamageOutcome(
            DamageType: ArcDamageType.Blunt,
            RawDamage: 30,
            HealthDamage: 20,
            MitigatedByShield: 10,
            PreviousHealth: 100,
            CurrentHealth: 80,
            FloorClamped: false,
            PreviousShieldHealth: 40,
            CurrentShieldHealth: 30,
            DurabilityLost: 0.5),
        new PlayerHitSource(
            Instigator: 99,
            Arc: 2,
            ProjectileClass: null,
            AttackOrigin: new Vector3D(10, 20, 30),
            ImpactLocation: new Vector3D(110, 20, 30),
            ImpactNormal: new Vector3D(-1, 0, 0),
            DamageTag: s_tag),
        Headshot: true);

    [Fact]
    public void Hit_react_computes_direction_from_origin_to_impact_and_carries_damage_fields()
    {
        PlayerHitReport hit = SampleHit();

        HitReactCall call = PlayerHitMessages.HitReact(hit, s_causer);

        Assert.Equal(HitReactCall.HitNormalOf(new Vector3D(100, 0, 0)), call.HitNormal);
        Assert.Equal(s_causer, call.CausedBy);
        Assert.Equal(20, call.Damage);
        Assert.True(call.IsHeadshot);
        Assert.Equal(s_tag, call.DamageTypeTag);
        Assert.True(call.SkipLocalCauser);
    }

    [Fact]
    public void Damage_taken_copies_outcome_and_source_vectors_as_floats()
    {
        PlayerHitReport hit = SampleHit();

        DamageTakenCall call = PlayerHitMessages.DamageTaken(hit, s_instigator, s_causer);

        Assert.Equal(s_instigator, call.DamageInstigatorActor);
        Assert.Equal(s_causer, call.DamageCauserActor);
        Assert.Equal(30f, call.TotalRawDamageDealt);
        Assert.Equal(20f, call.PhysicalDamageDealt);
        Assert.Equal(ArcDamageType.Blunt, call.DamageType);
        Assert.Equal(80f, call.CurrentHealth);
        Assert.Equal(100f, call.PreviousHealth);
        Assert.Equal(hit.Source.AttackOrigin, call.AttackOrigin);
        Assert.Equal(hit.Source.ImpactLocation, call.ImpactLocation);
        Assert.Equal(hit.Source.ImpactNormal, call.ImpactNormal);
    }

    [Fact]
    public void Heal_react_uses_zero_direction_negative_amount_and_non_headshot()
    {
        HealTick heal = new(7.5, 50, 57.5);

        HitReactCall call = PlayerHitMessages.HealReact(heal, s_character, s_tag);

        Assert.Equal(default, call.HitNormal);
        Assert.Equal(s_character, call.CausedBy);
        Assert.Equal(-7.5f, call.Damage);
        Assert.False(call.IsHeadshot);
        Assert.Equal(s_tag, call.DamageTypeTag);
        Assert.True(call.SkipLocalCauser);
    }

    [Fact]
    public void Heal_taken_uses_character_as_instigator_and_causer_with_negative_blunt_damage()
    {
        HealTick heal = new(7.5, 50, 57.5);

        DamageTakenCall call = PlayerHitMessages.HealTaken(heal, s_character);

        Assert.Equal(s_character, call.DamageInstigatorActor);
        Assert.Equal(s_character, call.DamageCauserActor);
        Assert.Equal(-7.5f, call.TotalRawDamageDealt);
        Assert.Equal(-7.5f, call.PhysicalDamageDealt);
        Assert.Equal(ArcDamageType.Blunt, call.DamageType);
        Assert.Equal(57.5f, call.CurrentHealth);
        Assert.Equal(50f, call.PreviousHealth);
        Assert.Equal(default, call.AttackOrigin);
        Assert.Equal(default, call.ImpactLocation);
        Assert.Equal(default, call.ImpactNormal);
    }

    [Theory]
    [InlineData(100, 0.2f)]
    [InlineData(0, 0f)]
    [InlineData(-50, 0f)]
    public void Cue_normalizes_magnitude_by_max_health_and_guards_non_positive_max_health(double maxHealth, float expectedMagnitude)
    {
        PlayerHitReport hit = SampleHit();

        GameplayCueExecutedCall call = PlayerHitMessages.Cue(hit, s_instigator, maxHealth);

        Assert.Equal(s_tag, call.CueTag);
        Assert.Equal(expectedMagnitude, call.Parameters.NormalizedMagnitude);
        Assert.Equal(hit.Source.ImpactLocation, call.Parameters.Location);
        Assert.Equal(s_instigator, call.Parameters.Instigator);
        Assert.Equal([0], call.Parameters.AffectedPartIds);
    }
}
