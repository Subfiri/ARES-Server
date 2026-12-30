using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.Tests.World;

public sealed class BarricadeDoorBlockerTriggerNadeEdgeTests
{
    private static readonly RoundShooter s_owner = new(Id: 1, Pawn: 10, Target: 100, Location: new Vector3D(0, 0, 0), Vanished: false);

    private static DoorBlockerDefinition MakeDoorBlocker() => new(
        TechnicalName: "DA_Item_DoorBlocker",
        ItemClass: "DoorBlocker",
        AssetId: 1,
        ConsumedOnUse: true,
        EquipTime: 0.2,
        UnequipTime: 0.2,
        ReEquipTime: 0.2,
        MaxStackCount: 3,
        Weight: 0.5);

    private static BarricadeDefinition MakeBarricade(double health = 200) => new(
        TechnicalName: "DA_Item_Barricade",
        ItemClass: "Barricade",
        ActorClass: "/Game/Test/BP_Barricade.BP_Barricade_C",
        HoldDuration: 0.5,
        Cooldown: 0.5,
        ConsumedOnUse: true,
        WalkOnPrimaryUse: true,
        BlockSprintDuringPrimaryUse: false,
        Placement: new DeployPlacementRules(Range: 300),
        Fit: default!,
        Health: health,
        FriendlyFire: true,
        BreakDelay: 0.5);

    [Theory]
    [InlineData(0.0)]
    [InlineData(-10.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void DoorBlocker_Place_RejectsInvalidMaxHealth(double invalidHealth)
    {
        WorldDoorBlockers blockers = new();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            blockers.Place(MakeDoorBlocker(), s_owner, door: 42, new Vector3D(0, 0, 0), new Rotator(0, 0, 0), world: 0, maxHealth: invalidHealth));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-5.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void DoorBlocker_Hit_IgnoresInvalidDamageAndPreservesHealth(double invalidDamage)
    {
        WorldDoorBlockers blockers = new();
        RaidDoorBlocker placed = blockers.Place(MakeDoorBlocker(), s_owner, door: 7, new Vector3D(0, 0, 0), new Rotator(0, 0, 0), world: 0, maxHealth: 50)!;

        Assert.False(blockers.Hit(placed.Index, invalidDamage, world: 1));
        Assert.Equal(50, blockers.All[placed.Index].Health);
        Assert.True(blockers.IsBlocked(7));

        Assert.True(blockers.Hit(placed.Index, 50, world: 2));
        Assert.False(blockers.IsBlocked(7));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-5.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Barricade_Hurt_IgnoresInvalidDamageAndPreservesHealth(double invalidDamage)
    {
        WorldBarricades barricades = new(collision: null, most: 4, (_, _) => false);
        RaidBarricade placed = barricades.Place(s_owner, MakeBarricade(200), new DeployPlacement(new Vector3D(0, 0, 0), new Rotator(0, 0, 0)), world: 0);

        Assert.False(barricades.Hurt(placed.Index, invalidDamage, shooter: null, world: 1));
        Assert.Equal(200, barricades.All[placed.Index].Health);
        Assert.Equal(BarricadePhase.Standing, barricades.All[placed.Index].Phase);

        Assert.True(barricades.Hurt(placed.Index, 200, shooter: null, world: 2));
        Assert.Equal(BarricadePhase.Breaking, barricades.All[placed.Index].Phase);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-5.0)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void TriggerNade_Damage_IgnoresInvalidAmountAndPreservesHealth(double invalidAmount)
    {
        int detonations = 0;
        WorldTriggerNades nades = new(_ => detonations++);
        RaidTriggerNade placed = nades.Place(s_owner, new Vector3D(0, 0, 0), new Rotator(0, 0, 0), now: 0);

        Assert.False(nades.Damage(placed.Index, invalidAmount, now: 1));
        Assert.Equal(TriggerNadeDefaults.MaxHealth, nades.All[placed.Index].Health);
        Assert.Equal(TriggerNadePhase.Armed, nades.All[placed.Index].Phase);
        Assert.Equal(0, detonations);

        Assert.True(nades.Damage(placed.Index, TriggerNadeDefaults.MaxHealth, now: 2));
        Assert.Equal(TriggerNadePhase.Detonated, nades.All[placed.Index].Phase);
        Assert.Equal(1, detonations);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void TriggerNade_Disarm_RejectsNonFiniteHoldDuration(double invalidHold)
    {
        WorldTriggerNades nades = new(_ => { });
        RaidTriggerNade placed = nades.Place(s_owner, new Vector3D(0, 0, 0), new Rotator(0, 0, 0), now: 0);

        Assert.False(nades.Disarm(placed.Index, invalidHold));
        Assert.Equal(TriggerNadePhase.Armed, nades.All[placed.Index].Phase);
        Assert.False(nades.All[placed.Index].IsDisarmed);

        Assert.True(nades.Disarm(placed.Index, TriggerNadeDefaults.DisarmHoldDurationSeconds));
        Assert.Equal(TriggerNadePhase.Disarmed, nades.All[placed.Index].Phase);
    }
}
