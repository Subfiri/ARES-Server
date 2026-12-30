using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests;

public sealed class CoreMechanicsBatch37Tests
{
    [Fact]
    public void DeathMovementGuardsNonFiniteOrNonPositiveClipMetadataAndHeading()
    {
        int fallback = Math.Max(1, DeathMovementParameters.FallbackClipFrames - DeathMovementParameters.ClipFinishLeadFrames);

        DeathAnimationClip nanLength = new("nan-len", 30, double.NaN, [new(0, 0), new(10, 0)], []);
        DeathAnimationClip infRate = new("inf-rate", double.PositiveInfinity, 1.0, [new(0, 0), new(10, 0)], []);
        DeathAnimationClip zeroLength = new("zero-len", 30, 0, [new(0, 0), new(10, 0)], []);
        DeathAnimationClip negRate = new("neg-rate", -15, 1.0, [new(0, 0), new(10, 0)], []);

        Assert.Equal(fallback, DeathMovement.FinishStep(nanLength));
        Assert.Equal(fallback, DeathMovement.FinishStep(infRate));
        Assert.Equal(fallback, DeathMovement.FinishStep(zeroLength));
        Assert.Equal(fallback, DeathMovement.FinishStep(negRate));

        DeathAnimationClip valid = new("valid", 30, 1.0, [new(0, 0), new(0, 15)], []);
        DeathClipStep step = DeathMovement.Step(valid, new DeathClipState(0, double.NaN), 1.0 / 30);

        Assert.Equal(default, step.Velocity);
        Assert.Equal(1, step.State.Ticks);
    }

    [Fact]
    public void GrapplingHookUseRopeSanitizesNonFiniteNormalAndInvalidLength()
    {
        GrappleHookState hook = new(
            Thrown: true,
            Attached: true,
            Position: new Vector3D(100, 200, 300),
            AttachmentNormal: new Vector3D(double.NaN, 0, 1));

        GrapplingHookUse useNan = new(hook, RopeLength: double.NaN);
        Assert.Equal(hook.Position, useNan.Rope.Pivot);
        Assert.Equal(GrapplingHookParameters.HookRange, useNan.Rope.WorkingLength);

        GrapplingHookUse useNegative = new(hook, RopeLength: -50);
        Assert.Equal(hook.Position, useNegative.Rope.Pivot);
        Assert.Equal(GrapplingHookParameters.HookRange, useNegative.Rope.WorkingLength);

        GrapplingHookUse useInf = new(hook with { AttachmentNormal = new Vector3D(0, 0, 1) }, RopeLength: double.PositiveInfinity);
        double expectedOffset = GrapplingHookParameters.RopeAnchorOffset - GrapplingHookParameters.SurfaceOffset;
        Assert.Equal(new Vector3D(100, 200, 300 + expectedOffset), useInf.Rope.Pivot);
        Assert.Equal(GrapplingHookParameters.HookRange, useInf.Rope.WorkingLength);
    }

    [Fact]
    public void VaultMovementGuardsInvalidDurationRatesAndEntryBlend()
    {
        VaultSequence sequence = new("vault", 1.0f, 0.1f, [new(0, 0, 0), new(100, 0, 50)], []);
        VaultClip clip = new(sequence, 1.0, false, false, false, 0.5f, 0.5f, 0);
        VaultState baseState = new(clip, VaultKind.Over, default, 0, 1.0, 0, new Vector3D(10, 0, 0));

        Assert.Equal(1, VaultMovement.Duration(baseState with { Rate = 0 }));
        Assert.Equal(1, VaultMovement.Duration(baseState with { Rate = double.NaN }));
        Assert.Equal(1, VaultMovement.Duration(baseState with { FlowMultiplier = -1 }));
        Assert.Equal(1, VaultMovement.Duration(baseState with { FlowMultiplier = double.PositiveInfinity }));

        VaultSequence nanLengthSeq = sequence with { Length = float.NaN };
        VaultClip nanClip = clip with { Sequence = nanLengthSeq };
        Assert.Equal(1, VaultMovement.Duration(baseState with { Clip = nanClip }));

        VaultStep stepZeroBlend = VaultMovement.Step(baseState with { EntryBlendSeconds = 0 }, default, 1.0 / 30);
        VaultStep stepNanBlend = VaultMovement.Step(baseState with { EntryBlendSeconds = double.NaN }, default, 1.0 / 30);
        Assert.True(double.IsFinite(stepZeroBlend.Position.X) && double.IsFinite(stepZeroBlend.Velocity.X));
        Assert.True(double.IsFinite(stepNanBlend.Position.X) && double.IsFinite(stepNanBlend.Velocity.X));
        Assert.Equal(stepZeroBlend.Position, stepNanBlend.Position);
    }
}
