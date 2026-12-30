using Ares.Structs.Game.Enemies;

namespace Ares.Structs.Tests.Game;

/// <summary>
/// Verifies the extracted Matriarch gas grenade, flashbang, and smoke definitions.
/// </summary>
public sealed class MatriarchAttackCatalogTests
{
    [Fact]
    public void GasGrenade_MatchesExtractedSalvoAndBallistics()
    {
        Assert.Equal("/Game/Pioneer/Enemies/MintType/Spearmint/GasGrenade/CSM_Spearmint_GasGrenade.CSM_Spearmint_GasGrenade_C", MatriarchGasGrenade.StateMachineClass);
        Assert.Equal(50f, MatriarchGasGrenade.ProjectileRadius);
        Assert.Equal(50f, MatriarchGasGrenade.LowArcBias);
        Assert.Equal(10f, MatriarchGasGrenade.ArcStartOffset);
        Assert.Equal(60f, MatriarchGasGrenade.MinimumBaseAngleIndoors);
        Assert.Equal(30000f, MatriarchGasGrenade.MaxSpeed);
        Assert.Equal(3000f, MatriarchGasGrenade.MuzzleSpeed);
        Assert.Equal(2f, MatriarchGasGrenade.ProjectileGravityScale);
        Assert.True(MatriarchGasGrenade.StartWithNoCollision);
        Assert.True(MatriarchGasGrenade.PredictTargetMovement);
        Assert.Equal(5f, MatriarchGasGrenade.PredictionWeight);
        Assert.False(MatriarchGasGrenade.UtilityLineTrace);
        Assert.Equal(100f, MatriarchGasGrenade.ProjectTargetDownAmount);
        Assert.Equal(-50f, MatriarchGasGrenade.SpawnLocationOutOffset);
        Assert.Equal(1f, MatriarchGasGrenade.OnArmedDelaySeconds);
        Assert.Equal(1f, MatriarchGasGrenade.WorldItemMaxHealth);
        Assert.True(MatriarchGasGrenade.WorldItemFriendlyFire);
        Assert.Equal(["Head_Dispenser_1", "Head_Dispenser_2", "Head_Dispenser_3", "Head_Dispenser_4"], MatriarchGasGrenade.MuzzleSocketOverrides);

        Assert.Equal(3, MatriarchGasGrenade.Rain1.MaxTargets);
        Assert.Null(MatriarchGasGrenade.Rain1.MinTargets);
        Assert.Equal(2f, MatriarchGasGrenade.Rain1.WindUpTime);
        Assert.Equal(3f, MatriarchGasGrenade.Rain1.WindDownTime);
        Assert.Equal(3f, MatriarchGasGrenade.Rain1.WindDownFailedTime);
        Assert.Equal(1, MatriarchGasGrenade.Rain1.ActivationPattern);
        Assert.Equal(3, MatriarchGasGrenade.Rain1.NumberOfActivations);
        Assert.Equal(0.5f, MatriarchGasGrenade.Rain1.TimeBetweenActivations);
        Assert.Equal([0, 1], MatriarchGasGrenade.Rain1.ActivationPatternTimings);

        Assert.Null(MatriarchGasGrenade.Rain2.MaxTargets);
        Assert.Equal(4, MatriarchGasGrenade.Rain2.MinTargets);
        Assert.Equal(6, MatriarchGasGrenade.Rain2.NumberOfActivations);
        Assert.Equal(0.5f, MatriarchGasGrenade.Rain2.TimeBetweenActivations);
        Assert.Equal([0, 1, 1], MatriarchGasGrenade.Rain2.ActivationPatternTimings);
    }

