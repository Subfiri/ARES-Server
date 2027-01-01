using System.Reflection;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Movement;
using Ares.Structs.Game;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.Tests.World;

/// <summary>The Powered Descender in hand: when it pushes, what that costs, what ends it and what its node tells the client.</summary>
public sealed class PoweredDescenderTests
{
    private const string TechnicalName = "DA_Item_PoweredDescender";
    private const ulong Object = 36;
    private const ulong Up = 1UL << WeaponProtocol.AllowPrimaryBit;
    private const ulong Down = Up | (1UL << WeaponProtocol.FireDownBit);
    private const ulong Pressed = Down | (1UL << WeaponProtocol.FirePressedBit);
    private const uint Start = 80;
    private const uint Second = 30;

    // The delay of 0.2 seconds is over one frame before its six frames are.
    private const uint Pushes = Start + 5;
    private const double Worn = 0.5;

    private static readonly PoweredDescender s_thrust = PoweredDescender.Default with { SidewaysAcceleration = 100, WearPerSecond = 0.005 };
    private static readonly Lazy<(GameDataSet Data, RaidItems Items)> s_game = new(Game);

    [Fact]
    public void It_pushes_after_its_delay_for_as_long_as_its_control_is_held()
    {
        (_, RaidWeapons weapons, Dictionary<Guid, ulong> objects) = Prepare();
        Assert.Null(weapons.HeldItem.Descender);
        Run(weapons, objects, Start, Start, Pressed);
        DescenderUse use = Assert.NotNull(weapons.HeldItem.Descender);
        Assert.Equal((s_thrust, Start, Pushes), (use.Thrust, use.Start, use.PushesFrom));
        Assert.Equal((false, true), (use.Works(Pushes - 1), use.Works(Pushes)));

        Run(weapons, objects, Start + 1, Start + 20, Down);
        Assert.True(weapons.HeldItem.BeingUsed);
        Assert.True(weapons.HeldItem.Descender?.Works(Start + 20));
        Run(weapons, objects, Start + 21, Start + 21, Up);
        Assert.Null(weapons.HeldItem.Descender);
        Assert.False(weapons.HeldItem.BeingUsed);
    }

    [Fact]
    public void Its_node_says_that_it_is_used_and_that_the_switch_on_cost_is_paid()
    {
        (_, RaidWeapons weapons, Dictionary<Guid, ulong> objects) = Prepare();
        Run(weapons, objects, Start, Start, Pressed);
        Run(weapons, objects, Start + 1, Pushes - 1, Down);
        Assert.Equal(1UL << QuickItemNodes.ItemBeingUsedBit, UseBits(weapons, Pushes - 1, objects));
        Run(weapons, objects, Pushes, Pushes, Down);
        Assert.Equal((1UL << QuickItemNodes.ItemBeingUsedBit) | (1UL << QuickItemNodes.SwitchOnCostPaidBit), UseBits(weapons, Pushes, objects));
        Run(weapons, objects, Pushes + 1, Pushes + 1, Up);
        Assert.Equal(0UL, UseBits(weapons, Pushes + 1, objects));
    }

    [Fact]
    public void It_takes_its_switch_on_cost_after_the_delay_and_then_power_by_the_second()
    {
        (RaidInventory inventory, RaidWeapons weapons, Dictionary<Guid, ulong> objects) = Prepare();
        Run(weapons, objects, Start, Start, Pressed);
        Run(weapons, objects, Start + 1, Pushes - 1, Down);
        Assert.Equal(SnapHookParameters.PowerMaximum, weapons.GadgetPower, 0.001);

        Run(weapons, objects, Pushes, Pushes + (2 * Second) - 1, Down);
        Assert.Equal(SnapHookParameters.PowerMaximum - 20 - (2 * 15), weapons.GadgetPower, 0.1);

        Run(weapons, objects, Pushes + (2 * Second), Pushes + (2 * Second), Up);
        Assert.InRange(inventory.Containers[inventory.Belt].Items[0]!.Durability, Worn - (3 * s_thrust.WearPerSecond), Worn - (2 * s_thrust.WearPerSecond));
    }

    [Fact]
    public void One_let_go_within_the_delay_costs_nothing()
    {
        (_, RaidWeapons weapons, Dictionary<Guid, ulong> objects) = Prepare();
        Run(weapons, objects, Start, Start, Pressed);
        Run(weapons, objects, Start + 1, Start + 2, Down);
        Run(weapons, objects, Start + 3, Start + 10, Up);
        Assert.Equal(SnapHookParameters.PowerMaximum, weapons.GadgetPower, 0.001);
    }

    [Fact]
    public void Without_power_it_ends_and_does_not_start_again_before_there_is_enough()
    {
        (_, RaidWeapons weapons, Dictionary<Guid, ulong> objects) = Prepare();
        Run(weapons, objects, Start, Start, Pressed);

        // The power left after the switch-on cost lasts (100 - 20) / 15 seconds, and the frame it runs out on still pushes.
        const uint Last = Pushes + 159;
        Run(weapons, objects, Start + 1, Last - 1, Down);
        Assert.True(weapons.HeldItem.Descender?.Works(Last - 1));
        Run(weapons, objects, Last, Last, Down);
        Assert.True(weapons.HeldItem.Descender?.Works(Last));
        Assert.Equal(Last, weapons.HeldItem.Descender?.Last);
        Run(weapons, objects, Last + 1, Last + 5, Down);
        Assert.Null(weapons.HeldItem.Descender);

        Run(weapons, objects, Last + 6, Last + 8, Up);
        Run(weapons, objects, Last + 9, Last + 9, Pressed);
        Run(weapons, objects, Last + 10, Last + 20, Down);
        Assert.Null(weapons.HeldItem.Descender);
    }

