using System.Numerics;
using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.Tests.World;

/// <summary>Tests for the Matriarch's extracted gas grenade, flashbang, and smoke attack helpers and state machine.</summary>
public sealed class MatriarchSpecialAttacksTests
{
    [Theory]
    [InlineData(1, 3, false)]
    [InlineData(3, 3, false)]
    [InlineData(4, 6, true)]
    [InlineData(7, 6, true)]
    public void SelectSalvo_picks_rain1_or_rain2_for_gas_and_flashbang(int targetCount, int expectedShots, bool expectedCrowded)
    {
        (MatriarchSalvoProfile gas, bool gasCrowded) = MatriarchAttackMath.SelectSalvo(
            MatriarchGasGrenade.Rain1,
            MatriarchGasGrenade.Rain2,
            targetCount);
        Assert.Equal(expectedShots, gas.NumberOfActivations);
        Assert.Equal(expectedCrowded, gasCrowded);

        (MatriarchSalvoProfile flash, bool flashCrowded) = MatriarchAttackMath.SelectSalvo(
            MatriarchFlashbang.Rain1,
            MatriarchFlashbang.Rain2,
            targetCount);
        Assert.Equal(expectedShots, flash.NumberOfActivations);
        Assert.Equal(expectedCrowded, flashCrowded);
    }

    [Fact]
    public void EvaluateLinearCurve_interpolates_and_clamps_to_endpoints()
    {
        IReadOnlyList<MatriarchCurveKey> curve = MatriarchFlashbang.DistanceFalloffCurve;
        Assert.Equal(1f, MatriarchAttackMath.EvaluateLinearCurve(curve, -0.5f));
        Assert.Equal(1f, MatriarchAttackMath.EvaluateLinearCurve(curve, 0f));
        Assert.Equal(1f, MatriarchAttackMath.EvaluateLinearCurve(curve, 0.4f));
        Assert.Equal(0.875f, MatriarchAttackMath.EvaluateLinearCurve(curve, 0.5f), precision: 4);
        Assert.Equal(0.75f, MatriarchAttackMath.EvaluateLinearCurve(curve, 0.6f));
        Assert.Equal(0.375f, MatriarchAttackMath.EvaluateLinearCurve(curve, 0.8f), precision: 4);
        Assert.Equal(0f, MatriarchAttackMath.EvaluateLinearCurve(curve, 1f));
        Assert.Equal(0f, MatriarchAttackMath.EvaluateLinearCurve(curve, 2f));
    }

    [Fact]
    public void EvaluateFlashbang_applies_distance_and_view_angle_curves()
    {
        MatriarchFlashEvaluation directClose = MatriarchAttackMath.EvaluateFlashbang(0.2f, 1f);
        Assert.Equal(1f, directClose.Intensity, precision: 4);
        Assert.Equal(4f, directClose.DurationSeconds, precision: 4);
        Assert.True(directClose.AppliesKnockback);

        MatriarchFlashEvaluation awayClose = MatriarchAttackMath.EvaluateFlashbang(0.2f, -1f);
        Assert.Equal(0.5f, awayClose.Intensity, precision: 4);
        Assert.Equal(2f, awayClose.DurationSeconds, precision: 4);

        MatriarchFlashEvaluation farDirect = MatriarchAttackMath.EvaluateFlashbang(1f, 0.5f);
        Assert.Equal(0f, farDirect.Intensity, precision: 4);
        Assert.Equal(0f, farDirect.DurationSeconds, precision: 4);
    }

    [Fact]
    public void HasDecodedSmokeCloudParameters_is_false_while_smoke_fields_are_null()
    {
        Assert.False(MatriarchAttackMath.HasDecodedSmokeCloudParameters);
    }

