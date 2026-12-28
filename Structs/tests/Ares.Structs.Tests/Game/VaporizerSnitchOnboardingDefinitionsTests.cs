using Ares.Structs.Game.Enemies;

namespace Ares.Structs.Tests.Game;

/// <summary>Focused tests verifying Vaporizer (<c>HeavyDrone_Laser</c>) and Snitch Onboarding (<c>SnitchBot_Onboarding</c>) extracted values.</summary>
public sealed class VaporizerSnitchOnboardingDefinitionsTests
{
    [Fact]
    public void Extraction_counts_match_decoded_exports()
    {
        Assert.Equal(92, VaporizerSnitchOnboardingCatalog.TotalExports);
        Assert.Equal(89, VaporizerSnitchOnboardingCatalog.DecodedExports);
    }

    [Fact]
    public void Vaporizer_matches_verified_identity_balancing_scorch_and_group_table()
    {
        Assert.Equal("/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/C_HeavyDrone_Laser.C_HeavyDrone_Laser_C", VaporizerSnitchOnboardingCatalog.Vaporizer.EnemyTypeClass);
        Assert.Equal(1639912088, VaporizerSnitchOnboardingCatalog.Vaporizer.EnemyTypeId);
        Assert.Equal("Enemy.HeavyDrone.Missile", VaporizerSnitchOnboardingCatalog.Vaporizer.EnemyTag);
        Assert.Equal("UserFacing", VaporizerSnitchOnboardingCatalog.Vaporizer.DevelopmentAvailability);
        Assert.Equal(["Online.Release.1.22"], VaporizerSnitchOnboardingCatalog.Vaporizer.Tags);
        Assert.Equal("Online.Enemy.HeavyDrone_Laser", VaporizerSnitchOnboardingCatalog.Vaporizer.PersistenceIdentifier);
        Assert.Equal(1639912088, VaporizerSnitchOnboardingCatalog.Vaporizer.PersistenceAssetId);
        Assert.Equal("ID_ENEMY_LASERROCKETEER_NAME", VaporizerSnitchOnboardingCatalog.Vaporizer.EnemyNameKey);
        Assert.Equal("C_HeavyDrone_Laser", VaporizerSnitchOnboardingCatalog.Vaporizer.BalancingEntryName);
        Assert.Equal("TargetAnchored", VaporizerSnitchOnboardingCatalog.Vaporizer.PullResistance);
        Assert.True(VaporizerSnitchOnboardingCatalog.Vaporizer.MultiplyForceOnDestroyed);

        Assert.Equal(11, VaporizerSnitchOnboardingCatalog.Vaporizer.AttributeData.Length);
        Assert.Equal(new EnemyPartHealthEntry("Part.Decorator.ID.Frame", 1500), VaporizerSnitchOnboardingCatalog.Vaporizer.AttributeData[0]);
        Assert.Equal(new EnemyPartHealthEntry("Part.Decorator.Group.Critical", 1340), VaporizerSnitchOnboardingCatalog.Vaporizer.AttributeData[10]);

        EnemyDamageEntry laserDamage = Assert.Single(VaporizerSnitchOnboardingCatalog.Vaporizer.DamageData);
        Assert.Equal("Part.Decorator.ID.Weapon.Laser", laserDamage.QueryName);
        Assert.Equal("Thermal", laserDamage.DamageType);
        Assert.Equal(2, laserDamage.Damage);

        Assert.Equal(2, VaporizerSnitchOnboardingCatalog.Vaporizer.ForceData.Length);
        Assert.Equal(new EnemyForceRow("ForceCollector.BaseMultiplier", 18, 13, 9.5, 7, 5), VaporizerSnitchOnboardingCatalog.Vaporizer.ForceData[0]);
        Assert.Equal(2, VaporizerSnitchOnboardingCatalog.Vaporizer.ForceDataConstants.Length);
        Assert.Equal(2, VaporizerSnitchOnboardingCatalog.Vaporizer.ForceDataGrabs.Length);
        EnemyForceRow destroyedForce = Assert.Single(VaporizerSnitchOnboardingCatalog.Vaporizer.ForceDataDestroyed);
        Assert.Equal("ForceCollector.DestroyedBaseMultiplier", destroyedForce.QueryName);
        Assert.Equal(28, destroyedForce.VerySmall);

        ScorchDamageEffectSpec scorch = VaporizerSnitchOnboardingCatalog.Vaporizer.ScorchDamageEffect;
        Assert.Equal("HasDuration", scorch.DurationPolicy);
        Assert.Equal(1.5, scorch.DurationSeconds);
        Assert.Equal(0.1, scorch.PeriodSeconds);
        Assert.False(scorch.ExecutePeriodicEffectOnApplication);
        Assert.Equal(0.75, scorch.FireDamageOverride);
        Assert.Equal("AggregateByTarget", scorch.StackingType);
        Assert.Equal(1, scorch.StackLimitCount);
        Assert.Equal("NeverReset", scorch.StackPeriodResetPolicy);
        Assert.Equal(["Status.Burning"], scorch.GrantedTags);
        Assert.Equal(["GameplayCue.StatusEffect.Burning"], scorch.GameplayCueTags);

        Assert.Equal(["Ability.Laser.Cooldown"], VaporizerSnitchOnboardingCatalog.Vaporizer.AttackCooldownGrantedTags);
        Assert.Equal("EnemyTable.StaticWorld.MissileHeavyGroup", VaporizerSnitchOnboardingCatalog.Vaporizer.WorldEncounterGroupTable.IdentifierTag);
        Assert.Equal(2, VaporizerSnitchOnboardingCatalog.Vaporizer.WorldEncounterGroupTable.Groups.Length);
        Assert.Equal(3, VaporizerSnitchOnboardingCatalog.Vaporizer.WorldEncounterGroupTable.Groups[0].Kinds.Length);
        Assert.Equal(1, VaporizerSnitchOnboardingCatalog.Vaporizer.WorldEncounterGroupTable.Groups[0].Weight);
    }

