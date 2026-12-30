using Ares.Common.Game.Inventory;
using Ares.Common.Testing;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Inventory.Firing;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.Tests.World;

/// <summary>
/// Deterministic unit tests for <see cref="TriggerFiring"/> burst, auto, bolt-action, fire-rate, and cooldown edge cases.
/// Does not depend on <c>TestGameData.Raid</c> or <c>C_HeavyDrone_Laser</c>.
/// </summary>
public sealed class TriggerFiringEdgeTests
{
    [Theory]
    [InlineData(0.0)]
    [InlineData(-60.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void Non_positive_or_non_finite_fire_rate_does_not_throw_overflow(double fireRate)
    {
        TriggerFiring firing = new();
        HeldFirearm gun = new(Guid.NewGuid(), firing);
        FirearmStats stats = FirearmStats.Of(SyntheticFirearms.Ferro with { FireRate = fireRate, FiringMode = FiringMode.Auto }, 0, []);
        FakeMagazine magazine = new(rounds: 5);

        firing.Press(Tick(10, gun, stats, magazine));

        Assert.Equal(1, gun.Shots);
        Assert.Equal(4, magazine.RoundsLeft);
        Assert.Equal(0UL, gun.FireCooldownUnits);
    }

    [Theory]
    [InlineData(-0.5)]
    [InlineData(double.NaN)]
    [InlineData(double.NegativeInfinity)]
    public void Burst_and_bolt_action_guard_invalid_cooldown_seconds(double cooldown)
    {
        TriggerFiring burstFiring = new();
        HeldFirearm burstGun = new(Guid.NewGuid(), burstFiring);
        FirearmStats burstStats = FirearmStats.Of(
            SyntheticFirearms.Ferro with { FireRate = 600, FiringMode = FiringMode.Burst, BurstSize = 1, CooldownSeconds = cooldown },
            0,
            []);
        FakeMagazine burstMag = new(rounds: 5);

        burstFiring.Press(Tick(10, burstGun, burstStats, burstMag));
        burstFiring.Continue(Tick(11, burstGun, burstStats, burstMag));
        Assert.Equal(WeaponProtocol.IdleState, burstGun.State);

        TriggerFiring boltFiring = new();
        HeldFirearm boltGun = new(Guid.NewGuid(), boltFiring);
        FirearmStats boltStats = FirearmStats.Of(
            SyntheticFirearms.Ferro with { FireRate = 60, FiringMode = FiringMode.BoltAction, CooldownSeconds = cooldown },
            0,
            []);
        FakeMagazine boltMag = new(rounds: 5);

        boltFiring.Press(Tick(10, boltGun, boltStats, boltMag));
        Assert.Equal(FirearmProtocol.WaitForBoltActionState, boltGun.State);
        Assert.Equal(0UL, boltGun.FireCooldownUnits);
    }

    [Fact]
    public void Burst_stops_when_broken_or_empty_and_caps_consecutive_shots_at_byte_max()
    {
        TriggerFiring firing = new();
        HeldFirearm gun = new(Guid.NewGuid(), firing) { ConsecutiveShots = byte.MaxValue, BurstSize = 3 };
        FirearmStats stats = FirearmStats.Of(
            SyntheticFirearms.Ferro with { FireRate = 600, FiringMode = FiringMode.Auto, BurstSize = 3 },
            0,
            []);
        FakeMagazine magazine = new(rounds: 10);

        firing.Continue(Tick(10, gun, stats, magazine, fireDown: true));
        Assert.Equal(byte.MaxValue, gun.ConsecutiveShots);

        magazine.IsBroken = true;
        firing.Continue(Tick(11, gun, stats, magazine, fireDown: true));
        Assert.Equal(WeaponProtocol.IdleState, gun.State);

        magazine.IsBroken = false;
        magazine.RoundsLeft = 0;
        gun.State = WeaponProtocol.FiringState;
        firing.Continue(Tick(12, gun, stats, magazine, fireDown: true));
        Assert.Equal(WeaponProtocol.IdleState, gun.State);
    }

    private static FiringTick Tick(uint frame, HeldFirearm gun, FirearmStats stats, FakeMagazine magazine, bool fireDown = false) =>
        new(
            frame,
            gun,
            stats,
            new WeaponInput(frame, fireDown ? 1UL << WeaponProtocol.FireDownBit : 0, 0, 0),
            Zoomed: false,
            InCombat: false,
            Aim: null,
            magazine);

    private sealed class FakeMagazine(int rounds) : IFirearmMagazine
    {
        public int RoundsLeft { get; set; } = rounds;

        public bool IsBroken { get; set; }

        public int Rounds(HeldFirearm gun) => RoundsLeft;

        public bool Broken(HeldFirearm gun) => IsBroken;

        public void Fired(in FiringTick tick, double charge) => RoundsLeft = Math.Max(0, RoundsLeft - 1);
    }
}
