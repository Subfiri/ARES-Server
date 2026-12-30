using Ares.Common.Game.Enemies;
using Ares.Common.Game.Inventory;
using Ares.Common.Testing;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Inventory;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.Tests.World;

/// <summary>Made-up ARC damage data shaped like the Wasp's, with the shipped damage rules.</summary>
internal static class ArcDamageSamples
{
    public const int Frame = 0;
    public const int ArmorLeft = 1;
    public const int ThrusterLeftFront = 5;
    public const int ThrusterLeftRear = 6;
    public const double Close = 300;
    public const double Mid = 3000;

    /// <summary>A shot of a Ferro I: 40 damage, x1.2 up to 5 m, x1.001 from 15 m to 180 m.</summary>
    public static FiredShot FerroI { get; } = Shot(FirearmStats.Of(SyntheticFirearms.Ferro, 0, []));

    /// <summary>Frame 110, armor 100, a core of 1300, a head, four thrusters of 30 and two weapons that cannot break, all on the frame.</summary>
    public static ArcDamageModel Wasp { get; } = new("/Game/Enemies/C_Wasp.C_Wasp_C", Frame,
    [
        Part(Frame, "Frame_01", ArcResistanceGroup.Normal, -1, 110),
        Part(ArmorLeft, "Armor_Side_L_01", ArcResistanceGroup.Normal, 0, 100),
        Part(2, "Armor_Side_R_01", ArcResistanceGroup.Normal, 0, 100),
        Part(3, "Core_01", ArcResistanceGroup.Critical, 0, 1300, critical: true),
        Part(4, "Head_01", ArcResistanceGroup.Fragile, 0, 1000),
        Part(ThrusterLeftFront, "Thruster_L_01", ArcResistanceGroup.Fragile, 0, 30, thruster: true),
        Part(ThrusterLeftRear, "Thruster_L_02", ArcResistanceGroup.Fragile, 0, 30, thruster: true),
        Part(7, "Thruster_R_01", ArcResistanceGroup.Fragile, 0, 30, thruster: true),
        Part(8, "Thruster_R_02", ArcResistanceGroup.Fragile, 0, 30, thruster: true),
        Part(9, "Weapon_LightRifle_L_01", ArcResistanceGroup.Sturdy, 0, 1000, indestructible: true),
        Part(10, "Weapon_LightRifle_R_01", ArcResistanceGroup.Sturdy, 0, 1000, indestructible: true),
    ],
    [
        new ArcHealthGroup([Frame], -1, 1),
        new ArcHealthGroup([ThrusterLeftFront], 0, 1),
        new ArcHealthGroup([7], 0, 1),
        new ArcHealthGroup([ThrusterLeftRear], 0, 1),
        new ArcHealthGroup([8], 0, 1),
        new ArcHealthGroup([9, 10], 0, 1),
    ],
    [
        new ArcCollisionClass(ArcCollisionType.VerySmall, 20, null, true),
        new ArcCollisionClass(ArcCollisionType.Small, 100, null, true),
        new ArcCollisionClass(ArcCollisionType.Medium, 300, null, true),
        new ArcCollisionClass(ArcCollisionType.VeryHeavy, 800, null, true),
    ], CanFly: true);

    private static ArcDamageRules Rules => ShippedContent.Value.ArcDamage;

    /// <summary>A shot's outcome on the sample Wasp with the sample Ferro.</summary>
    public static ArcDamageOutcome Shoot(ArcHealth health, int part, double distance) =>
        ArcDamageCalculator.Shoot(Rules, health.Model, health.Health, part, FerroI.Damage, distance);

    private static FiredShot Shot(FirearmStats stats) => new(1, GameNames.Items.FerroI, stats, stats.Damage, Guid.Empty);

    private static ArcDamagePart Part(int id, string bone, ArcResistanceGroup group, int parent, double health, bool critical = false, bool thruster = false,
        bool indestructible = false) =>
        new(id, bone, [], group, parent, health, indestructible, thruster, critical, PreferParent: false);
}

public sealed class ArcHealthTests
{
    private const double Precision = 1e-5;
    private const uint Shooter = 42;

