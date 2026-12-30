using Ares.Common.Testing;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Journeys;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>Whom a spray heals.</summary>
public sealed class HealingSpraysTests
{
    private const double Hurt = 40;

    [RealDataFact]
    public void Its_primary_use_heals_only_who_holds_it()
    {
        (ScriptedPlayer medic, ScriptedPlayer other, double at) = Two();
        medic.Raid.Sprays.Apply(medic.Member, new SprayApplication(SprayTests.Spray, OnSelf: true, Ahead: false), Facing(other, 100), at);
        Assert.Equal((Hurt + 1, Hurt), (medic.Member.Vitals.Health, other.Member.Vitals.Health));

        // Also while the raid does not know how they stand.
        medic.Raid.Sprays.Apply(medic.Member, new SprayApplication(SprayTests.Spray, OnSelf: true, Ahead: true), null, at);
        Assert.Equal((Hurt + 2, Hurt), (medic.Member.Vitals.Health, other.Member.Vitals.Health));
    }

    [RealDataFact]
    public void Its_secondary_use_heals_a_raider_of_another_squad_in_front_but_not_who_holds_it()
    {
        (ScriptedPlayer medic, ScriptedPlayer other, double at) = Two();
        Assert.DoesNotContain(other.Member.Id, medic.Member.Party);
        Spray(medic, Facing(other, 100), at);
        Assert.Equal((Hurt, Hurt + 1), (medic.Member.Vitals.Health, other.Member.Vitals.Health));
    }

    [RealDataTheory]
    [InlineData(230, 0, true)]
    [InlineData(320, 0, false)]
    [InlineData(100, 180, false)]
    [InlineData(150, 90, false)]
    public void Its_secondary_use_reaches_only_as_far_as_its_shape(double distance, double turned, bool reached)
    {
        (ScriptedPlayer medic, ScriptedPlayer other, double at) = Two();
        Spray(medic, Facing(other, distance) with { Yaw = double.DegreesToRadians(turned) }, at);
        Assert.Equal(reached ? Hurt + 1 : Hurt, other.Member.Vitals.Health);
    }

    [RealDataFact]
    public void Who_is_down_gets_nothing()
    {
        (ScriptedPlayer medic, ScriptedPlayer other, double at) = Two();
        Assert.True(other.Member.Vitals.Down());
        double health = other.Member.Vitals.Health;
        Spray(medic, Facing(other, 100), at);
        Assert.Equal((PlayerStateStatus.Dbno, health), (other.Member.Vitals.Status, other.Member.Vitals.Health));
    }

    [RealDataFact]
    public void A_second_of_healing_is_one_entry_in_the_journey_of_who_got_it()
    {
        (ScriptedPlayer medic, ScriptedPlayer other, double at) = Two();
        for (int application = 0; application < 10; application++)
        {
            Spray(medic, Facing(other, 100), at + (application * 0.1));
        }

        other.Raid.Sprays.NoteHeals(at + 0.9);
        Assert.Empty(other.Member.Journey.Hits);
        other.Raid.Sprays.NoteHeals(at + 1);
        JourneyHit heal = Assert.Single(other.Member.Journey.Hits);
        Assert.Equal((-10.0, medic.Member.Id, other.Member.Id), (heal.HealthLost, heal.By, heal.Victim));
        Assert.Empty(medic.Member.Journey.Hits);
    }

