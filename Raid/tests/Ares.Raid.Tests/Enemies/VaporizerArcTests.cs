using Ares.Structs.Game.Enemies;
using VaporizerArc = Ares.Raid.World.Enemies.VaporizerArc;

namespace Ares.Raid.Tests.Enemies;

/// <summary>Focused tests verifying <see cref="VaporizerArc"/> exposes decoded <c>C_HeavyDrone_Laser</c> and <c>DA_HeavyDroneLaser_AI</c> values.</summary>
public sealed class VaporizerArcTests
{
    [Fact]
    public void Vaporizer_arc_exposes_decoded_cdo_hover_and_cooldown_values()
    {
        Assert.True(VaporizerArc.HasDecodedAiTemplate);
        Assert.NotNull(VaporizerArc.Definition.AiTemplate);
        Assert.Equal(1639912088, VaporizerArc.Definition.EnemyTypeId);
        Assert.Equal(25, VaporizerArc.Cdo.SpawnBudgetCost);
        Assert.Equal(60, VaporizerArc.Cdo.ThreatLevel);
        Assert.Equal(250, VaporizerArc.Cdo.AgentRadius);
        Assert.Equal(500, VaporizerArc.Cdo.AgentHeight);
        Assert.Equal(1.0, VaporizerArc.AttackCooldownSeconds);
        Assert.Equal(0.85, VaporizerArc.HoverMovement.WindForceMultiplier);
        Assert.Equal(0.95, VaporizerArc.HoverMovement.BrokenThrusterFastMultiplier);
        Assert.Equal(0.9, VaporizerArc.HoverMovement.BrokenThrusterVeryFastMultiplier);
    }

    [Fact]
    public void Vaporizer_arc_exposes_three_laser_abilities_and_damage_effects()
    {
        Assert.Equal("ULaserAbility", VaporizerArc.TrackingLaser.AbilityScript);
        Assert.Equal(8.0, VaporizerArc.TrackingLaser.LaserRadius);
        Assert.NotNull(VaporizerArc.TrackingLaser.Chase);
        Assert.Equal(18000.0, VaporizerArc.TrackingLaser.Chase.MaxCapabilityTraceLength);
        Assert.Equal(2, VaporizerArc.LaserDamageEffect.DamageAmount);

        Assert.Equal("Procedural", VaporizerArc.FocusedBeamLaser.ActivationPattern);
        Assert.Equal(8, VaporizerArc.FocusedBeamLaser.NumberOfActivations);
        Assert.Equal(0.3, VaporizerArc.FocusedBeamLaser.TimeBetweenActivations);
        Assert.Equal(10, VaporizerArc.FocusBeamDamageEffect.DamageAmount);

        Assert.Equal("UMultiTargetLaserAbility", VaporizerArc.DeadEyeLaser.AbilityScript);
        Assert.Equal(9, VaporizerArc.DeadEyeLaser.MaxNumTargets);
        Assert.Equal(40, VaporizerArc.DeadEyeDamageEffect.DamageAmount);
    }

    [Fact]
    public void Vaporizer_arc_resolves_sockets_and_health_rules()
    {
        VaporizerSocketSpec? muzzle = VaporizerArc.TryGetSocket("Muzzle");
        Assert.NotNull(muzzle);
        Assert.Equal("WeaponBarrel", muzzle.Bone);
        Assert.Null(VaporizerArc.TryGetSocket("MissingSocket"));

        Assert.Equal(13, VaporizerArc.Sockets.Length);
        Assert.Equal(1500, VaporizerArc.TryGetHealthRule("Part.Decorator.ID.Frame"));
        Assert.Equal(1340, VaporizerArc.TryGetHealthRule("Part.Decorator.Group.Critical"));
        Assert.Null(VaporizerArc.TryGetHealthRule("Part.Decorator.ID.Unknown"));

        Assert.Equal(0.5, VaporizerArc.SalvagePart.Weight);
        Assert.Equal(3, VaporizerArc.SalvagePart.MaxStackCount);
    }
}
