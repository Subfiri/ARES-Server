using System.Reflection;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Raid.World.Inventory;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.Tests.World;

/// <summary>A spray that heals in hand: when its two uses run, how often they heal, how they wear it and what its node tells the client.</summary>
public sealed class SprayTests
{
    internal const string TechnicalName = "DA_Item_HealthSpray";
    private const ulong Object = 36;
    private const ulong Released = (1UL << WeaponProtocol.AllowPrimaryBit) | (1UL << FirearmProtocol.AllowSecondaryBit);
    private const ulong Self = Released | (1UL << WeaponProtocol.FireDownBit);
    private const ulong SelfPressed = Self | (1UL << WeaponProtocol.FirePressedBit);
    private const ulong AheadPressed = Released | (1UL << WeaponProtocol.SecondaryDownBit);
    private const ulong Ahead = AheadPressed | (1UL << WeaponProtocol.SecondaryOldBit);
    private const ulong AheadReleased = Released | (1UL << WeaponProtocol.SecondaryOldBit);
    private const uint Start = 80;
    private const uint Second = 30;
    private const double Wear = 0.06;

    private static readonly Lazy<(GameDataSet Data, RaidItems Items)> s_game = new(Game);

    /// <summary>A spray whose shape is a small ball close to the raider and a larger one ahead of it, like the Vita Spray's.</summary>
    internal static HealthSprayDefinition Spray { get; } = new(TechnicalName, "", HealthPerApplication: 1, ApplicationPeriod: 0.1, Wear, Wear,
        WalkOnPrimaryUse: false, WalkOnSecondaryUse: false, BlockSprintDuringUse: true,
        new SprayReach(110, 60, 2.5, [new SprayBall(new Vector3D(0, 0, -25), 36), new SprayBall(new Vector3D(0, 0, 25), 14)]));

    [RealDataFact]
    public void Its_primary_use_heals_who_holds_it_ten_times_a_second()
    {
        (_, RaidWeapons weapons, Dictionary<Guid, ulong> objects) = Prepare();
        Run(weapons, objects, Start, Start, SelfPressed);
        Assert.Equal((true, false), (weapons.HeldItem.BeingUsed, weapons.HeldItem.SecondaryBeingUsed));
        Run(weapons, objects, Start + 1, Start + Second - 1, Self);
        IReadOnlyList<SprayApplication> given = weapons.TakeSprays();
        Assert.Equal(10, given.Count);
        Assert.All(given, application => Assert.Equal((true, false), (application.OnSelf, application.Ahead)));

        Run(weapons, objects, Start + Second, Start + (2 * Second), Released);
        Assert.False(weapons.HeldItem.BeingUsed);
        Assert.Empty(weapons.TakeSprays());
    }

    [RealDataFact]
    public void Its_secondary_use_heals_those_ahead()
    {
        (_, RaidWeapons weapons, Dictionary<Guid, ulong> objects) = Prepare();
        Run(weapons, objects, Start, Start, AheadPressed);
        Assert.Equal((false, true), (weapons.HeldItem.BeingUsed, weapons.HeldItem.SecondaryBeingUsed));
        Assert.Equal((false, true), (weapons.UseState!.Value.BeingUsed, weapons.UseState.Value.SecondaryBeingUsed));
        Run(weapons, objects, Start + 1, Start + Second - 1, Ahead);
        IReadOnlyList<SprayApplication> given = weapons.TakeSprays();
        Assert.Equal(10, given.Count);
        Assert.All(given, application => Assert.Equal((false, true), (application.OnSelf, application.Ahead)));

        Run(weapons, objects, Start + Second, Start + Second, AheadReleased);
        Assert.False(weapons.HeldItem.SecondaryBeingUsed);
        Assert.Equal(false, weapons.UseState.Value.SecondaryBeingUsed);
    }

    [RealDataFact]
    public void Both_uses_at_once_share_the_applications_and_wear_it_twice_as_fast()
    {
        (RaidInventory inventory, RaidWeapons weapons, Dictionary<Guid, ulong> objects) = Prepare();
        Run(weapons, objects, Start, Start, SelfPressed | AheadPressed);
        Run(weapons, objects, Start + 1, Start + Second - 1, Self | Ahead);
        IReadOnlyList<SprayApplication> given = weapons.TakeSprays();
        Assert.Equal(10, given.Count);
        Assert.All(given, application => Assert.Equal((true, true), (application.OnSelf, application.Ahead)));
        Run(weapons, objects, Start + Second, Start + Second, AheadReleased);
        Assert.Equal(0.5 - (2 * Wear), Durability(inventory), 1e-6);
    }

