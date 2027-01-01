using Ares.Common.Game.Inventory;
using Ares.Common.Game.Players;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Inventory;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Physics;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>Stationary health-triggered deployable traps (backed by real extracted <c>DA_Item_RemoteTrap_FireworkBox</c> data).</summary>
public sealed class DeployableTrapTests
{
    private const long Owner = 1;
    private const long Mate = 2;
    private const long Stranger = 3;

    // Exact extracted values from Arc Raiders Paks via PR #141's DeployableTrapReader.
    private static DeployableTrapDefinition FireworkBox() => new(
        "DA_Item_RemoteTrap_FireworkBox",
        "/Game/Pioneer/Items/Deployables/RemoteTrap_FireworkBox/BP_Item_RemoteTrap_FireworkBox.BP_Item_RemoteTrap_FireworkBox_C",
        -1616698820,
        "/Game/Pioneer/Items/Deployables/RemoteTrap_FireworkBox/BP_WItem_RemoteTrap_FireworkBox.BP_WItem_RemoteTrap_FireworkBox_C",
        HoldDuration: 1,
        Cooldown: 0.5,
        ConsumedOnUse: true,
        WalkOnPrimaryUse: false,
        BlockSprintDuringPrimaryUse: true,
        Placement: new DeployPlacementRules(300, AlignToSurface: true, AlignWithAim: true, LevelOnly: false, MostSlope: 45, GroundTrace: 0, SurfaceOffset: 0),
        ServerTriggers: [new DeployableTrapTriggerStep("OnHealthDepleted", "GameplayTag", 0)],
        MaxHealth: 5,
        FriendlyFire: true,
        Blast: new JumpMineBlast(
            new BlastArea(
                "/Game/Pioneer/Items/Deployables/RemoteTrap_FireworkBox/GETT_RemoteTrap_FireworkBox.GETT_RemoteTrap_FireworkBox_C",
                500,
                [],
                Occluded: true),
            HurtsOwner: true,
            Effects: [],
            Damage: new ArcAttackDamage(ArcDamageType.Explosive, 50)),
        Push: new JumpMinePush(ForceMagnitude.Small, ForceMagnitude.Small, Weakens: true));

    [Fact]
    public void Firework_box_is_accepted_as_health_triggered_trap_and_incomplete_traps_are_rejected()
    {
        DeployableTrapDefinition firework = FireworkBox();
        Assert.True(ItemTraitsTable.IsHealthTriggeredTrap(firework));
        Assert.False(ItemTraitsTable.IsHealthTriggeredTrap(firework with { MaxHealth = null }));
        Assert.False(ItemTraitsTable.IsHealthTriggeredTrap(firework with { ServerTriggers = [] }));
        Assert.False(ItemTraitsTable.IsHealthTriggeredTrap(firework with { Blast = null, Push = null, Leaves = null }));
    }

    [Fact]
    public void Hand_item_use_exposes_real_firework_box_hold_cooldown_and_consume_flags()
    {
        DeployableTrapDefinition firework = FireworkBox();
        HandItemUse? use = HandItemUse.Of(new ItemTraits(42) { Trap = firework });
        Assert.NotNull(use);
        Assert.True(use.PutsDown);
        Assert.Equal(firework, use.Trap);
        Assert.Equal(1, use.HoldDuration);
        Assert.Equal(0.5, use.Cooldown);
        Assert.True(use.Consumes);
        Assert.False(use.WalkOnPrimaryUse);
        Assert.True(use.BlockSprintDuringPrimaryUse);
    }

    [Fact]
    public void Firework_box_ignores_proximity_and_disarm_and_bursts_in_place_when_health_is_depleted()
    {
        List<RaidMine> bursts = [];
        List<MineVisitor> near = [new(Stranger, new Vector3D(50, 0, 80), 40, 80, 400)];
        WorldMines mines = new(null, new MineRules(16, 10000, 1, false, new ArcStunRules(7, 7, 0.3), true), () => near, (a, b) => a == b || (a == Owner && b == Mate), (_, _) => true, bursts.Add);

        DeployableTrapDefinition firework = FireworkBox();
        RaidMine placed = mines.PlaceTrap(
            new RoundShooter(Owner, 10, 100, default, false),
            new PlacedTrap(firework, TrapKind.Fireworks, new DeployPlacement(default, default), 0),
            world: 0);

        Assert.True(placed.IsStationary);
        Assert.Equal(firework.TechnicalName, placed.TechnicalName);
        Assert.Equal(firework.ActorClass, placed.ActorClass);
        Assert.Equal(5, placed.Health);
        Assert.True(placed.FriendlyFire);
        Assert.Equal(50, placed.BurstEffect.Blast?.Damage?.Amount);
        Assert.Equal(500, placed.BurstEffect.Blast?.Area.Radius);

        // Stationary traps never proximity-trigger or disarm (no OnDisarmed trigger).
        mines.Advance(10);
        Assert.Equal(MinePhase.Standing, mines.All[0].Phase);
        Assert.Empty(bursts);
        Assert.False(mines.Disarm(0, 10));
        Assert.Equal(MinePhase.Standing, mines.All[0].Phase);

        // Partial damage keeps the trap standing.
        Assert.True(mines.Hit(0, 3, Mate, 11));
        Assert.Equal(2, mines.All[0].Health);
        Assert.Equal(MinePhase.Standing, mines.All[0].Phase);
        Assert.Empty(bursts);

        // Lethal friendly-fire hit bursts immediately in place without jumping or flying.
        Assert.True(mines.Hit(0, 2, Mate, 12));
        RaidMine burst = Assert.Single(bursts);
        Assert.Equal(MinePhase.Burst, burst.Phase);
        Assert.Equal(0, burst.Flown);
        Assert.Equal(12, burst.Since);
        Assert.True(burst.Gone);
        Assert.Empty(mines.Live);
    }

