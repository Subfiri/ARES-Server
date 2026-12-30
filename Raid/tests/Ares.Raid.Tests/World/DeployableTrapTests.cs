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
        WorldMines mines = new(null, new MineRules(16, 10000, 1, false, new ArcStunRules(7, 0.3), true), () => near, (a, b) => a == b || (a == Owner && b == Mate), (_, _) => true, bursts.Add);

        DeployableTrapDefinition firework = FireworkBox();
        RaidMine placed = mines.PlaceTrap(
            new RoundShooter(Owner, 10, 100, default, false),
            new PlacedTrap(firework, new DeployPlacement(default, default), 0),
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

    [Fact]
    public void Firework_box_volley_fires_sequential_rockets_after_remote_trigger()
    {
        List<RaidMine> bursts = [];
        WorldMines mines = new(null, new MineRules(16, 10000, 1, false, new ArcStunRules(7, 0.3), true), () => [], (a, b) => a == b, (_, _) => true, bursts.Add);

        RaidMine placed = mines.PlaceTrap(
            new RoundShooter(Owner, 10, 100, default, false),
            new PlacedTrap(FireworkBox(), new DeployPlacement(default, default), 0),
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