    [Fact]
    public void Vaporizer_all_exports_decoded_including_ai_template()
    {
        VaporizerEnemyDefinition vaporizer = VaporizerSnitchOnboardingCatalog.Vaporizer;
        Assert.Equal("/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/DataAssets/DA_HeavyDroneLaser_AI.DA_HeavyDroneLaser_AI", vaporizer.AiTemplate);
        Assert.Equal("/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/DataAssets/CSSC_HeavyDroneLaser.CSSC_HeavyDroneLaser", vaporizer.MeshStyleConfig);
        Assert.Equal("/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Capabilities/GA_HeavyDrone_LaserFocusedBeam.GA_HeavyDrone_LaserFocusedBeam_C", vaporizer.FocusedBeamAbility);
        Assert.Equal("/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Capabilities/GA_HeavyDroneLaser_Tracking.GA_HeavyDroneLaser_Tracking_C", vaporizer.TrackingAbility);
        Assert.Equal("/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Capabilities/GA_HeavyDrone_DeadEye.GA_HeavyDrone_DeadEye_C", vaporizer.DeadEyeAbility);
        Assert.Equal("/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Capabilities/GE_HeavyDrone_LaserAttackCooldown.GE_HeavyDrone_LaserAttackCooldown_C", vaporizer.AttackCooldownEffect);
        Assert.Equal("/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Capabilities/GE_HeavyDrone_LaserDamage.GE_HeavyDrone_LaserDamage_C", vaporizer.LaserDamageEffect);
        Assert.Equal("/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Capabilities/GE_HeavyDrone_LaserDeadEyeDamage.GE_HeavyDrone_LaserDeadEyeDamage_C", vaporizer.DeadEyeDamageEffect);
        Assert.Equal("/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Capabilities/GE_HeavyDrone_LaserFocusBeamDamage.GE_HeavyDrone_LaserFocusBeamDamage_C", vaporizer.FocusBeamDamageEffect);
        Assert.Equal("/Game/Pioneer/Items/Salvage/LaserRocketeerPart_01/DA_Item_Salvage_HeavyDroneLaser_Part.DA_Item_Salvage_HeavyDroneLaser_Part", vaporizer.SalvagePartItem);
    }