    // Exact extracted values from Arc Raiders Paks via PR #141 + #753 DeployableTrapReader.
    private static DeployableTrapDefinition TeslaCoil() => new(
        "DA_Item_EmitterTrap_TeslaCoil",
        "/Game/Pioneer/Items/Deployables/EmitterTrap_TeslaCoil_01/BP_Item_EmitterTrap_TeslaCoil.BP_Item_EmitterTrap_TeslaCoil_C",
        -828273506,
        "/Game/Pioneer/Items/Deployables/EmitterTrap_TeslaCoil_01/BP_WItem_EmitterTrap_TeslaCoil.BP_WItem_EmitterTrap_TeslaCoil_C",
        HoldDuration: 1,
        Cooldown: 0.5,
        ConsumedOnUse: true,
        WalkOnPrimaryUse: true,
        BlockSprintDuringPrimaryUse: true,
        Placement: new DeployPlacementRules(300, AlignToSurface: true, AlignWithAim: true, LevelOnly: false, MostSlope: 45, GroundTrace: 300, SurfaceOffset: 0),
        ServerTriggers:
        [
            new DeployableTrapTriggerStep("OnHealthDepleted_Server", "GameplayTag", 0),
            new DeployableTrapTriggerStep("DestroyActor_Server", "Manual", 0.10000000149011612),
            new DeployableTrapTriggerStep("OnDisarmed", "Manual", 0),
        ],
        MaxHealth: 40,
        FriendlyFire: true,
        Blast: new JumpMineBlast(
            new BlastArea(
                "/Game/Pioneer/Items/Deployables/EmitterTrap_TeslaCoil_01/GETT_EmitterTrap_TeslaCoil.GETT_EmitterTrap_TeslaCoil_C",
                50,
                [],
                Occluded: true),
            HurtsOwner: true,
            Effects:
            [
                "/Game/Pioneer/Items/Deployables/EmitterTrap_TeslaCoil_01/GE_EmitterTrap_TeslaCoil.GE_EmitterTrap_TeslaCoil_C",
                "/Game/Pioneer/Items/Deployables/EmitterTrap_TeslaCoil_01/GE_Stun_Initial_EmitterTrap_TeslaCoil.GE_Stun_Initial_EmitterTrap_TeslaCoil_C",
                "/Game/Pioneer/Enemies/Shared/Effects/StunHitGameplayEffects/GE_ArcStunHit_Low.GE_ArcStunHit_Low_C",
            ],
            Damage: new ArcAttackDamage((ArcDamageType)3, 3)),
        ArmingTime: 3,
        EffectApplicationInterval: 0.5,
        ShouldTargetOwner: true,
        SelfDamagePerZap: 1,
        ZapEffect: "/Game/Pioneer/Items/Deployables/EmitterTrap_TeslaCoil_01/GE_EmitterTrap_TeslaCoil.GE_EmitterTrap_TeslaCoil_C",
        SelfDamageTargetType: "/Game/Pioneer/Items/Deployables/EmitterTrap_TeslaCoil_01/GETT_EmitterTrap_TeslaCoil.GETT_EmitterTrap_TeslaCoil_C");

    [Fact]
    public void Tesla_coil_is_accepted_as_emitter_trap_and_incomplete_emitters_are_rejected()
    {
        DeployableTrapDefinition coil = TeslaCoil();
        Assert.True(ItemTraitsTable.IsEmitterTrap(coil));
        Assert.False(ItemTraitsTable.IsEmitterTrap(coil with { ArmingTime = null }));
        Assert.False(ItemTraitsTable.IsEmitterTrap(coil with { EffectApplicationInterval = null }));
        Assert.False(ItemTraitsTable.IsEmitterTrap(coil with { Blast = null }));
    }

