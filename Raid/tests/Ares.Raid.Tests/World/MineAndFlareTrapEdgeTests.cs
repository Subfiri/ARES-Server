using Ares.Common.Game.Players;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Inventory;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

public sealed class MineAndFlareTrapEdgeTests
{
    private static readonly RoundShooter s_owner = new(Id: 1, Pawn: 10, Target: 100, Location: new Vector3D(0, 0, 0), Vanished: false);

    private static readonly MineRules s_rules = new(
        Most: 8,
        CullDistance: 5000,
        JumpSlowing: 0.5,
        PushesThroughWalls: false,
        ArcStun: new ArcStunRules(Seconds: 2.0, CoilSeconds: 2.0, Thrust: 0.25),
        GasThroughWalls: false);

    private static DeployableTrapDefinition MakeTrap(double? maxHealth = 30) => new(
        TechnicalName: "DA_Item_Deployable_TestTrap",
        ItemClass: "TestTrap",
        AssetId: 1,
        ActorClass: "BP_TestTrap_C",
        HoldDuration: 0,
        Cooldown: 0,
        ConsumedOnUse: true,
        WalkOnPrimaryUse: true,
        BlockSprintDuringPrimaryUse: false,
        Placement: new DeployPlacementRules(Range: 300),
        ServerTriggers: [],
        MaxHealth: maxHealth);

    private static DeployableTrapDefinition MakeRemoteFlareTrap(double maxHealth = 30) => new(
        TechnicalName: "DA_Item_Deployable_RemoteFlareTrap",
        ItemClass: "RemoteFlareTrap",
        AssetId: 2,
        ActorClass: "BP_RemoteFlareTrap_C",
        HoldDuration: 0,
        Cooldown: 0,
        ConsumedOnUse: true,
        WalkOnPrimaryUse: true,
        BlockSprintDuringPrimaryUse: false,
        Placement: new DeployPlacementRules(Range: 300),
        ServerTriggers:
        [
            new DeployableTrapTriggerStep(OptionalName: "WORLDITEM_RemoteUse"),
            new DeployableTrapTriggerStep(OptionalName: WorldRemoteFlareTraps.OnDetonationStart, WithDelay: 0.5),
            new DeployableTrapTriggerStep(OptionalName: "OnDetonationEnd"),
            new DeployableTrapTriggerStep(OptionalName: "OnDead"),
        ],
        MaxHealth: maxHealth);

    private static StepOnMine MakeStepOnMine(double health = 25) => new(
        Class: "BP_BuriedMine_C",
        CountdownSeconds: 1.5,
        Health: health,
        Touch: new MineTouch(new Vector3D(0, 0, 0), Radius: 50, HalfHeight: 20),
        Disarm: default,
        DisarmPlace: default!,
        Blast: default!,
        BlastOffset: new Vector3D(0, 0, 0),
        Damage: default!);

    [Theory]
    [InlineData(0.0)]
    [InlineData(-10.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void WorldMines_PlaceTrap_RejectsInvalidMaxHealth(double invalidHealth)
    {
        WorldMines mines = new(null, s_rules, () => [], (_, _) => false, (_, _) => true, _ => { });
        PlacedTrap placed = new(MakeTrap(invalidHealth), TrapKind.RemoteFlare, new DeployPlacement(new Vector3D(0, 0, 0), new Rotator(0, 0, 0)), Frame: 1);

        Assert.Throws<ArgumentException>(() => mines.PlaceTrap(s_owner, placed, world: 0));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-5.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void WorldMines_Hit_IgnoresInvalidDamageAndPreservesHealth(double invalidDamage)
    {
        WorldMines mines = new(null, s_rules, () => [], (_, _) => false, (_, _) => true, _ => { });
        PlacedTrap placed = new(MakeTrap(30), TrapKind.RemoteFlare, new DeployPlacement(new Vector3D(0, 0, 0), new Rotator(0, 0, 0)), Frame: 1);
        RaidMine mine = mines.PlaceTrap(s_owner, placed, world: 0);

        Assert.False(mines.Hit(mine.Index, invalidDamage, by: 2, world: 1));
        Assert.Equal(30, mines.All[mine.Index].Health);
        Assert.Equal(MinePhase.Standing, mines.All[mine.Index].Phase);

        Assert.True(mines.Hit(mine.Index, 30, by: 2, world: 2));
        Assert.Equal(MinePhase.Burst, mines.All[mine.Index].Phase);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-5.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void RemoteFlareTrap_Hit_IgnoresInvalidDamageAndPreservesHealth(double invalidDamage)
    {
        WorldRemoteFlareTraps traps = new((_, _) => false, _ => { });
        RaidRemoteFlareTrap placed = traps.Place(MakeRemoteFlareTrap(30), s_owner, new Vector3D(0, 0, 0), new Rotator(0, 0, 0), world: 0);

        Assert.False(traps.Hit(placed.Index, invalidDamage, by: 2, world: 1));
        Assert.Equal(30, traps.All[placed.Index].Health);
        Assert.Equal(RemoteFlareTrapPhase.Standing, traps.All[placed.Index].Phase);

        Assert.True(traps.Hit(placed.Index, 30, by: 2, world: 2));
        Assert.Equal(RemoteFlareTrapPhase.Detonating, traps.All[placed.Index].Phase);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-5.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void BuriedMines_Hit_IgnoresInvalidDamageAndPreservesHealth(double invalidDamage)
    {
        BuriedMines mines = new(MakeStepOnMine(25));
        BuriedMine laid = mines.Lay(new Vector3D(0, 0, 0), new Rotator(0, 0, 0), world: 0)!;

        mines.Hit(laid.Index, invalidDamage, world: 1);
        Assert.Equal(25, mines.All[laid.Index].Health);
        Assert.Equal(StepOnMineState.Armed, mines.All[laid.Index].State);

        mines.Hit(laid.Index, 25, world: 2);
        Assert.Equal(StepOnMineState.Destroyed, mines.All[laid.Index].State);
    }
}
