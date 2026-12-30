using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>Tests for <see cref="FireworkBoxTraps"/> multi-burst cadence, decoy sound pings, and burn hazard radius.</summary>
public sealed class FireworkBoxTrapTests
{
    private static DeployableTrapDefinition SampleTrap(double blastRadius = 500, double blastDamage = 5, double maxHealth = 20) =>
        new(
            TechnicalName: "DA_Item_RemoteTrap_FireworkBox",
            ItemClass: "/Game/Pioneer/Items/Deployables/RemoteTrap_FireworkBox/BP_Item_RemoteTrap_FireworkBox",
            AssetId: 1001,
            ActorClass: "/Game/Pioneer/Items/Deployables/RemoteTrap_FireworkBox/BP_WItem_RemoteTrap_FireworkBox",
            HoldDuration: 0.5,
            Cooldown: 1.0,
            ConsumedOnUse: true,
            WalkOnPrimaryUse: false,
            BlockSprintDuringPrimaryUse: true,
            Placement: new DeployPlacementRules(300),
            ServerTriggers: [],
            MaxHealth: maxHealth,
            Blast: new JumpMineBlast(
                new BlastArea("GETT_RemoteTrap_Firework", blastRadius, [], Occluded: true),
                HurtsOwner: true,
                Effects: [],
                Damage: new ArcAttackDamage(ArcDamageType.Explosive, blastDamage)));

    [Fact]
    public void BurstsFireAtExtractedCadenceWithSoundPingAndBurnRadius()
    {
        List<FireworkBurstEvent> bursts = [];
        FireworkBoxTraps traps = new(bursts.Add);
        DeployableTrapDefinition trap = SampleTrap(blastRadius: 500, blastDamage: 5);
        FireworkBoxCadence cadence = FireworkBoxCadence.FromTrap(
            trap,
            rocketsToFire: 4,
            firstRocketDelay: 0.5,
            delayBetweenRockets: 0.75,
            soundPingRadius: 3000);

        FireworkBoxTrap placed = traps.Place(trap, cadence, owner: 42, new Vector3D(100, 200, 0), default, world: 10.0);
        Assert.Equal(FireworkBoxPhase.Standing, placed.Phase);

        Assert.Equal(1, traps.TriggerRemote(owner: 42, world: 12.0));
        Assert.Equal(FireworkBoxPhase.Firing, traps.All[placed.Index].Phase);
        Assert.Equal(12.5, traps.All[placed.Index].NextBurstAt!.Value, precision: 6);

        // Before first burst due.
        traps.Advance(12.49);
        Assert.Empty(bursts);

        // First burst due at 12.5.
        traps.Advance(12.5);
        Assert.Single(bursts);
        Assert.Equal(1, bursts[0].BurstNumber);
        Assert.Equal(12.5, bursts[0].At, precision: 6);
        Assert.Equal(3000, bursts[0].SoundPingRadius);
        Assert.Equal(500, bursts[0].BurnRadius);
        Assert.Equal(5, bursts[0].BurnDamage);
        Assert.False(bursts[0].IsFinal);

        // Second burst due at 13.25.
        traps.Advance(13.24);
        Assert.Single(bursts);
        traps.Advance(13.25);
        Assert.Equal(2, bursts.Count);
        Assert.Equal(13.25, bursts[1].At, precision: 6);

        // Catch-up tick fires remaining bursts (14.0, 14.75) at their exact scheduled times.
        traps.Advance(20.0);
        Assert.Equal(4, bursts.Count);
        Assert.Equal(14.0, bursts[2].At, precision: 6);
        Assert.Equal(14.75, bursts[3].At, precision: 6);
        Assert.True(bursts[3].IsFinal);
        Assert.Equal(FireworkBoxPhase.Completed, traps.All[placed.Index].Phase);
        Assert.Empty(traps.Live);
    }

    [Fact]
    public void TriggerRemoteOnlyTriggersOwnersTraps()
    {
        FireworkBoxTraps traps = new();
        DeployableTrapDefinition trap = SampleTrap();
        FireworkBoxCadence cadence = FireworkBoxCadence.FromTrap(trap, 2, 0.25, 0.5, 2500);

        FireworkBoxTrap first = traps.Place(trap, cadence, owner: 1, default, default, world: 0);
        FireworkBoxTrap second = traps.Place(trap, cadence, owner: 2, default, default, world: 0);

        Assert.Equal(1, traps.TriggerRemote(owner: 1, world: 1.0));
        Assert.Equal(FireworkBoxPhase.Firing, traps.All[first.Index].Phase);
        Assert.Equal(FireworkBoxPhase.Standing, traps.All[second.Index].Phase);
    }

    [Fact]
    public void BurnRadiusChecksExactBoundary()
    {
        FireworkBurstEvent burst = new(0, 1, 1, new Vector3D(0, 0, 0), 1.0, SoundPingRadius: 3000, BurnRadius: 500, BurnDamage: 5, IsFinal: true);

        Assert.True(FireworkBoxTraps.IsInBurnRadius(burst, new Vector3D(0, 0, 0)));
        Assert.True(FireworkBoxTraps.IsInBurnRadius(burst, new Vector3D(300, 400, 0)));
        Assert.False(FireworkBoxTraps.IsInBurnRadius(burst, new Vector3D(300, 401, 0)));
    }

    [Fact]
    public void DestroyingTrapHaltsRemainingBursts()
    {
        List<FireworkBurstEvent> bursts = [];
        FireworkBoxTraps traps = new(bursts.Add);
        DeployableTrapDefinition trap = SampleTrap(maxHealth: 20);
        FireworkBoxCadence cadence = FireworkBoxCadence.FromTrap(trap, 3, 0.5, 0.5, 2500);

        FireworkBoxTrap box = traps.Place(trap, cadence, owner: 7, default, default, world: 0);
        Assert.True(traps.Trigger(box.Index, world: 1.0));
        traps.Advance(1.5);
        Assert.Single(bursts);

        Assert.False(traps.Hit(box.Index, damage: 10));
        Assert.True(traps.Hit(box.Index, damage: 10));
        Assert.Equal(FireworkBoxPhase.Destroyed, traps.All[box.Index].Phase);
        Assert.Empty(traps.Live);

        traps.Advance(10.0);
        Assert.Single(bursts);
    }
}
