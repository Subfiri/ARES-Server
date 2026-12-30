using System.Reflection;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Inventory.Firing;
using Ares.Raid.World.Inventory.Handling;
using Ares.Structs.Game.Inventory;
using static Ares.Raid.Tests.World.HandlingRig;

namespace Ares.Raid.Tests.World;

public sealed class StoredRangeBeamAndWindupEdgeTests
{
    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void StoredRange_handles_non_finite_values_and_bounds(double bad)
    {
        StoredRange valid = new(0, 10);
        Assert.Equal(0UL, valid.Store(bad));
        Assert.Equal(0, valid.Round(bad));

        StoredRange degenerate = new(5, 5);
        Assert.Equal(0UL, degenerate.Store(5));
        Assert.Equal(5, degenerate.Round(5));

        StoredRange inverted = new(10, 0);
        Assert.Equal(0UL, inverted.Store(5));
        Assert.Equal(10, inverted.Round(5));

        StoredRange badBounds = new(bad, 10);
        Assert.Equal(0UL, badBounds.Store(5));
        Assert.True(double.IsFinite(badBounds.Round(5)));
    }

    [Fact]
    public void StoredRange_stores_and_rounds_valid_values_normally()
    {
        StoredRange range = new(0, 10);
        Assert.Equal(0UL, range.Store(-5));
        Assert.Equal((ulong)ushort.MaxValue, range.Store(15));
        Assert.Equal(5, range.Round(5), 0.001);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(-0.5)]
    public void BeamFiring_Landed_and_Ramp_ignore_invalid_mechanism_values(double bad)
    {
        BeamMechanism mechanism = new(ChargeSeconds: 0.5, RampPerHit: bad, RampDecayPerSecond: bad);
        BeamFiring firing = new(mechanism);

        FieldInfo rampField = typeof(BeamFiring).GetField("_ramp", BindingFlags.Instance | BindingFlags.NonPublic)!;
        FieldInfo rampAtField = typeof(BeamFiring).GetField("_rampAt", BindingFlags.Instance | BindingFlags.NonPublic)!;
        rampField.SetValue(firing, 0.5);
        rampAtField.SetValue(firing, (uint?)10);

        firing.Landed();
        Assert.Equal(0.5, (double)rampField.GetValue(firing)!);

        MethodInfo rampMethod = typeof(BeamFiring).GetMethod("Ramp", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Assert.Equal(0.5, (double)rampMethod.Invoke(firing, [20u])!);
    }

    [Fact]
    public void BeamFiring_Landed_clamps_finite_positive_ramp()
    {
        BeamFiring firing = new(new BeamMechanism(ChargeSeconds: 0.5, RampPerHit: 0.6, RampDecayPerSecond: 0.1));
        FieldInfo rampField = typeof(BeamFiring).GetField("_ramp", BindingFlags.Instance | BindingFlags.NonPublic)!;
        FieldInfo rampAtField = typeof(BeamFiring).GetField("_rampAt", BindingFlags.Instance | BindingFlags.NonPublic)!;
        rampField.SetValue(firing, 0.6);
        rampAtField.SetValue(firing, (uint?)10);

        firing.Landed();
        Assert.Equal(1.0, (double)rampField.GetValue(firing)!);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void WindupFiring_FireOnceCharged_handles_non_positive_and_non_finite_duration(double badSeconds)
    {
        BeamFiring firing = new(new BeamMechanism(ChargeSeconds: badSeconds, RampPerHit: 0, RampDecayPerSecond: 0));
        HeldFirearm gun = new(Guid.NewGuid(), firing) { State = FirearmProtocol.ChargeState, ReadyAt = 10 };
        FiringTick tick = new(Frame: 1, gun, Gun(), Input: default, Zoomed: false, InCombat: false, Aim: null, Magazine: new StubMagazine());

        MethodInfo method = typeof(WindupFiring).GetMethod("FireOnceCharged", BindingFlags.Instance | BindingFlags.NonPublic)!;
        method.Invoke(firing, [tick, badSeconds]);

        Assert.Equal(1.0, firing.ChargeProgress);
        Assert.True(double.IsFinite(firing.ChargeProgress));
    }

    private sealed class StubMagazine : IFirearmMagazine
    {
        public int Rounds(HeldFirearm gun) => 10;
        public bool Broken(HeldFirearm gun) => false;
        public void Fired(in FiringTick tick, double charge) { }
    }
}
