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

/// <summary>Tests for the Matriarch gas grenade salvo helper and state machine.</summary>
public sealed class MatriarchSpecialAttacksTests
{
    [Theory]
    [InlineData(1, 3, false)]
    [InlineData(3, 3, false)]
    [InlineData(4, 6, true)]
    [InlineData(7, 6, true)]
    public void SelectSalvo_picks_rain1_or_rain2_for_gas(int targetCount, int expectedShots, bool expectedCrowded)
    {
        (MatriarchSalvoProfile gas, bool gasCrowded) = MatriarchAttackMath.SelectSalvo(
            MatriarchGasGrenade.Rain1,
            MatriarchGasGrenade.Rain2,
            targetCount);
        Assert.Equal(expectedShots, gas.NumberOfActivations);
        Assert.Equal(expectedCrowded, gasCrowded);
    }

    [Fact]
    public void Gas_salvo_locks_target_location_and_cycles_head_dispensers()
    {
        WorldArc arc = new(0, MatriarchArc.Class, 1, default, default);
        List<MatriarchAttackEvent> events = [];
        MatriarchSpecialAttacks ability = new(events.Add);
        Vector3D initialTarget = new(1000, 0, 0);
        StubSurroundings world = new(targetCount: 2, targetId: 42, targetLocation: initialTarget);
        ArcSituation fighting = new(Dead: false, Health: [30000, 10000], InCombat: true, Location: default);

        // Start Gas Grenade salvo (Rain 1: wind-up 2s, 3 shots spaced 0.5s, wind-down 3s).
        ability.Update(0.0, arc, fighting, world);
        Assert.Equal("WindUp", ability.PhaseName);
        Assert.Empty(events);

        ability.Update(1.9, arc, fighting, world);
        Assert.Empty(events);

        ability.Update(2.0, arc, fighting, world);
        ability.Update(2.0, arc, fighting, world);
        MatriarchAttackEvent firstEvent = Assert.Single(events);
        Assert.Equal(MatriarchAttackKind.GasGrenade, firstEvent.Attack);
        Assert.Equal("Head_Dispenser_1", firstEvent.MuzzleSocket);
        Assert.Equal(0, firstEvent.SalvoIndex);
        Assert.Equal(3, firstEvent.SalvoCount);
        Assert.Equal(initialTarget, firstEvent.TargetLocation);
        Assert.False(firstEvent.IsCrowdedSalvo);
        Assert.True(firstEvent.HasBallisticData);
        Assert.False(firstEvent.HasCloudData);

        ability.Update(2.5, arc, fighting, world);
        Assert.Equal("Head_Dispenser_2", events[1].MuzzleSocket);
        Assert.Equal(initialTarget, events[1].TargetLocation);
        ability.Update(3.0, arc, fighting, world);
        Assert.Equal("Head_Dispenser_3", events[2].MuzzleSocket);
        Assert.Equal(initialTarget, events[2].TargetLocation);
        Assert.Equal("WindDown", ability.PhaseName);

        // Wind-down completes at 3.0 + 3.0 = 6.0.
        ability.Update(5.9, arc, fighting, world);
        Assert.Equal("WindDown", ability.PhaseName);
        ability.Update(6.0, arc, fighting, world);
        Assert.Equal("Idle", ability.PhaseName);
    }

