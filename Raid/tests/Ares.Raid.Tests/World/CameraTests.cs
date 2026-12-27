using Ares.Raid.World.Inventory;
using Ares.Raid.World.Movement;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.Tests.World;

/// <summary>The cameras of the game in hand: what their node tells the client, what they do to its holder, and the photos.</summary>
public sealed class CameraTests
{
    private const ulong Object = 36;
    private const ulong Gun = 35;
    private const ulong Up = (1UL << WeaponProtocol.AllowPrimaryBit) | (1UL << FirearmProtocol.AllowSecondaryBit);
    private const ulong AimPressed = Up | (1UL << WeaponProtocol.SecondaryDownBit);
    private const ulong AimHeld = AimPressed | (1UL << WeaponProtocol.SecondaryOldBit);
    private const ulong AimReleased = Up | (1UL << WeaponProtocol.SecondaryOldBit);
    private const ulong Shutter = Up | (1UL << (CameraInput.ShutterOldBit + 1));
    private const ulong Fire = Up | (1UL << WeaponProtocol.FireDownBit) | (1UL << WeaponProtocol.FirePressedBit);

    // It is drawn well before this frame.
    private const uint Start = 80;

    [Fact]
    public void Every_camera_is_drawn_from_the_belt_with_a_node_of_its_own()
    {
        Assert.All(Cameras(), camera =>
        {
            (_, RaidWeapons weapons, Dictionary<Guid, ulong> objects) = Prepare(camera);
            PendulumVariable node = Node(weapons, Start - 1, objects);

            Assert.Equal((ulong)Index(camera), Field(node, CameraNodeFields.AssetField));
            Assert.Equal(Object, Field(node, CameraNodeFields.ItemInstanceField));
            Assert.Equal(1UL << CameraNodeFields.AutoFocusBit, Field(node, CameraNodeFields.BitsField));
            Assert.Equal((ulong)(camera.DefaultFocalLength * CameraNodeFields.FocalLengthSteps), Field(node, CameraNodeFields.FocalLengthField));
            Assert.Equal(camera.DefaultAperture, camera.Apertures[(int)Field(node, CameraNodeFields.ApertureField)]);
            Assert.Equal((0x7FFFFFFFUL, 0x7FFFFFFFUL), (Field(node, CameraNodeFields.FlashPressTimeField), Field(node, CameraNodeFields.LastUseTimeField)));
        });
    }

    [Fact]
    public void A_photo_is_told_once_with_how_wide_it_is_and_its_client_needs_no_frame_for_it()
    {
        CameraItemDefinition camera = Cameras()[0];
        (_, RaidWeapons weapons, Dictionary<Guid, ulong> objects) = Prepare(camera);
        uint version = weapons.Version;
        Run(weapons, objects, Start, Start, AimPressed);
        Assert.False(weapons.HeldItem.ZoomAllowed);
        Run(weapons, objects, Start + 1, Start + 1, AimReleased);
        Assert.True(weapons.HeldItem is { EnablesZoom: true, ZoomAllowed: true, ForcingZoom: true, SecondaryBeingUsed: true });
        Run(weapons, objects, Start + 2, Start + 2, Shutter);

        Assert.Equal(new TakenPhoto(Start + 2, camera.HorizontalFieldOfView(camera.DefaultFocalLength), Selfie: false), Assert.Single(weapons.TakePhotos()));
        Assert.Empty(weapons.TakePhotos());
        Assert.Equal((1, version), (weapons.PhotosTaken, weapons.Version));

        PendulumVariable node = Node(weapons, Start + 2, objects);
        Assert.Equal((1UL << CameraNodeFields.AutoFocusBit) | (1UL << CameraNodeFields.CameraUpBit) | (1UL << CameraNodeFields.SecondaryUseBit), Field(node, CameraNodeFields.BitsField));
        Assert.Equal((0x80000001UL, 0x80000000UL), (Field(node, CameraNodeFields.PhotoCountField), Field(node, CameraNodeFields.FlashCountField)));

        // Other players see it too, and the frame before still has none.
        Assert.Equal(0x80000001UL, Field(weapons.ObservedVariables(Start + 2, SnapHookUse.None).Single(IsCamera), CameraNodeFields.PhotoCountField));
        Assert.Equal(0x80000000UL, Field(Node(weapons, Start + 1, objects), CameraNodeFields.PhotoCountField));
    }

    // Empty hands go down first, then the camera is drawn.
    [Theory]
    [InlineData(42)]
    [InlineData(50)]
    public void A_press_made_while_the_hand_switches_to_it_raises_it_and_firing_does_nothing(uint press)
    {
        (_, RaidWeapons weapons, Dictionary<Guid, ulong> objects) = Prepare(Cameras()[0], drawn: false);
        Run(weapons, objects, 40, press - 1, Up);
        Run(weapons, objects, press, press, AimPressed);
        Run(weapons, objects, press + 1, 52, AimHeld);
        Assert.False(weapons.HeldItem.ForcingZoom);
        Run(weapons, objects, 53, 70, AimHeld);
        Assert.True(weapons.HeldItem.ForcingZoom);

        Run(weapons, objects, 71, 71, Fire);
        Run(weapons, objects, 72, Start, Up);
        Assert.False(weapons.HeldItem.BeingUsed);
        Assert.True(weapons.HeldItem.ForcingZoom);
        Assert.Empty(weapons.TakePhotos());
    }