    [Fact]
    public void Vaporizer_decoded_specs_match_extracted_json()
    {
        Assert.Equal(25, VaporizerDecodedSpecs.Cdo.SpawnBudgetCost);
        Assert.Equal(60, VaporizerDecodedSpecs.Cdo.ThreatLevel);
        Assert.Equal(250, VaporizerDecodedSpecs.Cdo.AgentRadius);
        Assert.Equal(500, VaporizerDecodedSpecs.Cdo.AgentHeight);
        Assert.Equal(5, VaporizerDecodedSpecs.Cdo.QuestGroupTags.Length);

        Assert.Equal(0.7, VaporizerDecodedSpecs.HoverMovement.WallAvoidanceStrength);
        Assert.Equal(0.8, VaporizerDecodedSpecs.HoverMovement.SimpleThrustModelHeaviness);
        Assert.Equal(new VaporizerSpeedTier(37.5, 6.5, 3600), VaporizerDecodedSpecs.HoverMovement.VeryFast);

        Assert.Equal(1.0, VaporizerDecodedSpecs.AttackCooldownEffect.DurationSeconds);
        Assert.Equal(2, VaporizerDecodedSpecs.LaserDamageEffect.DamageAmount);
        Assert.Equal(40, VaporizerDecodedSpecs.DeadEyeDamageEffect.DamageAmount);
        Assert.Equal(10, VaporizerDecodedSpecs.FocusBeamDamageEffect.DamageAmount);

        Assert.Equal(8.0, VaporizerDecodedSpecs.TrackingLaser.LaserRadius);
        Assert.Equal(5000.0, VaporizerDecodedSpecs.TrackingLaser.LaserExtensionPastTarget);
        Assert.Equal(8, VaporizerDecodedSpecs.FocusedBeamLaser.NumberOfActivations);
        Assert.Equal(5000.0, VaporizerDecodedSpecs.FocusedBeamLaser.ShootPastTargetAmount);
        Assert.Equal(9, VaporizerDecodedSpecs.DeadEyeLaser.MaxNumTargets);
        Assert.Equal(0.15, VaporizerDecodedSpecs.DeadEyeLaser.TimeBetweenShots);

        Assert.Equal(0.5, VaporizerDecodedSpecs.SalvagePart.Weight);
        Assert.Equal(3, VaporizerDecodedSpecs.SalvagePart.MaxStackCount);
        Assert.Equal(13, VaporizerDecodedSpecs.Sockets.Length);

        VaporizerAiTemplateSpec ai = VaporizerDecodedSpecs.AiTemplate;
        Assert.Equal("Flying", ai.NavigationCapability);
        Assert.Equal(500.0, ai.MinimumProximityRequiredDefault);
        Assert.Equal(600.0, ai.MinLookAheadDistance);
        Assert.Equal(1200.0, ai.MaxLookAheadDistance);
        Assert.Equal(100.0, ai.MinimumHeightAboveGround);
        Assert.Equal("/Script/Angelscript.AIFocusingDefault", ai.FocusingFunction);
        Assert.Equal("/Game/Pioneer/Core/AI/Shared/Targeting/BP_TargetingDefault.BP_TargetingDefault_C", ai.TargetingFunction);
        Assert.Equal("/Game/Pioneer/Enemies/HeavyDrone/HeavyDroneLaser/Behavior/ASM_HeavyDroneLaser.ASM_HeavyDroneLaser_C", ai.AlertnessStateProgram);
        Assert.Equal(4, ai.PotentialThreatThresholds.Length);
        Assert.Equal(new VaporizerSensingThresholdSpec("Sight", 0.2), ai.PotentialThreatThresholds[0]);
        Assert.Equal(new VaporizerSensingThresholdSpec("Damage", 0.05), ai.PotentialThreatThresholds[3]);
        Assert.Equal(4000.0, ai.LocalNetworkMessageRange);
        Assert.Equal(2.0, ai.LocalNetworkMessageBroadcastIntervalSeconds);
        Assert.Equal("ALL( SmartObject.Behavior.Guard, SmartObject.Dynamic.Recent )", ai.SmartObjectIdleGuardQuery);
    }