    [Fact]
    public void Crowded_gas_salvo_cycles_all_four_head_dispensers()
    {
        WorldArc arc = new(0, MatriarchArc.Class, 1, default, default);
        List<MatriarchAttackEvent> events = [];
        MatriarchSpecialAttacks ability = new(events.Add);
        StubSurroundings world = new(targetCount: 4, targetId: 42, targetLocation: new Vector3D(1000, 0, 0));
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

    private sealed class StubSurroundings(int targetCount, ulong targetId, Vector3D targetLocation) : IArcSurroundings
    {
        public IReadOnlyList<ArcSensedPlayer> Players { get; } =
            [.. Enumerable.Range(0, targetCount).Select(i => new ArcSensedPlayer(targetId + (ulong)i, targetLocation, default, default, false, default, null))];
        public CollisionWorld? Collision => null;
        public ArcBlast? Blast => null;
        public IArcGrabs? Grabs => null;
        public ArcPose Pose(WorldArc arc) => throw new NotSupportedException();
        public bool IsWreck(WorldArc arc) => false;
        public bool Gone(int index) => false;
        public bool Abandoned(WorldArc arc) => false;
        public bool Asleep(WorldArc arc) => false;
        public ArcPerception Perception(WorldArc arc) => new(0, targetId, targetLocation, true, null, 0, null, false);
        public bool HeldIdle(WorldArc arc) => false;
        public void GiveBack(WorldArc arc, ArcForcedAlertness hold, ArcForcedAlertness? previous) { }
        public double Tilt(WorldArc arc) => 0;
        public bool UnderOpenSky(Vector3D place) => true;
        public int GroupThreat(WorldArc arc, int enough) => 0;
        public IReadOnlyList<ArcSensedPlayer> SeenBy(WorldArc arc) => Players;
        public void Launch(WorldArc arc, ArcWeapon weapon, Vector3D muzzle, double now, ArcBulletFlight flight) => throw new NotSupportedException();
        public WorldMissile LaunchMissile(WorldArc arc, ArcWeapon weapon, Vector3D muzzle, Vector3 velocity, double now, ArcBulletFlight flight, Vector3D target = default) => throw new NotSupportedException();
        public void Kick(WorldArc arc, int muzzle) => throw new NotSupportedException();
        public void Recoil(WorldArc arc, Double3 muzzle, Double3 place, double speed) => throw new NotSupportedException();
        public bool ThrownNear(WorldArc arc, double distance, double speed) => false;
        public void LaunchHoming(WorldArc arc, ArcWeapon weapon, Vector3D muzzle, double now, ArcHomingFlight flight) => throw new NotSupportedException();
        public ArcBlastHits Reach(WorldArc arc, ArcExplosion explosion, Vector3D origin) => throw new NotSupportedException();
        public ArcBlastHits WouldReach(WorldArc arc, ArcExplosion explosion, Vector3D origin) => throw new NotSupportedException();
        public void Hurt(WorldArc arc, ArcExplosion explosion, Vector3D origin, ArcBlastHits? hits, double now, ArcDamageType type) => throw new NotSupportedException();
        public void Explode(WorldArc arc, ArcExplosion explosion, double now) => throw new NotSupportedException();
        public void ExplodeLast(WorldArc arc, ArcExplosion explosion) => throw new NotSupportedException();
        public void BurnLast(ArcFlameHit hit) => throw new NotSupportedException();
        public void Land(ArcRamLanding landing) => throw new NotSupportedException();
        public void Land(ArcLaserLanding landing) => throw new NotSupportedException();
        public WorldScorch Scorch(WorldArc arc, ArcLaserScorch scorch, ArcTargetBody body, Vector3D location, Double3 normal, double now) => throw new NotSupportedException();
        public void Land(ArcBumpLanding landing) => throw new NotSupportedException();
        public void Land(ArcBurnLanding landing) => throw new NotSupportedException();
        public void Land(ArcThrowLanding landing) => throw new NotSupportedException();
        public int Alert(WorldArc sender, ulong target, Vector3D place, ArcAlertSignalProfile profile, double now) => throw new NotSupportedException();
        public int Tell(WorldArc sender, ulong target, Vector3D place, double range, double awareness, double now) => throw new NotSupportedException();
        public IReadOnlyList<ReachedPlayer> Near(Vector3D origin, double radius) => [];
        public double? LayMine(WorldArc arc, ArcMineLayer layer, Vector3D from, Vector3 velocity, double now) => throw new NotSupportedException();
        public void TimeOutMines(WorldArc arc, double now) => throw new NotSupportedException();
        public void ThrowPod(WorldArc arc, ArcTrailStrike strike, Vector3D from, Vector3D velocity, ulong target, Vector3D targetAt, double now) => throw new NotSupportedException();
        public void CallIn(WorldArc caller, ArcArrivalProfile arrival, double roamRadius, ulong target, Vector3D targetPlace, double now, bool toItsSide) => throw new NotSupportedException();
        public void TakeOut(WorldArc arc, double now) => throw new NotSupportedException();
        public void LogPattern(WorldArc arc, ArcPatternSummary pattern) => throw new NotSupportedException();
        public void Log(string name, WorldArc arc, string what, double now) => throw new NotSupportedException();
    }
}
