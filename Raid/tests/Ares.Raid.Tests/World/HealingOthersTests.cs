using Ares.Common.Testing;
using Ares.Raid.World.Journeys;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.Tests.World;

/// <summary>Healing items a raider uses on another one with the secondary control.</summary>
public sealed class HealingOthersTests
{
    private const string Bandage = "DA_Item_HealingHoT_Small";
    private const string VitaShot = "DA_Item_HealthPack_01";
    private const string Adrenaline = "DA_Item_AdrenalinShot";
    private const string AgaveJuice = "DA_Item_Consumable_AgaveJuice";
    private const double Hurt = 40;
    private const ulong Released = (1UL << WeaponProtocol.AllowPrimaryBit) | (1UL << FirearmProtocol.AllowSecondaryBit);
    private const ulong Pressed = Released | (1UL << WeaponProtocol.SecondaryDownBit);
    private const ulong Held = Pressed | (1UL << WeaponProtocol.SecondaryOldBit);

    [RealDataFact]
    public void A_bandage_held_long_enough_heals_the_other_raider_over_time_and_leaves_the_stack()
    {
        Ward ward = new(Bandage);
        ward.Hold(ward.HoldFrames);
        Assert.Empty(ward.Other.Member.Healing.HealsOverTime);
        Assert.Equal(3, ward.Left);
        Assert.True(ward.Medic.Member.Weapons.UseState is { BeingUsed: false, SecondaryBeingUsed: true });

        ward.Hold(3);
        HealOverTimeRun run = Assert.Single(ward.Other.Member.Healing.HealsOverTime);
        Assert.Equal((ward.Item, ward.Medic.Member.Id), (run.Item, run.By));
        Assert.Empty(ward.Medic.Member.Healing.HealsOverTime);
        Assert.Equal(2, ward.Left);
        Assert.True(ward.Medic.Member.Weapons.UseState is { BeingUsed: false, SecondaryBeingUsed: false });

        // Holding on starts no second use.
        ward.Hold(ward.HoldFrames + 3);
        Assert.Equal(2, ward.Left);
        Assert.Equal(Hurt, ward.Medic.Member.Vitals.Health);
    }

    [RealDataFact]
    public void A_vita_shot_heals_the_other_raider_at_once_and_their_journey_names_who_gave_it()
    {
        Ward ward = new(VitaShot);
        ward.Hold(ward.HoldFrames);
        Assert.Equal(Hurt, ward.Other.Member.Vitals.Health);

        ward.Hold(3);
        Assert.Equal((Hurt, Hurt + ward.Item.Amount), (ward.Medic.Member.Vitals.Health, ward.Other.Member.Vitals.Health));
        JourneyHit heal = Assert.Single(ward.Other.Member.Journey.Hits);
        Assert.Equal((-ward.Item.Amount, ward.Medic.Member.Id, ward.Other.Member.Id), (heal.HealthLost, heal.By, heal.Victim));
        Assert.Empty(ward.Medic.Member.Journey.Hits);
    }

    [RealDataFact]
    public void An_adrenaline_shot_gives_the_other_raider_its_stamina()
    {
        Ward ward = new(Adrenaline);
        ward.Hold(ward.HoldFrames + 3);
        Assert.NotEmpty(ward.Other.Member.Healing.StaminaOverTime);
        Assert.Empty(ward.Medic.Member.Healing.StaminaOverTime);
        Assert.Equal(2, ward.Left);
    }

    [RealDataFact]
    public void Agave_juice_hurts_the_other_raider_and_names_who_gave_it()
    {
        Assert.SkipUnless(TestGameData.Data.Items.HealingItemsByTechnicalName.ContainsKey(AgaveJuice), "The game data was extracted before it held Agave Juice.");
        Ward ward = new(AgaveJuice);
        ward.Hold(ward.HoldFrames + 3);
        Assert.Equal((Hurt, Hurt - ward.Item.Damage), (ward.Medic.Member.Vitals.Health, ward.Other.Member.Vitals.Health));
        Assert.NotEmpty(ward.Other.Member.Healing.StaminaOverTime);
        JourneyHit hit = Assert.Single(ward.Other.Member.Journey.Hits);
        Assert.Equal((ward.Item.Damage, ward.Medic.Member.Id, ward.Other.Member.Id, TestGameData.Data.Items.ByTechnicalName[AgaveJuice].AssetId),
            (hit.HealthLost, hit.By, hit.Victim, hit.ItemAssetId));
    }

