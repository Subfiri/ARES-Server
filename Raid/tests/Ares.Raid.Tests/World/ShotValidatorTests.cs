using System.Numerics;
using Ares.Common.Game;
using Ares.Common.Game.Inventory;
using Ares.Common.Maps;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.Tests.World;

/// <summary>Tests server-side shot validation modes, distance, origin, cadence, aim cone, and wall obstruction checks.</summary>
public sealed class ShotValidatorTests
{
    private static readonly CollisionWorld s_wallWorld = BuildWallWorld();

    private static CollisionWorld BuildWallWorld()
    {
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        CollisionBody wall = SyntheticMaps.Body("wall", boxes: [SyntheticMaps.Box(new Vector3(40, 400, 400))]) with { TraceFlag = CollisionTraceFlag.SimpleAsComplex };
        builder.AddPlacement(builder.AddBody(wall), cell, SyntheticMaps.At(500, 0, 100),
            CollisionChannelMask.Of(GameCollisionChannels.PlayerTraceProjectile));
        return new CollisionWorld(builder.Build());
    }

    [Fact]
    public void Valid_shot_passes_in_enforce_mode()
    {
        ShotValidator validator = new(s_wallWorld, RaidSettings.Default with { ShotValidation = ValidationMode.Enforce });
        BulletHit hit = Hit(new Vector3D(0, 0, 100), new Vector3D(400, 0, 100), new Vector3D(1000, 0, 100), rangeLeft: 600);

        ShotValidationResult result = validator.Validate(hit, new Vector3D(0, 0, 0));

        Assert.True(result.Accepted);
        Assert.Equal(ShotRejectionReason.None, result.Reason);
        Assert.Equal(0, validator.FlaggedCount);
        Assert.Equal(0, validator.RejectedCount);
    }

    [Theory]
    [InlineData(ValidationMode.Off, true, 0, 0)]
    [InlineData(ValidationMode.LogOnly, true, 1, 0)]
    [InlineData(ValidationMode.Enforce, false, 1, 1)]
    public void Wall_obstruction_respects_validation_mode(ValidationMode mode, bool expectedAccepted, int expectedFlagged, int expectedRejected)
    {
        ShotValidator validator = new(s_wallWorld, RaidSettings.Default with { ShotValidation = mode });
        BulletHit hit = Hit(new Vector3D(0, 0, 100), new Vector3D(1000, 0, 100), new Vector3D(1500, 0, 100), rangeLeft: 500);

        ShotValidationResult result = validator.Validate(hit, new Vector3D(0, 0, 0));

        Assert.Equal(expectedAccepted, result.Accepted);
        Assert.Equal(expectedFlagged, validator.FlaggedCount);
        Assert.Equal(expectedRejected, validator.RejectedCount);
        if (mode == ValidationMode.Off)
        {
            return;
        }

        Assert.Equal(ShotRejectionReason.WallObstruction, result.Reason);
        Assert.NotEmpty(validator.Events.Take());
    }

    [Theory]
    [InlineData(ValidationMode.LogOnly, true)]
    [InlineData(ValidationMode.Enforce, false)]
    public void Origin_mismatch_is_caught(ValidationMode mode, bool expectedAccepted)
    {
        ShotValidator validator = new(null, RaidSettings.Default with { ShotValidation = mode });
        BulletHit hit = Hit(new Vector3D(5000, 0, 100), new Vector3D(5200, 0, 100), new Vector3D(6000, 0, 100), rangeLeft: 800);

        ShotValidationResult result = validator.Validate(hit, new Vector3D(0, 0, 0));

        Assert.Equal(expectedAccepted, result.Accepted);
        Assert.Equal(ShotRejectionReason.OriginMismatch, result.Reason);
    }

    [Fact]
    public void Out_of_range_shot_is_rejected_in_enforce_mode()
    {
        ShotValidator validator = new(null, RaidSettings.Default with { ShotValidation = ValidationMode.Enforce, ShotRangeToleranceMultiplier = 1.25 });
        BulletHit hit = Hit(new Vector3D(0, 0, 100), new Vector3D(5000, 0, 100), new Vector3D(5000, 0, 100), rangeLeft: 0);

        ShotValidationResult result = validator.Validate(hit, new Vector3D(0, 0, 0), maxWeaponRange: 2000);

        Assert.False(result.Accepted);
        Assert.Equal(ShotRejectionReason.OutOfRange, result.Reason);
    }

    [Fact]
    public void Aim_cone_mismatch_is_rejected_in_enforce_mode()
    {
        ShotValidator validator = new(null, RaidSettings.Default with { ShotValidation = ValidationMode.Enforce, ShotAimConeToleranceDegrees = 30 });
        BulletHit hit = Hit(new Vector3D(0, 0, 100), new Vector3D(0, 500, 100), new Vector3D(500, 0, 100), rangeLeft: 500);

        ShotValidationResult result = validator.Validate(hit, new Vector3D(0, 0, 0));

        Assert.False(result.Accepted);
        Assert.Equal(ShotRejectionReason.InvalidAimCone, result.Reason);
    }

    [Fact]
    public void Fire_rate_cadence_rejects_rapid_shots_but_allows_same_shot_pellets()
    {
        FirearmDefinition firearm = TestGameData.Data.Items.Firearms[0] with { FireRate = 60 }; // 1 shot per second
        FirearmStats stats = FirearmStats.Of(firearm, quality: 0, mods: []);
        Guid gun = Guid.NewGuid();
        ShotValidator validator = new(null, RaidSettings.Default with { ShotValidation = ValidationMode.Enforce, ShotCadenceToleranceRatio = 0.25 });

        BulletHit first = Hit(new Vector3D(0, 0, 100), new Vector3D(300, 0, 100), new Vector3D(600, 0, 100), rangeLeft: 300, at: 10.0) with
        {
            Shot = new FiredShot(1, firearm.ItemClass, stats, stats.Damage, gun),
        };
        BulletHit sameShotPellet = first with { At = 10.01 };
        BulletHit tooSoon = first with
        {
            BulletId = 2,
            At = 10.2,
            Shot = new FiredShot(2, firearm.ItemClass, stats, stats.Damage, gun),
        };

        Assert.True(validator.Validate(first, new Vector3D(0, 0, 0)).Accepted);
        Assert.True(validator.Validate(sameShotPellet, new Vector3D(0, 0, 0)).Accepted);
        ShotValidationResult rejected = validator.Validate(tooSoon, new Vector3D(0, 0, 0));
        Assert.False(rejected.Accepted);
        Assert.Equal(ShotRejectionReason.FireRateExceeded, rejected.Reason);
    }

    private static BulletHit Hit(Vector3D start, Vector3D impact, Vector3D end, float rangeLeft, double at = 1.0) =>
        new(
            Shooter: 1,
            Function: "Server_HandleClientHit",
            BulletId: 1,
            Target: BulletHitTarget.Arc,
            Actor: 0,
            Arc: null,
            Hit: new HitResult
            {
                BlockingHit = true,
                TraceStart = start,
                ImpactPoint = impact,
                TraceEnd = end,
                Location = impact,
                ImpactNormal = new Vector3D(-1, 0, 0),
            },
            RangeLeft: rangeLeft,
            ActorLocation: null,
            At: at);
}