    [Fact]
    public void Another_item_waits_until_the_camera_is_down_for_a_moment()
    {
        (RaidInventory inventory, RaidWeapons weapons, Dictionary<Guid, ulong> objects) = Prepare(Cameras()[0]);
        objects.Add(inventory.Containers[inventory.Loadout].Items[InventoryBlackboard.Firearm1Slot]!.Id, Gun);
        Run(weapons, objects, Start, Start, AimPressed);
        Run(weapons, objects, Start + 1, Start + 9, AimReleased);
        Run(weapons, objects, Start + 10, Start + 10, AimPressed);
        Run(weapons, objects, Start + 11, Start + 12, AimReleased);
        Assert.False(weapons.HeldItem.SecondaryBeingUsed);

        const uint Lowered = Start + 12;
        Run(weapons, objects, Lowered + 1, Lowered + 30, Up, Gun, 2);
        Assert.False(weapons.EquipTargetSet(Lowered + 30));
        Run(weapons, objects, Lowered + 31, Lowered + 31, Up, Gun, 2);
        Assert.True(weapons.EquipTargetSet(Lowered + 31));
    }

    [Fact]
    public void Its_settings_stay_and_it_comes_back_down()
    {
        (RaidInventory inventory, RaidWeapons weapons, Dictionary<Guid, ulong> objects) = Prepare(Cameras()[0]);
        objects.Add(inventory.Containers[inventory.Loadout].Items[InventoryBlackboard.Firearm1Slot]!.Id, Gun);
        Run(weapons, objects, Start, Start, AimPressed);
        Run(weapons, objects, Start + 1, Start + 1, AimReleased);
        for (uint frame = Start + 2; frame < Start + 10; frame++)
        {
            weapons.Apply(new WeaponInput(frame, Up, Object, 1) { Camera = new CameraInput(Up) { SmoothScroll = 1 } }, objects);
        }

        ulong zoomed = Field(Node(weapons, Start + 9, objects), CameraNodeFields.FocalLengthField);
        Assert.True(zoomed > Field(Node(weapons, Start, objects), CameraNodeFields.FocalLengthField));

        // The gun is drawn while the camera is still up, which ends its use.
        Run(weapons, objects, Start + 10, Start + 60, Up, Gun, 2);
        Assert.NotNull(weapons.Firearm);
        Assert.False(weapons.HeldItem.ForcingZoom);
        Run(weapons, objects, Start + 61, Start + 140, Up, Object, 3);
        PendulumVariable node = Node(weapons, Start + 140, objects);
        Assert.Equal((zoomed, 1UL << CameraNodeFields.AutoFocusBit), (Field(node, CameraNodeFields.FocalLengthField), Field(node, CameraNodeFields.BitsField)));
    }

    private static CameraItemDefinition[] Cameras()
    {
        CameraItemDefinition[] cameras = [.. TestGameData.Data.Items.Cameras];
        Assert.SkipWhen(cameras.Length == 0, "The game data was extracted before it held the cameras.");
        return cameras;
    }

    private static int Index(CameraItemDefinition camera) => TestGameData.Data.Items.ByTechnicalName[camera.TechnicalName].UsableIndex;

    // A raider who holds the camera, or is about to draw it on frame 40.
    private static (RaidInventory Inventory, RaidWeapons Weapons, Dictionary<Guid, ulong> Objects) Prepare(CameraItemDefinition camera, bool drawn = true)
    {
        RaidInventory inventory = new(TestGameData.Items, GadgetTests.AddGadget(WeaponTests.WithWeapons(), TestGameData.Data.Items.ByTechnicalName[camera.TechnicalName].AssetId, 0));
        Dictionary<Guid, ulong> objects = new() { [inventory.Containers[inventory.Belt].Items[0]!.Id] = Object };
        RaidWeapons weapons = new(inventory, TestGameData.Data);
        Run(weapons, objects, 30, 39, Up, 0, 0);
        if (drawn)
        {
            Run(weapons, objects, 40, Start - 1, Up);
        }

        return (inventory, weapons, objects);
    }

    private static void Run(RaidWeapons weapons, Dictionary<Guid, ulong> objects, uint from, uint to, ulong flags, ulong target = Object, byte change = 1)
    {
        for (uint frame = from; frame <= to; frame++)
        {
            weapons.Apply(new WeaponInput(frame, flags, target, change) { Camera = new CameraInput(flags) }, objects);
        }
    }

    private static bool IsCamera(PendulumVariable variable) => variable.DescriptorId == CameraNodeFields.Descriptor;

    private static PendulumVariable Node(RaidWeapons weapons, uint frame, Dictionary<Guid, ulong> objects) => weapons.Variables(frame, objects).Single(IsCamera);

    private static ulong Field(PendulumVariable node, int field) =>
        PendulumCodec.Integer(PendulumRegistry.Descriptors[node.DescriptorId].Fields[field], PendulumCodec.Default.Value(node.DescriptorId, node.Values));
}