    [RealDataTheory]
    [InlineData("nobody")]
    [InlineData("far away")]
    [InlineData("unhurt")]
    [InlineData("downed")]
    [InlineData("dead")]
    public void It_does_not_start_on(string whom)
    {
        Ward ward = new(VitaShot, distance: whom == "far away" ? 420 : 200);
        switch (whom)
        {
            case "nobody":
                ward.Medic.ItemUseTarget = 0;
                break;
            case "unhurt":
                ward.Other.Member.Vitals.SetHealth(ward.Other.Member.Vitals.MaxHealth);
                break;
            case "downed":
                Assert.True(ward.Other.Member.Vitals.Down());
                break;
            case "dead":
                Assert.True(ward.Other.Member.Vitals.Kill());
                break;
        }

        double health = ward.Other.Member.Vitals.Health;
        ward.Hold(5);
        Assert.False(ward.Medic.Member.Weapons.UseState?.SecondaryBeingUsed ?? false);
        ward.Hold(ward.HoldFrames);
        Assert.Equal((3L, health), (ward.Left, ward.Other.Member.Vitals.Health));
    }

    [RealDataTheory]
    [InlineData("release")]
    [InlineData("cancel")]
    [InlineData("walk away")]
    public void It_is_off_when_they(string end)
    {
        Ward ward = new(VitaShot);
        ward.Hold(ward.HoldFrames / 2);
        Assert.True(ward.Medic.Member.Weapons.UseState is { SecondaryBeingUsed: true });
        switch (end)
        {
            case "release":
                ward.Play(2, Released);
                break;
            case "cancel":
                ward.Medic.Member.Weapons.CancelUse(ward.Id);
                ward.Hold(1);
                break;
            case "walk away":
                ward.Place = ward.Place with { X = ward.Place.X - 260 };
                break;
        }

        ward.Hold((ward.HoldFrames / 2) + 5);
        Assert.False(ward.Medic.Member.Weapons.UseState!.Value.SecondaryBeingUsed);
        Assert.Equal((3L, Hurt), (ward.Left, ward.Other.Member.Vitals.Health));
    }

    // A raider with three of an item in hand and another of a different squad in front of them, both hurt.
    private sealed class Ward
    {
        private uint _frame;
        private double _at;
        private bool _holding;

        internal Ward(string item, double distance = 200)
        {
            Item = TestGameData.Data.Items.HealingItemsByTechnicalName[item];
            Medic = new ScriptedPlayer(loadout: HealingItemUseTests.AddBeltItem(WeaponTests.WithWeapons(), 0, TestGameData.Data.Items.ByTechnicalName[item].AssetId, 3));
            Other = new ScriptedPlayer(Medic, 43, loadout: InventoryTests.StandardLoadout() with { UserId = 43 });
            Medic.Possess();
            Other.Possess();
            _ = Medic.Settle(30, 101);
            (_, _at) = Other.Settle(30, 102);
            Medic.Member.Vitals.SetHealth(Hurt);
            Other.Member.Vitals.SetHealth(Hurt);
            Id = Medic.Member.Inventory.Containers[Medic.Member.Inventory.Belt].Items[0]!.Id;
            Vector3D other = Other.Member.Motion!.Motion.Position;
            Place = other with { X = other.X - distance };
            Medic.ItemUseTarget = Other.Player.Pawn;
            _frame = Medic.Channels.InputFrame!.Value;
            Medic.Equip(_frame + 1, Medic.Player.HeldItems[Id], 1);
            Play(40, Released);
        }

        internal ScriptedPlayer Medic { get; }

        internal ScriptedPlayer Other { get; }

        internal HealingItemDefinition Item { get; }

        internal Guid Id { get; }

        internal Vector3D Place { get; set; }

        internal int HoldFrames => (int)Math.Round(Item.HoldDuration / PawnBlackboard.TickSeconds);

        internal long Left => Medic.Member.Inventory.Containers[Medic.Member.Inventory.Belt].Items[0]?.Amount ?? 0;

        internal void Hold(int frames)
        {
            for (int step = 0; step < frames; step++)
            {
                Step(_holding ? Held : Pressed);
                _holding = true;
            }
        }

        internal void Play(int frames, ulong flags)
        {
            for (int step = 0; step < frames; step++)
            {
                Step(flags);
            }
        }

        private void Step(ulong flags)
        {
            Medic.AcknowledgeSent();
            Medic.Input(_frame, _frame + 1, position: Place, weaponFlags: flags);
            _frame++;
            Medic.Service(_at += 0.034);
        }
    }
}