    [Fact]
    public void A_mid_range_thruster_hit_writes_the_thruster_s_entry_and_the_frame_s_passed_on_entry_of_the_same_event()
    {
        ArcHealth health = new(ArcDamageSamples.Wasp);
        Assert.Equal((ArcLife.Alive, 0), (health.Life, health.Table.Entries.Count));
        Vector3D impact = new(1000, 2000, 300);
        IReadOnlyList<ArcDamageEntry> written = health.Apply(ArcDamageSamples.Shoot(health, ArcDamageSamples.ThrusterLeftFront, ArcDamageSamples.Mid),
            new ArcDamageEvent(ArcDamageEntry.EventIdFlag | 7, 123.5, impact, Shooter, ArcDamageType.Blunt));

        Assert.Equal(written, health.Table.Entries);
        (ArcDamageEntry thruster, ArcDamageEntry frame) = (written[0], written[1]);
        // The thruster takes 40 x 1.001 x 1.2 = 48.048 and loses its 30; the frame takes the whole 48.048.
        Assert.Equal((ArcDamageSamples.ThrusterLeftFront, 0.0, -1.0, -30.0), (thruster.AffectedPartId, thruster.CurrentHealth, thruster.HealthChangeShare, thruster.HealthChange));
        Assert.Equal((true, ArcDamageSeverity.Effective, ArcDamageReason.Destroyed, (byte)1), (thruster.FromOriginalSource, thruster.Severity, thruster.Reason, thruster.ReplicationCounter));
        Assert.Equal((ArcDamageSamples.Frame, false, ArcDamageSeverity.Normal, ArcDamageReason.Damaged), (frame.AffectedPartId, frame.FromOriginalSource, frame.Severity, frame.Reason));
        Assert.Equal(-48.048, frame.HealthChange, Precision);
        Assert.Equal((110 - 48.048) / 110, frame.CurrentHealth, Precision);
        Assert.All(written, entry => Assert.Equal((ArcDamageEntry.EventIdFlag | 7, 123.5, impact, Shooter, ArcDamageType.Blunt),
            (entry.EventId, entry.ServerEventTime, entry.ImpactLocation, entry.Instigator, entry.DamageType)));
        Assert.Equal((ArcLife.Broken, Shooter), (health.Life, health.LastInstigator));
        Assert.True(health.IsBroken(ArcDamageSamples.ThrusterLeftFront));
        Assert.Equal(ArcDebrisList.Empty, health.Debris);
    }

    [Fact]
    public void Two_close_thruster_hits_kill_it_and_the_parts_broken_with_the_frame_s_group_get_no_entries()
    {
        ArcHealth health = new(ArcDamageSamples.Wasp);
        health.Apply(ArcDamageSamples.Shoot(health, ArcDamageSamples.ThrusterLeftFront, ArcDamageSamples.Close), Event(1));
        ArcDamageOutcome second = ArcDamageSamples.Shoot(health, ArcDamageSamples.ThrusterLeftRear, ArcDamageSamples.Close);
        Assert.True(second.FrameDestroyed);
        Assert.Contains(second.Changes, change => change.Reason == ArcDamageReason.GroupDestroyed);
        health.Apply(second, Event(2));

        // 2 x 57.6 > 110: dead. The table holds the two thrusters and the frame, in first-damage order, the frame's entry replaced.
        Assert.Equal(ArcLife.Dead, health.Life);
        Assert.Equal([ArcDamageSamples.ThrusterLeftFront, ArcDamageSamples.Frame, ArcDamageSamples.ThrusterLeftRear], health.Table.Entries.Select(entry => (int)entry.AffectedPartId));
        ArcDamageEntry frame = health.Table.Entries[1];
        Assert.Equal((ArcDamageReason.Destroyed, 0.0, (byte)2, ArcDamageEntry.EventIdFlag | 2), (frame.Reason, frame.CurrentHealth, frame.ReplicationCounter, frame.EventId));
        Assert.Equal(-(110 - 57.6), frame.HealthChange, Precision);
        Assert.DoesNotContain(health.Table.Entries, entry => entry.Reason == ArcDamageReason.GroupDestroyed);
    }