    [Fact]
    public void Snitch_onboarding_matches_verified_identity_balancing_perception_and_group_tables()
    {
        Assert.Equal("/Game/Pioneer/Enemies/SnitchBot/Snitch_02/Onboarding_Variants/SnitchBot_Onboarding/C_SnitchBot_Onboarding.C_SnitchBot_Onboarding_C", VaporizerSnitchOnboardingCatalog.SnitchOnboarding.EnemyTypeClass);
        Assert.Equal(-688136541, VaporizerSnitchOnboardingCatalog.SnitchOnboarding.EnemyTypeId);
        Assert.Equal("Enemy.ScoutDrone.SnitchOnboarding", VaporizerSnitchOnboardingCatalog.SnitchOnboarding.EnemyTag);
        Assert.Equal("UserFacing", VaporizerSnitchOnboardingCatalog.SnitchOnboarding.DevelopmentAvailability);
        Assert.Equal(["Online.Release.Base"], VaporizerSnitchOnboardingCatalog.SnitchOnboarding.Tags);
        Assert.Equal("Online.Enemy.ScoutDroneOnboarding", VaporizerSnitchOnboardingCatalog.SnitchOnboarding.PersistenceIdentifier);
        Assert.Equal(-688136541, VaporizerSnitchOnboardingCatalog.SnitchOnboarding.PersistenceAssetId);
        Assert.Equal("ID_ENEMY_SNITCHBOT_NAME", VaporizerSnitchOnboardingCatalog.SnitchOnboarding.EnemyNameKey);
        Assert.False(VaporizerSnitchOnboardingCatalog.SnitchOnboarding.ShowInPlayerStats);
        Assert.Equal("C_SnitchBot_Onboarding", VaporizerSnitchOnboardingCatalog.SnitchOnboarding.BalancingEntryName);
        Assert.Equal("Yeeted", VaporizerSnitchOnboardingCatalog.SnitchOnboarding.PullResistance);

        Assert.Equal(5, VaporizerSnitchOnboardingCatalog.SnitchOnboarding.AttributeData.Length);
        Assert.Equal(new EnemyPartHealthEntry("Part.Decorator.ID.Frame", 144), VaporizerSnitchOnboardingCatalog.SnitchOnboarding.AttributeData[0]);
        Assert.Equal(new EnemyPartHealthEntry("Part.Decorator.ID.Head", 100), VaporizerSnitchOnboardingCatalog.SnitchOnboarding.AttributeData[2]);

        Assert.Equal(2, VaporizerSnitchOnboardingCatalog.SnitchOnboarding.ForceData.Length);
        Assert.Equal(2, VaporizerSnitchOnboardingCatalog.SnitchOnboarding.ForceDataConstants.Length);
        Assert.Equal(new EnemyForceRow("ForceCollector.BaseMultiplier", 60, 30, 25, 10, 5), Assert.Single(VaporizerSnitchOnboardingCatalog.SnitchOnboarding.ForceDataGrabs));

        SnitchPerceptionSpec perception = VaporizerSnitchOnboardingCatalog.SnitchOnboarding.Perception;
        Assert.Equal(10000, perception.SightRadius);
        Assert.Equal(10500, perception.LoseSightRadius);
        Assert.Equal(28, perception.PeripheralVisionAngleDegrees);
        Assert.Equal(8, perception.MacularVisionAngleDegrees);
        Assert.Equal(0.3, perception.StrengthScalar);
        Assert.Equal(1, perception.VerticalPeripheralFactor);
        Assert.Equal(0.55, perception.VisionFalloff);
        Assert.Equal(3000, perception.AutoSuccessRangeFromLastSeenLocation);
        Assert.Equal(15, perception.SightMaxAgeSeconds);
        Assert.True(perception.DetectNeutrals);
        Assert.Equal(10, perception.DamageMaxAgeSeconds);
        Assert.Equal("Long", perception.HearingInterestRange);
        Assert.Equal(20, perception.HearingMaxAgeSeconds);
        Assert.Equal(15, perception.NetworkMaxAgeSeconds);
        Assert.Equal(10, perception.TouchMaxAgeSeconds);

        Assert.Equal("EnemyTable.StaticWorld.SnitchGroup", VaporizerSnitchOnboardingCatalog.SnitchOnboarding.WorldEncounterGroupTable.IdentifierTag);
        Assert.Equal("EnemyTable.StaticWorld.SnitchReinforcement", VaporizerSnitchOnboardingCatalog.SnitchOnboarding.ReinforcementGroupTable.IdentifierTag);
        Assert.Equal("Hunt", VaporizerSnitchOnboardingCatalog.SnitchOnboarding.ReinforcementGroupTable.Groups[0].Kinds[0].Role);
    }

    [Fact]
    public void Snitch_undecoded_exports_remain_null()
    {
        SnitchOnboardingEnemyDefinition snitch = VaporizerSnitchOnboardingCatalog.SnitchOnboarding;
        Assert.Null(snitch.SpawnWaveOnboardingAbility);
        Assert.Null(snitch.SpawnWaveAbility);
        Assert.Null(snitch.AiTemplate);
    }
}