    [Fact]
    public void State_machine_rotates_gas_flashbang_and_smoke_with_extracted_timings()
    {
        WorldArc arc = new(0, MatriarchArc.Class, 1, default, default);
        List<MatriarchAttackEvent> events = [];
        MatriarchSpecialAttacks ability = new(events.Add);
        StubSurroundings world = new(targetCount: 2, target: 42, targetLocation: new Vector3D(1000, 0, 0));
        ArcSituation fighting = new(Dead: false, Health: [30000, 10000], InCombat: true, Location: default);

        // Start Gas Grenade salvo (Rain 1: wind-up 2s, 3 shots spaced 0.5s, wind-down 3s).
        ability.Update(0.0, arc, fighting, world);
        Assert.Equal("WindUp", ability.PhaseName);
        Assert.Empty(events);

        ability.Update(1.9, arc, fighting, world);
        Assert.Empty(events);

        ability.Update(2.0, arc, fighting, world);
        ability.Update(2.0, arc, fighting, world);
        Assert.Single(events);
        Assert.Equal(MatriarchAttackKind.GasGrenade, events[0].Attack);
        Assert.Equal("Head_Dispenser_1", events[0].MuzzleSocket);
        Assert.Equal(0, events[0].SalvoIndex);
        Assert.Equal(3, events[0].SalvoCount);
        Assert.False(events[0].IsCrowdedSalvo);
        Assert.True(events[0].HasBallisticData);
        Assert.False(events[0].HasCloudData);

        ability.Update(2.5, arc, fighting, world);
        Assert.Equal("Head_Dispenser_2", events[1].MuzzleSocket);
        ability.Update(3.0, arc, fighting, world);
        Assert.Equal("Head_Dispenser_3", events[2].MuzzleSocket);
        Assert.Equal("WindDown", ability.PhaseName);

        // Wind-down completes at 3.0 + 3.0 = 6.0.
        ability.Update(5.9, arc, fighting, world);
        Assert.Equal("WindDown", ability.PhaseName);
        ability.Update(6.0, arc, fighting, world);
        Assert.Equal("Idle", ability.PhaseName);

        // Start Flashbang salvo (Rain 1: wind-up 2s, 3 shots spaced 1.0s, wind-down 3s).
        ability.Update(6.0, arc, fighting, world);
        Assert.Equal("WindUp", ability.PhaseName);
        ability.Update(8.0, arc, fighting, world);
        ability.Update(8.0, arc, fighting, world);
        ability.Update(9.0, arc, fighting, world);
        ability.Update(10.0, arc, fighting, world);
        Assert.Equal(6, events.Count);
        Assert.Equal(MatriarchAttackKind.Flashbang, events[3].Attack);
        Assert.Equal("Head_Dispenser_1", events[3].MuzzleSocket);
        Assert.Equal("Head_Dispenser_2", events[4].MuzzleSocket);
        Assert.Equal("Head_Dispenser_3", events[5].MuzzleSocket);
        Assert.Equal("WindDown", ability.PhaseName);

        // Wind-down completes at 10.0 + 3.0 = 13.0.
        ability.Update(13.0, arc, fighting, world);
        Assert.Equal("Idle", ability.PhaseName);

        // Start Smoke state (wind-up 3s, wind-down 30s, no ballistic or cloud data).
        ability.Update(13.0, arc, fighting, world);
        Assert.Equal("WindUp", ability.PhaseName);
        ability.Update(15.9, arc, fighting, world);
        Assert.Equal(6, events.Count);

        ability.Update(16.0, arc, fighting, world);
        ability.Update(16.0, arc, fighting, world);
        Assert.Equal(7, events.Count);
        MatriarchAttackEvent smoke = events[6];
        Assert.Equal(MatriarchAttackKind.Smoke, smoke.Attack);
        Assert.Null(smoke.MuzzleSocket);
        Assert.False(smoke.HasBallisticData);
        Assert.False(smoke.HasCloudData);
        Assert.Equal("WindDown", ability.PhaseName);

        // Cooldown holds until 16.0 + 30.0 = 46.0.
        ability.Update(45.9, arc, fighting, world);
        Assert.Equal("WindDown", ability.PhaseName);
        ability.Update(46.0, arc, fighting, world);
        Assert.Equal("Idle", ability.PhaseName);
    }

    [Fact]
    public void Crowded_gas_salvo_cycles_all_four_head_dispensers()
    {
        WorldArc arc = new(0, MatriarchArc.Class, 1, default, default);
        List<MatriarchAttackEvent> events = [];
        MatriarchSpecialAttacks ability = new(events.Add);
        StubSurroundings world = new(targetCount: 4, target: 42, targetLocation: new Vector3D(1000, 0, 0));
        ArcSituation fighting = new(Dead: false, Health: [30000, 10000], InCombat: true, Location: default);

        ability.Update(0.0, arc, fighting, world);
        ability.Update(2.0, arc, fighting, world);
        for (int i = 0; i < 6; i++)
        {
            ability.Update(2.0 + (i * 0.5), arc, fighting, world);
        }

        Assert.Equal(6, events.Count);
        Assert.All(events, e => Assert.True(e.IsCrowdedSalvo));
        Assert.Equal(
            ["Head_Dispenser_1", "Head_Dispenser_2", "Head_Dispenser_3", "Head_Dispenser_4", "Head_Dispenser_1", "Head_Dispenser_2"],
            events.Select(e => e.MuzzleSocket));
    }

