using Ares.Raid.World.Inventory;
using Ares.Raid.World.Loot;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>The metal detectors in hand: how long one stays on, what that costs, and what its node tells the client.</summary>
public sealed class MetalDetectorTests
{
    private const ulong Object = 36;
    private const ulong Up = 1UL << WeaponProtocol.AllowPrimaryBit;
    private const ulong Down = Up | (1UL << WeaponProtocol.FireDownBit);
    private const ulong Pressed = Down | (1UL << WeaponProtocol.FirePressedBit);

    // It is drawn well before this frame, on which it is switched on.
    private const uint Start = 80;
    private const uint Second = 30;

    // The durability the tests' gadgets come with.
    private const double Worn = 0.5;

    [Fact]
    public void Every_detector_is_drawn_from_the_belt_with_a_node_of_its_own()
    {
        Assert.All(Detectors(), detector =>
        {
            (_, RaidWeapons weapons, Dictionary<Guid, ulong> objects) = Prepare(detector);
            PendulumVariable node = Node(weapons, Start - 1, objects);
            Assert.InRange(PendulumRegistry.Descriptors[node.DescriptorId].Size, 1, MetalDetectorNodeFields.Pages * 256);
            Assert.Equal((ulong)Index(detector), Field(node, MetalDetectorNodeFields.AssetField));
            Assert.Equal(Object, Field(node, MetalDetectorNodeFields.ItemInstanceField));
            Assert.Equal(0UL, Field(node, MetalDetectorNodeFields.UseBitsField));
            Assert.Null(weapons.DetectorOn);
        });
    }

    [Fact]
    public void A_detector_is_on_while_its_control_is_held_and_shows_what_it_finds()
    {
        MetalDetector detector = Detectors()[0];
        (_, RaidWeapons weapons, Dictionary<Guid, ulong> objects) = Prepare(detector);

        // Nothing shows on one that is off.
        weapons.ShowDetection(new Detection(1, 1, 0));
        Assert.Equal(0UL, Field(Node(weapons, Start - 1, objects), MetalDetectorNodeFields.DetectionAmountField));

        Run(weapons, objects, Start, Start, Pressed);
        Run(weapons, objects, Start + 1, Start + 10, Down);
        Assert.Equal(detector, weapons.DetectorOn);
        Assert.True(weapons.HeldItem.BeingUsed);
        weapons.ShowDetection(new Detection(32.0 / MetalDetectorNodeFields.DetectionMaximum, 16.5 / MetalDetectorNodeFields.DetectionMaximum, 0));
        PendulumVariable on = Node(weapons, Start + 10, objects);
        Assert.Equal((1UL, 32UL, 16UL),
            (Field(on, MetalDetectorNodeFields.UseBitsField), Field(on, MetalDetectorNodeFields.DetectionAmountField), Field(on, MetalDetectorNodeFields.DetectionAngleField)));

        Run(weapons, objects, Start + 11, Start + 13, Up);
        Assert.Null(weapons.DetectorOn);
        PendulumVariable off = Node(weapons, Start + 13, objects);
        Assert.Equal((0UL, 0UL), (Field(off, MetalDetectorNodeFields.UseBitsField), Field(off, MetalDetectorNodeFields.DetectionAmountField)));
    }

    [Fact]
    public void A_detector_that_is_on_takes_power_and_wears()
    {
        const int Seconds = 10;
        MetalDetector detector = Detectors()[0];
        (RaidInventory inventory, RaidWeapons weapons, Dictionary<Guid, ulong> objects) = Prepare(detector);
        Run(weapons, objects, Start, Start, Pressed);
        Run(weapons, objects, Start + 1, Start + (Seconds * Second), Down);

        Assert.Equal(SnapHookParameters.PowerMaximum - detector.ActivationCost - (Seconds * detector.PowerPerSecond), weapons.GadgetPower, 0.1);
        Run(weapons, objects, Start + (Seconds * Second) + 1, Start + (Seconds * Second) + 3, Up);
        Assert.Equal(Worn - detector.WearPerUse - (Seconds * detector.WearPerSecond), inventory.Containers[inventory.Belt].Items[0]!.Durability, 3);
    }

    [Fact]
    public void A_detector_goes_off_without_power_and_does_not_go_on_again_before_there_is_enough()
    {
        MetalDetector detector = Detectors()[0];
        (_, RaidWeapons weapons, Dictionary<Guid, ulong> objects) = Prepare(detector);
        uint lasts = Second * (uint)Math.Ceiling((SnapHookParameters.PowerMaximum - detector.ActivationCost) / detector.PowerPerSecond);
        Run(weapons, objects, Start, Start, Pressed);
        Run(weapons, objects, Start + 1, Start + lasts - Second, Down);
        Assert.NotNull(weapons.DetectorOn);
        Run(weapons, objects, Start + lasts - Second + 1, Start + lasts + Second, Down);
        Assert.Null(weapons.DetectorOn);

        uint later = Start + lasts + Second + 1;
        Run(weapons, objects, later, later + 3, Up);
        Run(weapons, objects, later + 4, later + 4, Pressed);
        Run(weapons, objects, later + 5, later + 8, Down);
        Assert.Null(weapons.DetectorOn);
    }

    private static MetalDetector[] Detectors()
    {
        MetalDetector[] detectors = [.. TestGameData.Data.BuriedLoot?.Detectors ?? []];
        Assert.SkipWhen(detectors.Length == 0, "the game data is older than the buried loot");
        return detectors;
    }

    private static int Index(MetalDetector detector) => TestGameData.Data.Items.ByTechnicalName[detector.TechnicalName].UsableIndex;

    // A raider who drew the detector and holds it.
    private static (RaidInventory Inventory, RaidWeapons Weapons, Dictionary<Guid, ulong> Objects) Prepare(MetalDetector detector)
    {
        RaidInventory inventory = new(TestGameData.Items, GadgetTests.AddGadget(WeaponTests.WithWeapons(), TestGameData.Data.Items.ByTechnicalName[detector.TechnicalName].AssetId, 0));
        Dictionary<Guid, ulong> objects = new() { [inventory.Containers[inventory.Belt].Items[0]!.Id] = Object };
        RaidWeapons weapons = new(inventory, TestGameData.Data);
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

    private static PendulumVariable Node(RaidWeapons weapons, uint frame, Dictionary<Guid, ulong> objects) =>
        weapons.Variables(frame, objects).Single(variable => variable.DescriptorId == MetalDetectorNodeFields.Descriptor);

    private static ulong Field(PendulumVariable node, int field) =>
        PendulumCodec.Integer(PendulumRegistry.Descriptors[node.DescriptorId].Fields[field], PendulumCodec.Default.Value(node.DescriptorId, node.Values));
}