    [Fact]
    public void Tesla_coil_arms_pulses_with_self_damage_and_cleans_up_at_zero_health()
    {
        List<RaidMine> pulses = [];
        WorldMines mines = new(null, new MineRules(16, 10000, 1, false, new ArcStunRules(7, 7, 0.3), true), () => [], (a, b) => a == b, (_, _) => true, pulses.Add);

        DeployableTrapDefinition coil = TeslaCoil();
        RaidMine placed = mines.PlaceTrap(
            new RoundShooter(Owner, 10, 100, default, false),
            new PlacedTrap(coil, TrapKind.SurgeCoil, new DeployPlacement(default, default), 0),
            world: 10);

        Assert.True(placed.IsStationary);
        Assert.True(placed.IsEmitter);
        Assert.Equal(40, placed.Health);
        Assert.Equal(13, placed.NextPulseAt);
        Assert.Equal(3, placed.BurstEffect.Blast?.Damage?.Amount);
        Assert.Equal(50, placed.BurstEffect.Blast?.Area.Radius);

        // Before ArmingTime (3s), no pulses fire.
        mines.Advance(12.9);
        Assert.Empty(pulses);
        Assert.Equal(40, mines.All[0].Health);

        // At t=13.0, first zap fires and self-damage reduces health by 1.
        mines.Advance(13.0);
        Assert.Single(pulses);
        Assert.Equal(39, mines.All[0].Health);
        Assert.Equal(MinePhase.Standing, mines.All[0].Phase);
        Assert.Equal(13.5, mines.All[0].NextPulseAt);

        // At t=14.0, two more zaps have fired (13.5 and 14.0).
        mines.Advance(14.0);
        Assert.Equal(3, pulses.Count);
        Assert.Equal(37, mines.All[0].Health);

        // Remaining 37 zaps deplete health to 0 and remove the coil.
        mines.Advance(32.5);
        Assert.Equal(40, pulses.Count);
        Assert.Equal(0, mines.All[0].Health);
        Assert.Equal(MinePhase.Removed, mines.All[0].Phase);
        Assert.Empty(mines.Live);
    }

    [Fact]
    public void Tesla_coil_can_be_disarmed_and_stops_pulsing()
    {
        List<RaidMine> pulses = [];
        WorldMines mines = new(null, new MineRules(16, 10000, 1, false, new ArcStunRules(7, 7, 0.3), true), () => [], (a, b) => a == b, (_, _) => true, pulses.Add);

        mines.PlaceTrap(
            new RoundShooter(Owner, 10, 100, default, false),
            new PlacedTrap(TeslaCoil(), TrapKind.SurgeCoil, new DeployPlacement(default, default), 0),
            world: 0);

        Assert.True(mines.Disarm(0, 1));
        Assert.Equal(MinePhase.Disarmed, mines.All[0].Phase);
        mines.Advance(10);
        Assert.Empty(pulses);
    }

    [Fact]
    public void Tesla_coil_is_accepted_by_item_traits_and_hand_item_use()
    {
        DeployableTrapDefinition coil = TeslaCoil();
        Assert.True(ItemTraitsTable.IsEmitterTrap(coil));
        Assert.True(ItemTraitsTable.IsHealthTriggeredTrap(coil with { ServerTriggers = [new DeployableTrapTriggerStep("OnHealthDepleted_Server", "GameplayTag", 0)] }));

        HandItemUse? use = HandItemUse.Of(new ItemTraits(99) { Trap = coil });
        Assert.NotNull(use);
        Assert.True(use.PutsDown);
        Assert.Equal(coil, use.Trap);
    }

    [Fact]
    public void Firework_box_volley_fires_sequential_rockets_after_remote_trigger()
    {
        List<RaidMine> bursts = [];
        WorldMines mines = new(null, new MineRules(16, 10000, 1, false, new ArcStunRules(7, 7, 0.3), true), () => [], (a, b) => a == b, (_, _) => true, bursts.Add);

        RaidMine placed = mines.PlaceTrap(
            new RoundShooter(Owner, 10, 100, default, false),
            new PlacedTrap(FireworkBox(), TrapKind.Fireworks, new DeployPlacement(default, default), 0),
            world: 0,
            volley: new TrapVolley(RocketsToFire: 3, FirstRocketDelay: 1.0, DelayBetweenRockets: 0.5, ExplosiveRockets: 1));

        Assert.False(placed.IsFiring);
        Assert.Equal(1, mines.TriggerRemote(Owner, world: 10));
        Assert.True(mines.All[0].IsFiring);

        mines.Advance(10.9);
        Assert.Empty(bursts);
        mines.Advance(11.0);
        Assert.Single(bursts);
        mines.Advance(11.5);
        Assert.Equal(2, bursts.Count);
        mines.Advance(12.0);
        Assert.Equal(3, bursts.Count);
        Assert.True(mines.All[0].Gone);
    }
}