    [RealDataFact]
    public void A_raider_draws_the_vita_spray_from_the_belt_and_heals_another_with_it()
    {
        Assert.SkipWhen(TestGameData.Data.Items.HealthSprays.IsEmpty, "The game data was extracted before it held the sprays that heal.");
        const ulong Released = (1UL << WeaponProtocol.AllowPrimaryBit) | (1UL << FirearmProtocol.AllowSecondaryBit);
        const ulong Pressed = Released | (1UL << WeaponProtocol.SecondaryDownBit);
        const ulong Held = Pressed | (1UL << WeaponProtocol.SecondaryOldBit);
        ScriptedPlayer medic = new(loadout: GadgetTests.AddGadget(WeaponTests.WithWeapons(), TestGameData.Data.Items.ByTechnicalName[SprayTests.TechnicalName].AssetId, 0)) { Yaw = 0 };
        (ScriptedPlayer other, double at) = Join(medic);
        RaidInventory inventory = medic.Member.Inventory;
        ContainerItem spray = inventory.Containers[inventory.Belt].Items[0]!;
        ulong itemObject = medic.Player.HeldItems[spray.Id];
        Vector3D place = Facing(other, 100).Feet;
        uint frame = medic.Channels.InputFrame!.Value;
        medic.Equip(frame + 1, itemObject, 1);
        Play(40, _ => Released);
        Assert.Equal(1, medic.Member.Weapons.QuickItemRequests);
        Assert.Equal((Hurt, Hurt), (medic.Member.Vitals.Health, other.Member.Vitals.Health));

        medic.Sent.Clear();
        Play(30, step => step == 0 ? Pressed : Held);
        Assert.Equal((Hurt, Hurt + 10), (medic.Member.Vitals.Health, other.Member.Vitals.Health));
        Assert.Equal(1, Sent(true));
        Play(5, step => step == 0 ? Released | (1UL << WeaponProtocol.SecondaryOldBit) : Released);
        Assert.Equal(1, Sent(false));
        Assert.Equal(Hurt + 10, other.Member.Vitals.Health);
        Assert.Equal(0.5 - 0.066, inventory.Containers[inventory.Belt].Items[0]!.Durability, 1e-6);
        return;

        void Play(int frames, Func<int, ulong> flags)
        {
            for (int step = 0; step < frames; step++)
            {
                medic.AcknowledgeSent();
                medic.Input(frame, frame + 1, position: place, weaponFlags: flags(step));
                frame++;
                medic.Service(at += 0.034);
            }
        }

        int Sent(bool sprays)
        {
            ulong itemClass = medic.Raid.Imports.Classes[medic.Raid.Imports.HeldItemClasses[spray.AssetIndex]];
            ItemUseState state = new(spray.Id, false, null) { SecondaryBeingUsed = sprays };
            ChannelBunch expected = Bunches.Actor(ChannelLayout.Controller, medic.Raid.State.ItemBeingUsedContent(medic.Player, itemObject, itemClass, state).Write);
            return medic.Sent.Count(bunch => bunch.Channel == ChannelLayout.Controller && bunch.PayloadBits == expected.PayloadBits
                && bunch.Payload.AsSpan().SequenceEqual(expected.Payload));
        }
    }

    private static void Spray(ScriptedPlayer by, MeleePose pose, double at) =>
        by.Raid.Sprays.Apply(by.Member, new SprayApplication(SprayTests.Spray, OnSelf: false, Ahead: true), pose, at);

    // Someone who looks along the X axis at a raider that far away.
    private static MeleePose Facing(ScriptedPlayer target, double distance)
    {
        Vector3D feet = target.Member.Motion!.Motion.Position;
        return new MeleePose(feet with { X = feet.X - distance }, Low: false, Yaw: 0, Pitch: 0);
    }

    // Two raiders of different squads who are both hurt.
    private static (ScriptedPlayer Medic, ScriptedPlayer Other, double At) Two()
    {
        ScriptedPlayer medic = new(loadout: InventoryTests.StandardLoadout());
        (ScriptedPlayer other, double at) = Join(medic);
        return (medic, other, at);
    }

    // Lets a raider of another squad into the raid of the first, both hurt.
    private static (ScriptedPlayer Other, double At) Join(ScriptedPlayer medic)
    {
        ScriptedPlayer other = new(medic, 43, loadout: InventoryTests.StandardLoadout() with { UserId = 43 });
        medic.Possess();
        other.Possess();
        (_, double at) = medic.Settle(30, 101);
        (_, at) = other.Settle(30, at);
        medic.Member.Vitals.SetHealth(Hurt);
        other.Member.Vitals.SetHealth(Hurt);
        return (other, at);
    }

    [Theory]
    [InlineData(100, 0, true)]
    [InlineData(230, 0, true)]
    [InlineData(320, 0, false)]
    [InlineData(100, 180, false)]
    [InlineData(150, 90, false)]
    public void Synthetic_spray_shape_matches_distance_and_yaw_bounds(double distance, double turnedDegrees, bool expectedHit)
    {
        MeleePose pose = new(new Vector3D(-distance, 0, 0), Low: false, Yaw: double.DegreesToRadians(turnedDegrees), Pitch: 0);
        WorldBall[] balls = SprayShape.Balls(SprayTests.Spray.Reach, SprayTests.Spray.Reach.Balls, pose);
        Assert.Equal(SprayTests.Spray.Reach.Balls.Length, balls.Length);

        ArcSensedPlayer target = new(Target: 99, Location: default, Velocity: default, Stance: default, Crouched: false, Locomotion: default, SpawnedAt: 0)
        {
            Status = PlayerStateStatus.Alive,
        };
        Assert.Equal(expectedHit, SprayShape.Touches(balls, target));
    }
}