    [RealDataFact]
    public void Tapping_the_control_heals_no_faster()
    {
        (_, RaidWeapons weapons, Dictionary<Guid, ulong> objects) = Prepare();
        for (uint frame = Start; frame < Start + Second; frame += 2)
        {
            Run(weapons, objects, frame, frame, SelfPressed);
            Run(weapons, objects, frame + 1, frame + 1, Released);
        }

        Assert.InRange(weapons.TakeSprays().Count, 7, 10);
    }

    [RealDataFact]
    public void Its_node_names_both_uses_and_the_latest_change()
    {
        (_, RaidWeapons weapons, Dictionary<Guid, ulong> objects) = Prepare();
        Run(weapons, objects, Start, Start, SelfPressed);
        Assert.Equal((1UL, LastItemUseState.PrimaryUse), Node(weapons, Start, objects));
        Run(weapons, objects, Start + 1, Start + 1, Self | AheadPressed);
        Assert.Equal((3UL, LastItemUseState.SecondaryUse), Node(weapons, Start + 1, objects));
        Run(weapons, objects, Start + 2, Start + 2, Ahead);
        Assert.Equal((2UL, LastItemUseState.PrimaryUse), Node(weapons, Start + 2, objects));
        Assert.Equal((ulong)ItemEndUseReason.Finished, Field(weapons, Start + 2, objects, QuickItemNodes.PlainItemNodeLastEndUseReasonField));
        Run(weapons, objects, Start + 3, Start + 3, AheadReleased);
        Assert.Equal((0UL, LastItemUseState.SecondaryUse), Node(weapons, Start + 3, objects));
        Assert.Equal((ulong)ItemEndUseReason.Cancelled, Field(weapons, Start + 3, objects, QuickItemNodes.PlainItemNodeLastEndUseReasonField));
    }

    [RealDataFact]
    public void An_empty_one_ends_its_uses_stays_in_the_belt_and_does_not_start_again()
    {
        (RaidInventory inventory, RaidWeapons weapons, Dictionary<Guid, ulong> objects) = Prepare(durability: 2);
        Run(weapons, objects, Start, Start, SelfPressed);

        // A frame takes 0.002 of the 0.02 it has.
        Run(weapons, objects, Start + 1, Start + 8, Self);
        Assert.True(weapons.HeldItem.BeingUsed);
        Run(weapons, objects, Start + 9, Start + 9, Self);
        Assert.False(weapons.HeldItem.BeingUsed);
        Assert.Equal(0, Durability(inventory));
        _ = weapons.TakeSprays();

        Run(weapons, objects, Start + 10, Start + 10, Released);
        Run(weapons, objects, Start + 11, Start + 11, SelfPressed | AheadPressed);
        Run(weapons, objects, Start + 12, Start + 20, Self | Ahead);
        Assert.Equal((false, false), (weapons.HeldItem.BeingUsed, weapons.HeldItem.SecondaryBeingUsed));
        Assert.Empty(weapons.TakeSprays());

        // The client ends the secondary use with the release although none ran.
        Run(weapons, objects, Start + 21, Start + 21, AheadReleased);
        Assert.Equal((0UL, LastItemUseState.SecondaryUse), Node(weapons, Start + 21, objects));
    }

    [RealDataFact]
    public void What_blocks_the_hands_ends_both_uses()
    {
        (_, RaidWeapons weapons, Dictionary<Guid, ulong> objects) = Prepare();
        Run(weapons, objects, Start, Start, SelfPressed | AheadPressed);
        weapons.Apply(new WeaponInput(Start + 1, Self | Ahead | (1UL << WeaponProtocol.FireBlockedBit), Object, 1), objects, mood: new MoodInput { ItemUseBlocked = true });
        Assert.Equal((false, false), (weapons.HeldItem.BeingUsed, weapons.HeldItem.SecondaryBeingUsed));
    }

    [RealDataFact]
    public void One_that_burns_has_a_primary_use_only()
    {
        (RaidInventory inventory, RaidWeapons weapons, Dictionary<Guid, ulong> objects) = Prepare(item: FlameSpraysTests.Spray.TechnicalName);
        Run(weapons, objects, Start, Start, AheadPressed);
        Run(weapons, objects, Start + 1, Start + 5, Ahead);
        Run(weapons, objects, Start + 6, Start + 6, AheadReleased);
        Assert.Equal((false, false), (weapons.HeldItem.SecondaryBeingUsed, weapons.SpraysFlames));
        Assert.Empty(weapons.TakeFlames());

        Run(weapons, objects, Start + 10, Start + 10, SelfPressed);
        Assert.True(weapons.SpraysFlames);
        Run(weapons, objects, Start + 11, Start + 10 + Second - 1, Self);
        Assert.Equal(Enumerable.Repeat(FlameSpraysTests.Spray, 10), weapons.TakeFlames());
        Assert.Empty(weapons.TakeSprays());

        Run(weapons, objects, Start + 10 + Second, Start + 10 + Second, Released);
        Assert.False(weapons.SpraysFlames);
        Assert.Equal(0.5 - FlameSpraysTests.Spray.WearPerSecond, Durability(inventory), 1e-6);
    }

