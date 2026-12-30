using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests;

/// <summary>Synthetic unit tests for pawn-mood, descender-use, and heavy-landing guards (no game data required).</summary>
public sealed class CoreMechanicsBatch31Tests
{
    [Fact]
    public void PawnMood_CooldownValue_guards_zero_maximum_and_non_finite_cooldown()
    {
        PawnMood active = new(CooldownSeconds: 5f, Combat: true, LastFired: false, LastReloaded: false, LastEquipped: false);
        Assert.Equal(0UL, active.CooldownValue(0));
        Assert.Equal(0UL, active.CooldownValue(1));

        PawnMood nan = active with { CooldownSeconds = float.NaN };
        Assert.Equal(0UL, nan.CooldownValue(16));

        PawnMood negative = active with { CooldownSeconds = -2f };
        Assert.Equal(0UL, negative.CooldownValue(16));

        PawnMood inf = active with { CooldownSeconds = float.PositiveInfinity };
        Assert.Equal(0UL, inf.CooldownValue(16));
    }

    [Fact]
    public void DescenderUse_Push_guards_non_finite_inputs_and_zero_slow_fall_velocity()
    {
        DescenderUse normal = new(PoweredDescender.Default, Start: 1, PushesFrom: 1, Last: 100);
        Assert.Equal(default, normal.Push(frame: 2, fallSpeed: -200, input: new Vector3D(1, 0, 0), seconds: 0));
        Assert.Equal(default, normal.Push(frame: 2, fallSpeed: -200, input: new Vector3D(1, 0, 0), seconds: double.NaN));

        Vector3D fromNanInput = normal.Push(frame: 2, fallSpeed: double.NaN, input: new Vector3D(double.NaN, double.PositiveInfinity, 0), seconds: 0.05);
        Assert.Equal(0, fromNanInput.X);
        Assert.Equal(0, fromNanInput.Y);
        Assert.True(double.IsFinite(fromNanInput.Z) && fromNanInput.Z > 0);

        DescenderUse zeroThreshold = new(PoweredDescender.Default with { SlowFallVelocity = 0 }, Start: 1, PushesFrom: 1, Last: 100);
        Vector3D push = zeroThreshold.Push(frame: 2, fallSpeed: -100, input: default, seconds: 0.05);
        Assert.True(double.IsFinite(push.Z) && push.Z > 0);
    }

    [Fact]
    public void HeavyLandingMovement_guards_non_finite_fall_height_and_heading()
    {
        Assert.False(HeavyLandingMovement.IsRecoveryRoll(double.NaN, pressed: true));
        Assert.False(HeavyLandingMovement.IsRecoveryRoll(double.NegativeInfinity, pressed: true));
        Assert.False(HeavyLandingMovement.IsRecoveryRoll(700, pressed: true, heightAddend: double.PositiveInfinity));

        HeavyLandingClip clip = new("Test", SampleRate: 30, Root: [], Windows: []);
        HeavyLandingLevel[] levels =
        [
            new(600, clip, null, null, null, null),
            new(900, clip, null, null, null, null),
        ];

        Assert.Equal(0, HeavyLandingMovement.Level(double.NaN, levels));
        Assert.Equal(0, HeavyLandingMovement.Level(double.PositiveInfinity, levels));
        Assert.Equal(1, HeavyLandingMovement.Level(1000, levels));

        Assert.Equal(InputDirection.None, HeavyLandingMovement.Direction(new Vector3D(100, 0, 0), heading: double.NaN));
        Assert.Equal(InputDirection.None, HeavyLandingMovement.Direction(new Vector3D(double.PositiveInfinity, 0, 0), heading: 0));
    }
}
