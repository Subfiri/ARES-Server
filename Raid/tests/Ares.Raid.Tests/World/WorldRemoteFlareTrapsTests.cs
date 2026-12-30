using Ares.Raid.World.Actors;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.Tests.World;

/// <summary>Lifecycle tests for <see cref="WorldRemoteFlareTraps"/> using real extracted <c>DA_Item_Deployable_RemoteFlareTrap</c> data.</summary>
public sealed class WorldRemoteFlareTrapsTests
{
    private const long Owner = 1;
    private const long Mate = 2;
    private const long Stranger = 3;

    // Exact extracted values from Arc Raiders Paks via PR #141 DeployableTrapReader.
    private static DeployableTrapDefinition RemoteFlareTrap() => new(
        "DA_Item_Deployable_RemoteFlareTrap",
        "/Game/Pioneer/Items/Deployables/RemoteFlareTrap/BP_Item_Deployable_RemoteFlareTrap.BP_Item_Deployable_RemoteFlareTrap_C",
        1117029558,
        "/Game/Pioneer/Items/Deployables/RemoteFlareTrap/BP_WItem_Deployable_RemoteFlareTrap.BP_WItem_Deployable_RemoteFlareTrap_C",
        HoldDuration: 1,
        Cooldown: 0.5,
        ConsumedOnUse: true,
        WalkOnPrimaryUse: true,
        BlockSprintDuringPrimaryUse: true,
        Placement: new DeployPlacementRules(400, AlignToSurface: true, AlignWithAim: true, LevelOnly: true, MostSlope: 45, GroundTrace: 150, SurfaceOffset: 0),
        ServerTriggers:
        [
            new DeployableTrapTriggerStep("OnDetonationEnd", "Manual", 0),
            new DeployableTrapTriggerStep("WORLDITEM_RemoteUse", "Manual", 0),
            new DeployableTrapTriggerStep("OnDetonationStart", "Manual", 0.5),
            new DeployableTrapTriggerStep("OnEffectSpawn", "Manual", 0),
            new DeployableTrapTriggerStep("OnDead", "GameplayTag", 0),
            new DeployableTrapTriggerStep("OnDisarmed", "Manual", 0),
        ],
        MaxHealth: 15,
        FriendlyFire: true);

    private static bool Friends(long a, long b) => a == b || (a == Owner && b == Mate);

    [Fact]
    public void Remote_flare_trap_matches_guard_and_incomplete_definitions_are_rejected()
    {
        DeployableTrapDefinition flare = RemoteFlareTrap();
        Assert.True(WorldRemoteFlareTraps.IsRemoteFlareTrap(flare));
        Assert.False(WorldRemoteFlareTraps.IsRemoteFlareTrap(flare with { MaxHealth = null }));
        Assert.False(WorldRemoteFlareTraps.IsRemoteFlareTrap(flare with { ServerTriggers = [] }));
        Assert.Throws<ArgumentException>(() =>
            new WorldRemoteFlareTraps(Friends, _ => { }).Place(flare with { MaxHealth = null }, new RoundShooter(Owner, 10, 100, default, false), default, default, 0));
    }

    [Fact]
    public void Owner_remote_trigger_waits_for_detonation_delay_then_detonates()
    {
        List<RaidRemoteFlareTrap> detonated = [];
        WorldRemoteFlareTraps traps = new(Friends, detonated.Add);
        RaidRemoteFlareTrap placed = traps.Place(RemoteFlareTrap(), new RoundShooter(Owner, 10, 100, default, false), default, default, world: 10);

        Assert.Equal(RemoteFlareTrapPhase.Standing, placed.Phase);
        Assert.Equal(15, placed.Health);
        Assert.Equal(0.5, placed.DetonationDelay);

        // Non-owner cannot remotely trigger.
        Assert.False(traps.RemoteTrigger(0, Stranger, 11));
        Assert.False(traps.RemoteTrigger(0, Mate, 11));
        Assert.Equal(RemoteFlareTrapPhase.Standing, traps.All[0].Phase);

        // Owner triggers; waits for OnDetonationStart.WithDelay (0.5 s).
        Assert.True(traps.RemoteTrigger(0, Owner, 11));
        Assert.Equal(RemoteFlareTrapPhase.Detonating, traps.All[0].Phase);
        traps.Advance(11.4);
        Assert.Empty(detonated);

        traps.Advance(11.5);
        RaidRemoteFlareTrap fired = Assert.Single(detonated);
        Assert.Equal(RemoteFlareTrapPhase.Detonated, fired.Phase);
        Assert.True(fired.Gone);
        Assert.Empty(traps.Live);
    }

    [Fact]
    public void Disarm_prevents_detonation_and_lethal_damage_removes_cleanly()
    {
        List<RaidRemoteFlareTrap> detonated = [];
        WorldRemoteFlareTraps traps = new(Friends, detonated.Add);
        traps.Place(RemoteFlareTrap(), new RoundShooter(Owner, 10, 100, default, false), default, default, world: 0);

        Assert.True(traps.Disarm(0, 1));
        Assert.Equal(RemoteFlareTrapPhase.Disarmed, traps.All[0].Phase);
        Assert.False(traps.RemoteTrigger(0, Owner, 2));

        Assert.True(traps.Hit(0, 15, Stranger, 3));
        Assert.Equal(RemoteFlareTrapPhase.Removed, traps.All[0].Phase);
        Assert.Empty(traps.Live);
        traps.Advance(10);
        Assert.Empty(detonated);
    }

    [Fact]
    public void Lethal_damage_while_standing_triggers_detonation_and_honors_friendly_fire()
    {
        List<RaidRemoteFlareTrap> detonated = [];
        WorldRemoteFlareTraps traps = new(Friends, detonated.Add);
        traps.Place(RemoteFlareTrap(), new RoundShooter(Owner, 10, 100, default, false), default, default, world: 0);
        traps.Place(RemoteFlareTrap() with { FriendlyFire = false }, new RoundShooter(Owner, 10, 100, default, false), default, default, world: 0);

        // FriendlyFire = true allows squadmate damage to trigger OnDead -> Detonating.
        Assert.True(traps.Hit(0, 10, Mate, 1));
        Assert.Equal(5, traps.All[0].Health);
        Assert.True(traps.Hit(0, 5, Mate, 2));
        Assert.Equal(RemoteFlareTrapPhase.Detonating, traps.All[0].Phase);
        traps.Advance(2.5);
        Assert.Single(detonated);

        // FriendlyFire = false rejects squadmate damage.
        Assert.False(traps.Hit(1, 15, Mate, 3));
        Assert.Equal(15, traps.All[1].Health);
        Assert.Equal(RemoteFlareTrapPhase.Standing, traps.All[1].Phase);
    }
}
