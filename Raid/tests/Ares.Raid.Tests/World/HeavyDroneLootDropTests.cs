using Ares.Common.Game.Loot;
using Ares.Raid.World.Loot;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;

namespace Ares.Raid.Tests.World;

/// <summary>Verifies weakpoint / broken-part loot drops for Heavy Drone (Rocketeer) and Vaporizer-class ARCs spawn strictly once per break.</summary>
public sealed class HeavyDroneLootDropTests
{
    private const long FirstPlayer = 42;

    private static ArcLootSettings SyntheticSettings()
    {
        ItemDefinition alloy = new(10, "DA_Item_ARCAlloy", "BP_Item_ARCAlloy_C", 1, 100, [], ItemCategory.Consumable, ItemRarity.Common, 5, 1, false, false, false, [], [], [], [], [], string.Empty, 0, 0, 0, 0);
        ItemDefinition thrusterCell = new(11, "DA_Item_RocketeerDriver", "BP_Item_RocketeerDriver_C", 2, 5000, [], ItemCategory.Consumable, ItemRarity.Epic, 3, 1, false, false, false, [], [], [], [], [], string.Empty, 0, 0, 0, 0);
        LootListItem guaranteedAlloy = new(alloy, 1, new LootRange(1, 2));
        LootListItem guaranteedCell = new(thrusterCell, 1, new LootRange(1, 1));
        ArcLootList frameList = new([guaranteedAlloy], new LootRange(0, 0), [])
        {
            OtherParts = new ArcLootList([guaranteedCell], new LootRange(0, 0), []),
        };
        return new ArcLootSettings(
            Enabled: true,
            OpenSeconds: 0.5,
            RevealDelaySeconds: 0.5,
            RemoveEmptiedSeconds: 30,
            Default: new ArcLootList([guaranteedAlloy], new LootRange(0, 0), []),
            Arcs: new Dictionary<string, ArcLootList>(StringComparer.Ordinal)
            {
                [RocketeerArc.Class.EnemyType] = frameList,
            });
    }

    [Fact]
    public void Broken_heavy_drone_thruster_spawns_loot_once_and_never_rerolls_or_respawns()
    {
        ArcWreckLoot loot = new(SyntheticSettings(), seed: 19);
        ArcClass heavyDrone = RocketeerArc.Class;
        int totalParts = 1 + heavyDrone.OtherSearchedParts.Count;
        Assert.Equal(5, totalParts);
        Assert.Equal([17, 22, 27, 32], heavyDrone.OtherSearchedParts);

        WreckPart thruster1 = new(0, 1);
        WreckPart thruster2 = new(0, 2);

        // Repeated CameOff notifications (e.g. further hits while the drone lives) must not duplicate or increment Full.
        loot.CameOff(thruster1, heavyDrone.EnemyType);
        IReadOnlyList<ContainerItem?> firstRoll = loot.Items(thruster1);
        Guid?[] firstIds = [.. firstRoll.Select(item => item?.Id)];
        Assert.NotEmpty(firstRoll);
        Assert.Equal(1, loot.Full(0));

        loot.CameOff(thruster1, heavyDrone.EnemyType);
        loot.CameOff(thruster1, heavyDrone.EnemyType);
        Assert.Equal(1, loot.Full(0));
        Assert.Equal(firstIds, loot.Items(thruster1).Select(item => item?.Id));

        // Breaking a second thruster adds its own independent loot entry once.
        loot.CameOff(thruster2, heavyDrone.EnemyType);
        Assert.Equal(2, loot.Full(0));
        Assert.NotEqual(
            ArcWreckLoot.ContainerId(0, heavyDrone.OtherSearchedParts[0]),
            ArcWreckLoot.ContainerId(0, heavyDrone.OtherSearchedParts[1]));

        // Emptying thruster1 before death marks it gone permanently; subsequent CameOff and Died must not respawn it.
        Assert.True(loot.TryHold(thruster1, FirstPlayer));
        loot.Open(thruster1, at: 10);
        loot.Close(thruster1, FirstPlayer, [null], now: 12);
        Assert.True(loot.Emptied(thruster1));
        Assert.True(loot.EmptiedBeforeDeath(thruster1));
        Assert.Equal(1, loot.Full(0));

        loot.CameOff(thruster1, heavyDrone.EnemyType);
        Assert.Equal(1, loot.Full(0));
        Assert.False(loot.TryHold(thruster1, FirstPlayer));

        // Death creates only the remaining unbroken parts (frame + thrusters 3 & 4), leaving thruster1 emptied and thruster2 intact.
        loot.Died(0, heavyDrone.EnemyType, at: 20, parts: totalParts);
        Assert.Equal(totalParts - 1, loot.Full(0));
        Assert.True(loot.EmptiedBeforeDeath(thruster1));
        Assert.False(loot.Emptied(thruster2));
    }

    [Fact]
    public void Each_heavy_drone_thruster_has_a_distinct_container_id()
    {
        int[] ids = [.. RocketeerArc.Class.OtherSearchedParts.Select(partId => ArcWreckLoot.ContainerId(arc: 0, partId))];
        Assert.Equal(ids.Length, ids.Distinct().Count());
    }
}
