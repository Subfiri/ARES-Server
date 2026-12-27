using Ares.Common.Game;
using Ares.Common.Game.Players;
using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Structs.Game;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.Tests.World;

/// <summary>The operator's setting for how fast gear wears, on everything that loses durability in a raid.</summary>
public sealed class GearWearRateTests
{
    [Theory]
    [InlineData(0, 0.5)]
    [InlineData(0.5, 0.45)]
    [InlineData(1, 0.4)]
    [InlineData(2, 0.3)]
    [InlineData(100, 0)]
    public void Tools_and_shields_wear_at_the_rate_of_the_raid(double rate, double left)
    {
        long hook = TestGameData.AssetId(GameNames.Items.GrapplingHook)!.Value;
        RaidInventory inventory = new(TestGameData.Items, GadgetTests.AddGadget(WeaponTests.WithWeapons(), hook, 0), wearRate: rate);
        Assert.Equal(rate > 0, inventory.WearCarriedItem(inventory.Containers[inventory.Belt].Items[0]!.Id, 0.1));
        Assert.Equal(left, inventory.Containers[inventory.Belt].Items[0]!.Durability, precision: 9);

        inventory = new RaidInventory(TestGameData.Items, ShieldTests.WithShield(), wearRate: rate);
        Assert.Equal(rate > 0, inventory.WearShield(0.1));
        Assert.Equal(left, inventory.Shield!.Durability, precision: 9);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void A_shot_wears_the_gun_at_the_rate_of_the_raid_and_always_takes_its_round(double rate)
    {
        RaidInventory inventory = new(TestGameData.Items, WeaponTests.WithWeapons(), wearRate: rate);
        ContainerItem gun = Gun();

        inventory.Fire(gun.Id, 0.01);

        Assert.Equal(gun.Durability - (0.01 * rate), Gun().Durability, precision: 9);
        Assert.Equal(gun.AmmoInClip - 1, Gun().AmmoInClip);
        return;

        ContainerItem Gun() => inventory.Containers[inventory.Loadout].Items[InventoryBlackboard.Firearm1Slot]!;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    public void The_setting_reaches_the_raiders_and_a_hit_tells_what_the_shield_really_lost(double rate)
    {
        RaidGameData data = new(TestGameData.Data, TestGameData.Dam, ShippedContent.Value, RaidSettings.Default with { GearWearRate = rate });
        RaidPlayer member = new ScriptedPlayer(loadout: ShieldTests.WithShield(), gameData: data).Member;
        double durability = member.Inventory.Shield!.Durability;
        PlayerHit hit = new(ArcDamageType.Blunt, 10, ArmorZone.Body);
        double official = member.Inventory.ShieldType!.DurabilityLossFromArmorDamage * 10 / member.Vitals.Shield.MaxHealth;
        Assert.True(official > 0);

        PlayerDamageOutcome outcome = member.Vitals.ApplyDamage(hit);

        Assert.True(outcome.ShieldDamage > 0);
        Assert.Equal(official * rate, outcome.DurabilityLost, precision: 9);
        Assert.Equal(durability - outcome.DurabilityLost, member.Inventory.Shield!.Durability, precision: 9);
    }
}