    [Fact]
    public void Flashbang_MatchesExtractedSalvoCurvesAndDetonateSettings()
    {
        Assert.Equal("/Game/Pioneer/Enemies/MintType/Spearmint/Capabilities/Flashbang/CSM_Spearmint_Flashbang.CSM_Spearmint_Flashbang_C", MatriarchFlashbang.StateMachineClass);
        Assert.Equal(50f, MatriarchFlashbang.ProjectileRadius);
        Assert.Equal(100f, MatriarchFlashbang.LowArcBias);
        Assert.Equal(60f, MatriarchFlashbang.MaxAngle);
        Assert.Equal(20f, MatriarchFlashbang.MinimumBaseAngle);
        Assert.Equal(20f, MatriarchFlashbang.MinimumBaseAngleIndoors);
        Assert.Equal(30000f, MatriarchFlashbang.MaxSpeed);
        Assert.Equal(3000f, MatriarchFlashbang.MuzzleSpeed);
        Assert.True(MatriarchFlashbang.SimulatePhysicsForVelocity);
        Assert.Equal(50f, MatriarchFlashbang.SpawnLocationOutOffset);
        Assert.Equal(4f, MatriarchFlashbang.MaxFlashDurationSeconds);
        Assert.True(MatriarchFlashbang.ApplyKnockback);
        Assert.Equal(300f, MatriarchFlashbang.CameraShakeInnerRadius);
        Assert.Equal(3f, MatriarchFlashbang.AudioFadeOutTimeSeconds);
        Assert.Equal(16f, MatriarchFlashbang.DecalRadiusX);
        Assert.Equal(256f, MatriarchFlashbang.DecalRadiusY);
        Assert.Equal(256f, MatriarchFlashbang.DecalRadiusZ);
        Assert.Equal(["Head_Dispenser_1", "Head_Dispenser_2", "Head_Dispenser_3", "Head_Dispenser_4"], MatriarchFlashbang.MuzzleSocketOverrides);

        Assert.Equal(3, MatriarchFlashbang.Rain1.MaxTargets);
        Assert.Equal(3, MatriarchFlashbang.Rain1.NumberOfActivations);
        Assert.Equal(1f, MatriarchFlashbang.Rain1.TimeBetweenActivations);
        Assert.Equal(4, MatriarchFlashbang.Rain2.MinTargets);
        Assert.Equal(6, MatriarchFlashbang.Rain2.NumberOfActivations);
        Assert.Equal(1f, MatriarchFlashbang.Rain2.TimeBetweenActivations);

        Assert.Equal(
        [
            new MatriarchCurveKey(0f, 1f, "Linear"),
            new MatriarchCurveKey(0.4f, 1f, "Linear"),
            new MatriarchCurveKey(0.6f, 0.75f, "Linear"),
            new MatriarchCurveKey(1f, 0f, "Linear"),
        ], MatriarchFlashbang.DistanceFalloffCurve);

        Assert.Equal(
        [
            new MatriarchCurveKey(-1f, 0.5f, "Linear"),
            new MatriarchCurveKey(0f, 0.85f, "Linear"),
            new MatriarchCurveKey(0.5f, 1f, "Linear"),
        ], MatriarchFlashbang.ViewAngleFalloffCurve);
    }

    [Fact]
    public void Smoke_MatchesExtractedStateMachineAndKeepsUndecodedFieldsNull()
    {
        Assert.Equal("/Game/Pioneer/Enemies/MintType/Spearmint/Capabilities/SmokeGrenade/CSM_Spearmint_Smoke.CSM_Spearmint_Smoke_C", MatriarchSmoke.StateMachineClass);
        Assert.Equal(3f, MatriarchSmoke.WindUpTimeSeconds);
        Assert.Equal(30f, MatriarchSmoke.WindDownTimeSeconds);
        Assert.True(MatriarchSmoke.EnterCoolingDownOnCancel);
        Assert.Equal(3f, MatriarchSmoke.AudioFadeOutTimeSeconds);

        Assert.Null(MatriarchSmoke.ProjectileRadius);
        Assert.Null(MatriarchSmoke.MuzzleSpeed);
        Assert.Null(MatriarchSmoke.CloudRadius);
        Assert.Null(MatriarchSmoke.CloudDurationSeconds);
    }
}