    // The game data with the spray in it, whichever version of the extraction wrote it.
    private static (GameDataSet Data, RaidItems Items) Game()
    {
        MethodInfo read = typeof(GameDataSet).Assembly.GetType("Ares.Common.GameData.GameDataReader", throwOnError: true)!.GetMethod("Read", BindingFlags.Public | BindingFlags.Static)!;
        GameDataContent content = (GameDataContent)read.Invoke(null, [GameDataDirectory.Open(TestGameData.Data.Source!), MapSelection.Only(GameNames.Maps.Dam)])!;
        GameDataSet data = GameDataSet.Create(content with { HealthSprays = [Spray], FlameSprays = [FlameSpraysTests.Spray] });
        return (data, new RaidItems(data, ShippedContent.Value));
    }

    // A raider who drew the spray and holds it, half full unless said otherwise.
    private static (RaidInventory Inventory, RaidWeapons Weapons, Dictionary<Guid, ulong> Objects) Prepare(long durability = 50, string item = TechnicalName)
    {
        RaidInventory inventory = new(s_game.Value.Items, GadgetTests.AddGadget(WeaponTests.WithWeapons(), s_game.Value.Data.Items.ByTechnicalName[item].AssetId, 0, durability));
        Dictionary<Guid, ulong> objects = new() { [inventory.Containers[inventory.Belt].Items[0]!.Id] = Object };
        RaidWeapons weapons = new(inventory, s_game.Value.Data);
        for (uint frame = 30; frame < 40; frame++)
        {
            weapons.Apply(new WeaponInput(frame, Released, 0, 0), objects);
        }

        Run(weapons, objects, 40, Start - 1, Released);
        return (inventory, weapons, objects);
    }

    private static void Run(RaidWeapons weapons, Dictionary<Guid, ulong> objects, uint from, uint to, ulong flags)
    {
        for (uint frame = from; frame <= to; frame++)
        {
            weapons.Apply(new WeaponInput(frame, flags, Object, 1), objects);
        }
    }

    private static double Durability(RaidInventory inventory) => inventory.Containers[inventory.Belt].Items[0]!.Durability;

    private static (ulong Bits, LastItemUseState Latest) Node(RaidWeapons weapons, uint frame, Dictionary<Guid, ulong> objects) =>
        (Field(weapons, frame, objects, QuickItemNodes.PlainItemNodeUseBitsField),
            (LastItemUseState)Field(weapons, frame, objects, QuickItemNodes.PlainItemNodeLastUseStateField));

    private static ulong Field(RaidWeapons weapons, uint frame, Dictionary<Guid, ulong> objects, int field)
    {
        PendulumVariable node = weapons.Variables(frame, objects).Single(variable => variable.DescriptorId == QuickItemNodes.PlainItemNodeDescriptor);
        return PendulumCodec.Integer(PendulumRegistry.Descriptors[node.DescriptorId].Fields[field], PendulumCodec.Default.Value(node.DescriptorId, node.Values));
    }

    [Fact]
    public void Synthetic_spray_definition_and_application_preserve_reach_and_wear_settings()
    {
        SprayReach reach = Spray.Reach;
        Assert.Equal(110, reach.ForwardsOffset, precision: 6);
        Assert.Equal(60, reach.UpwardsOffset, precision: 6);
        Assert.Equal(2.5, reach.Scale, precision: 6);
        Assert.Equal(2, reach.Balls.Length);

        Assert.Equal(1, Spray.HealthPerApplication, precision: 6);
        Assert.Equal(0.1, Spray.ApplicationPeriod, precision: 6);
        Assert.Equal(Wear, Spray.WearPerSecond, precision: 6);
        Assert.Equal(Wear, Spray.SecondaryWearPerSecond, precision: 6);
        Assert.True(Spray.BlockSprintDuringUse);

        SprayApplication selfOnly = new(Spray, OnSelf: true, Ahead: false);
        SprayApplication aheadOnly = new(Spray, OnSelf: false, Ahead: true);
        Assert.Equal((true, false), (selfOnly.OnSelf, selfOnly.Ahead));
        Assert.Equal((false, true), (aheadOnly.OnSelf, aheadOnly.Ahead));
        Assert.Same(Spray, selfOnly.Spray);
    }

    [Fact]
    public void Synthetic_flame_spray_definition_uses_primary_only_wear()
    {
        FlameSprayDefinition flame = FlameSpraysTests.Spray;
        Assert.True(flame.Burn.Damage > 0);
        Assert.NotNull(flame.Burn.Definition);
        Assert.True(flame.WearPerSecond > 0);
        Assert.NotEmpty(flame.Reach.Balls);
    }
}