    [Fact]
    public void A_dead_arc_s_wreck_is_its_frame_s_piece_and_rides_in_the_frames_with_the_damage_table()
    {
        ArcHealth health = new(ArcDamageSamples.Wasp);
        PendulumQuaternion level = ArcDebrisEntry.RotationField.Default;
        Assert.Throws<InvalidOperationException>(() => health.PlaceWreck(level, default));
        health.Apply(ArcDamageCalculator.DamageFrame(health.Model, health.Health, 500), Event(3));
        Assert.Equal(ArcLife.Dead, health.Life);
        ArcDamageEntry kill = Assert.Single(health.Table.Entries);
        // Frame damage strikes the frame itself.
        Assert.Equal((ArcDamageSamples.Frame, true, ArcDamageReason.Destroyed, -110.0), (kill.AffectedPartId, kill.FromOriginalSource, kill.Reason, kill.HealthChange));

        Vector3D at = new(468306, 555315, -35936);
        health.PlaceWreck(level, at);
        Assert.Equal(new ArcDebrisEntry(level, at, ArcDebrisEntry.OfPart(0), ArcDebrisEntry.WreckState), Assert.Single(health.Debris.Entries));

        ArcBlackboard wasp = Arcs.Wasp.Blackboard;
        IReadOnlyDictionary<int, PendulumSlot> state = ArcFrames.State(wasp, new ArcPose(at, default, 0, 0, true), ArcAiStates.Idle, damage: health.Table, debris: health.Debris);
        Assert.Equal(health.Table.Entries.Select(entry => (entry.AffectedPartId, entry.Reason, entry.EventId)),
            ArcDamageTable.FromValue(state[wasp.DamageSlot].Value).Entries.Select(entry => (entry.AffectedPartId, entry.Reason, entry.EventId)));
        ArcDebrisEntry piece = Assert.Single(ArcDebrisList.FromValue(state[wasp.DebrisSlot].Value).Entries);
        Assert.Equal((0, ArcDebrisEntry.WreckState), (piece.PartId, piece.UnknownState));
        Assert.Equal(at.X, piece.Location.X, 0.1);

        // A fresh ARC's slots keep their defaults.
        IReadOnlyDictionary<int, PendulumSlot> fresh = ArcFrames.State(wasp, new ArcPose(at, default, 0, 0, true), ArcAiStates.Idle, damage: ArcDamageTable.Empty, debris: ArcDebrisList.Empty);
        Assert.Equal(PendulumCodec.Default.DefaultValue(ArcDamageTable.DescriptorId), fresh[wasp.DamageSlot].Value);
        Assert.Equal(PendulumCodec.Default.DefaultValue(ArcDebrisList.DescriptorId), fresh[wasp.DebrisSlot].Value);
    }

    [Fact]
    public void A_part_s_newer_change_replaces_its_entry_in_place_and_counts_up()
    {
        ArcHealth health = new(ArcDamageSamples.Wasp);
        health.Apply(ArcDamageSamples.Shoot(health, ArcDamageSamples.ArmorLeft, ArcDamageSamples.Mid), Event(1));
        health.Apply(ArcDamageSamples.Shoot(health, ArcDamageSamples.ArmorLeft, ArcDamageSamples.Mid), Event(2));

        // The armor first, then the frame it passed damage to; both entries are the second event, each part's second change.
        Assert.Equal([ArcDamageSamples.ArmorLeft, ArcDamageSamples.Frame], health.Table.Entries.Select(entry => (int)entry.AffectedPartId));
        Assert.Equal((ArcDamageEntry.EventIdFlag | 2, (byte)2, true), (health.Table.Entries[0].EventId, health.Table.Entries[0].ReplicationCounter, health.Table.Entries[0].FromOriginalSource));
        Assert.Equal((ArcDamageEntry.EventIdFlag | 2, (byte)2, false), (health.Table.Entries[1].EventId, health.Table.Entries[1].ReplicationCounter, health.Table.Entries[1].FromOriginalSource));
        Assert.Equal(110 - (2 * 40.04), health.FrameHealth, Precision);
        Assert.Equal(ArcLife.Alive, health.Life);
        Assert.Empty(health.Apply(ArcDamageOutcome.None, Event(3)));
    }

    [Fact]
    public void Every_change_of_a_part_gets_another_number_than_the_one_before_however_many_there_are()
    {
        ArcDamageModel wasp = ArcDamageSamples.Wasp;
        ArcHealth health = new(wasp with { Parts = [.. wasp.Parts.Select(part => part with { MaxHealth = 100000 })] });
        List<byte> numbers = [];
        for (uint hit = 1; hit <= 600; hit++)
        {
            health.Apply(ArcDamageSamples.Shoot(health, ArcDamageSamples.ArmorLeft, ArcDamageSamples.Mid), Event(hit));
            numbers.Add(health.Table.Entries[0].ReplicationCounter);
        }

        Assert.All(numbers.Zip(numbers.Skip(1)), pair => Assert.NotEqual(pair.First, pair.Second));

        // 0 is what a part that never changed has.
        Assert.DoesNotContain((byte)0, numbers);
        Assert.Equal([254, 255, 1, 2], numbers.Skip(253).Take(4).Select(number => (int)number));
    }

    private static ArcDamageEvent Event(uint counter) => new(ArcDamageEntry.EventIdFlag | counter, counter, default, Shooter, ArcDamageType.Blunt);
}