    [Fact]
    public void A_worn_out_one_does_not_start()
    {
        (_, RaidWeapons weapons, Dictionary<Guid, ulong> objects) = Prepare(durability: 0);
        Run(weapons, objects, Start, Start, Pressed);
        Run(weapons, objects, Start + 1, Start + 10, Down);
        Assert.Null(weapons.HeldItem.Descender);
    }

    [Theory]
    [InlineData(1, 4)]
    [InlineData(9, 9)]
    [InlineData(80, 20)]
    public void A_shot_at_it_takes_power_by_its_damage_within_bounds(double damage, double power)
    {
        (_, RaidWeapons weapons, Dictionary<Guid, ulong> objects) = Prepare();
        Run(weapons, objects, Start, Start, Pressed);
        Run(weapons, objects, Start + 1, Pushes, Down);
        double before = weapons.GadgetPower;
        Assert.True(weapons.DescenderInUse);

        weapons.HitDescender(damage);
        Assert.Equal(before - power, weapons.GadgetPower, 0.001);
        Run(weapons, objects, Pushes + 1, Pushes + 1, Down);
        Assert.Equal(before - power - (15.0 / Second), weapons.GadgetPower, 0.001);
        Assert.True(weapons.DescenderInUse);
        Assert.Equal(1, weapons.DescenderHits);
    }

    [Fact]
    public void Shots_that_leave_it_no_power_end_its_use()
    {
        (_, RaidWeapons weapons, Dictionary<Guid, ulong> objects) = Prepare();
        Run(weapons, objects, Start, Start, Pressed);
        Run(weapons, objects, Start + 1, Pushes + 10, Down);

        // Less than 80 is left after the switch-on cost.
        for (int shot = 0; shot < 4; shot++)
        {
            Assert.True(weapons.DescenderInUse);
            weapons.HitDescender(50);
        }

        Assert.Equal(0, weapons.GadgetPower);
        Run(weapons, objects, Pushes + 11, Pushes + 12, Down);
        Assert.Equal((false, 4), (weapons.DescenderInUse, weapons.DescenderHits));
        Assert.Equal(0UL, UseBits(weapons, Pushes + 12, objects));
    }

    [Fact]
    public void A_shot_at_one_that_is_not_used_takes_nothing()
    {
        (_, RaidWeapons weapons, _) = Prepare();
        Assert.False(weapons.DescenderInUse);
        weapons.HitDescender(50);
        Assert.Equal((SnapHookParameters.PowerMaximum, 0), (weapons.GadgetPower, weapons.DescenderHits));
    }

    // The game data with the thrust in it, whichever version of the extraction wrote it.
    private static (GameDataSet Data, RaidItems Items) Game()
    {
        MethodInfo read = typeof(GameDataSet).Assembly.GetType("Ares.Common.GameData.GameDataReader", throwOnError: true)!.GetMethod("Read", BindingFlags.Public | BindingFlags.Static)!;
        GameDataContent content = (GameDataContent)read.Invoke(null, [GameDataDirectory.Open(TestGameData.Data.Source!), MapSelection.Only(GameNames.Maps.Dam)])!;
        GameDataSet data = GameDataSet.Create(content with
        {
            GadgetItems = [.. content.GadgetItems.Select(gadget => gadget.TechnicalName == TechnicalName ? gadget with { Descender = s_thrust } : gadget)],
        });
        return (data, new RaidItems(data, ShippedContent.Value));
    }

    // A raider who drew the descender and holds it.
    private static (RaidInventory Inventory, RaidWeapons Weapons, Dictionary<Guid, ulong> Objects) Prepare(long durability = (long)(Worn * 100))
    {
        RaidInventory inventory = new(s_game.Value.Items, GadgetTests.AddGadget(WeaponTests.WithWeapons(), s_game.Value.Data.Items.ByTechnicalName[TechnicalName].AssetId, 0, durability));
        Dictionary<Guid, ulong> objects = new() { [inventory.Containers[inventory.Belt].Items[0]!.Id] = Object };
        RaidWeapons weapons = new(inventory, s_game.Value.Data);
        for (uint frame = 30; frame < 40; frame++)
        {
            weapons.Apply(new WeaponInput(frame, Up, 0, 0), objects);
        }

        Run(weapons, objects, 40, Start - 1, Up);
        return (inventory, weapons, objects);
    }

    private static void Run(RaidWeapons weapons, Dictionary<Guid, ulong> objects, uint from, uint to, ulong flags)
    {
        for (uint frame = from; frame <= to; frame++)
        {
            weapons.Apply(new WeaponInput(frame, flags, Object, 1), objects);
        }
    }

    private static ulong UseBits(RaidWeapons weapons, uint frame, Dictionary<Guid, ulong> objects)
    {
        PendulumVariable node = weapons.Variables(frame, objects).Single(variable => variable.DescriptorId == QuickItemNodes.PlainItemNodeDescriptor);
        return PendulumCodec.Integer(PendulumRegistry.Descriptors[node.DescriptorId].Fields[QuickItemNodes.PlainItemNodeUseBitsField],
            PendulumCodec.Default.Value(node.DescriptorId, node.Values));
    }
}