    [Fact]
    public void Smoke_cancel_enters_cooldown_when_configured()
    {
        WorldArc arc = new(0, MatriarchArc.Class, 1, default, default);
        List<MatriarchAttackEvent> events = [];
        MatriarchSpecialAttacks ability = new(events.Add);
        StubSurroundings world = new(targetCount: 1, target: 42, targetLocation: new Vector3D(1000, 0, 0));
        ArcSituation fighting = new(Dead: false, Health: [30000, 10000], InCombat: true, Location: default);

        // Run through Gas and Flashbang to reach Smoke.
        ability.Update(0.0, arc, fighting, world);
        ability.Update(2.0, arc, fighting, world);
        ability.Update(2.0, arc, fighting, world);
        ability.Update(2.5, arc, fighting, world);
        ability.Update(3.0, arc, fighting, world);
        ability.Update(6.0, arc, fighting, world);
        ability.Update(6.0, arc, fighting, world);
        ability.Update(8.0, arc, fighting, world);
        ability.Update(8.0, arc, fighting, world);
        ability.Update(9.0, arc, fighting, world);
        ability.Update(10.0, arc, fighting, world);
        ability.Update(13.0, arc, fighting, world);

        // Start Smoke wind-up and cancel before firing.
        ability.Update(13.0, arc, fighting, world);
        Assert.Equal("WindUp", ability.PhaseName);
        ability.Abandon(14.0, arc, world);
        Assert.Equal("WindDown", ability.PhaseName);

        // Must stay in cooldown for 30s from cancel (until 44.0).
        ability.Update(43.9, arc, fighting, world);
        Assert.Equal("WindDown", ability.PhaseName);
        ability.Update(44.0, arc, fighting, world);
        Assert.Equal("Idle", ability.PhaseName);
    }

    private sealed class StubSurroundings(int targetCount, ulong target, Vector3D targetLocation) : IArcSurroundings
    {
        private readonly IReadOnlyList<ArcSensedPlayer> _seen =
            [.. Enumerable.Range(0, targetCount).Select(i => new ArcSensedPlayer(target + (ulong)i, targetLocation, default, default, false, default, null))];

        public IReadOnlyList<ArcSensedPlayer> Players => _seen;
        public CollisionWorld? Collision => null;
        public ArcBlast? Blast => null;
        public IArcGrabs? Grabs => null;
        public ArcPose Pose(WorldArc arc) => throw new NotSupportedException();
        public bool IsWreck(WorldArc arc) => false;
        public bool Gone(int index) => false;
        public bool Abandoned(WorldArc arc) => false;
        public bool Asleep(WorldArc arc) => false;
        public ArcPerception Perception(WorldArc arc) => new(0, target, targetLocation, true, null, 0, null, false);
        public bool HeldIdle(WorldArc arc) => false;
        public void GiveBack(WorldArc arc, ArcForcedAlertness hold, ArcForcedAlertness? previous) { }
        public double Tilt(WorldArc arc) => 0;
        public bool UnderOpenSky(Vector3D place) => true;
        public int GroupThreat(WorldArc arc, int enough) => 0;
        public IReadOnlyList<ArcSensedPlayer> SeenBy(WorldArc arc) => _seen;
        public void Launch(WorldArc arc, ArcWeapon weapon, Vector3D muzzle, double now, ArcBulletFlight flight) => throw new NotSupportedException();
        public WorldMissile LaunchMissile(WorldArc arc, ArcWeapon weapon, Vector3D muzzle, Vector3 velocity, double now, ArcBulletFlight flight, Vector3D target = default) => throw new NotSupportedException();
        public void LaunchHoming(WorldArc arc, ArcWeapon weapon, Vector3D muzzle, double now, ArcHomingFlight flight) => throw new NotSupportedException();
        public ArcBlastHits? Reach(WorldArc arc, ArcExplosion explosion, Vector3D origin) => throw new NotSupportedException();
        public ArcBlastHits? WouldReach(WorldArc arc, ArcExplosion explosion, Vector3D origin) => throw new NotSupportedException();
        public void Hurt(WorldArc arc, ArcExplosion explosion, Vector3D origin, ArcBlastHits? hits, double now, ArcDamageType type) => throw new NotSupportedException();
        public void Explode(WorldArc arc, ArcExplosion explosion, double now) => throw new NotSupportedException();
        public void ExplodeLast(WorldArc arc, ArcExplosion explosion) => throw new NotSupportedException();
        public void BurnLast(ArcFlameHit hit) => throw new NotSupportedException();
        public void Land(ArcRamLanding landing) => throw new NotSupportedException();
        public void Land(ArcLaserLanding landing) => throw new NotSupportedException();
        public WorldScorch? Scorch(WorldArc arc, ArcLaserScorch scorch, ArcTargetBody body, Vector3D location, Double3 normal, double now) => throw new NotSupportedException();
        public void Land(ArcBumpLanding landing) => throw new NotSupportedException();
        public void Land(ArcBurnLanding landing) => throw new NotSupportedException();
        public void Land(ArcThrowLanding landing) => throw new NotSupportedException();
        public int Alert(WorldArc sender, ulong target, Vector3D place, ArcAlertSignalProfile profile, double now) => throw new NotSupportedException();
        public void CallIn(WorldArc caller, ArcArrivalProfile arrival, double roamRadius, ulong target, Vector3D targetPlace, double now, bool toItsSide) => throw new NotSupportedException();
        public void TakeOut(WorldArc arc, double now) => throw new NotSupportedException();
        public void LogPattern(WorldArc arc, ArcPatternSummary pattern) => throw new NotSupportedException();
        public void Log(string name, WorldArc arc, string what, double now) => throw new NotSupportedException();
    }
}
