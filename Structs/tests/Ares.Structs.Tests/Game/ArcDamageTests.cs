using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Pendulum;

namespace Ares.Structs.Tests.Game;

public sealed class ArcDamageTests
{
    private static readonly ArcDamageEntry s_thrusterBreak = new(
        new Vector3D(12345.6, -54321.2, -3000.4),
        0,
        -1,
        -30,
        123.4,
        ArcDamageEntry.EventIdFlag + 41,
        true,
        6,
        ArcDamageSeverity.Effective,
        ArcDamageReason.Destroyed,
        ArcDamageType.Blunt,
        1,
        1234);

    private static readonly ArcDamageEntry s_frameShare = s_thrusterBreak with
    {
        CurrentHealth = 0.25,
        HealthChangeShare = -0.25,
        FromOriginalSource = false,
        AffectedPartId = 0,
        Severity = ArcDamageSeverity.Normal,
        Reason = ArcDamageReason.Damaged,
        ReplicationCounter = 3,
    };

    [Fact]
    public void A_range_spreads_its_steps_from_minimum_to_maximum()
    {
        PendulumRange health = ArcDamageEntry.HealthChangeRange;
        Assert.Equal(65535UL, health.Highest);
        Assert.Equal(0UL, health.Quantize(-1000));
        Assert.Equal(65535UL, health.Quantize(1000));
        // No change sits on the middle step, rounded up: the field's default.
        Assert.Equal(32768UL, health.Quantize(0));
        Assert.Equal(31784UL, health.Quantize(-30));
        // Out of range clamps; infinities clamp too.
        Assert.Equal(0UL, health.Quantize(-5000));
        Assert.Equal(65535UL, health.Quantize(double.PositiveInfinity));
        Assert.Throws<ArgumentException>(() => health.Quantize(double.NaN));
        Assert.Equal(-1000, health.Value(0));
        Assert.Equal(1000, health.Value(65535), 9);
        Assert.Equal(1000, health.Value(ulong.MaxValue), 9);
    }

    [Theory]
    [InlineData(-1.0, 0UL)]
    [InlineData(1.0, 15UL)]
    [InlineData(-0.5, 4UL)]
    [InlineData(0.0, 8UL)]
    public void The_health_change_share_has_sixteen_steps(double share, ulong quantized)
    {
        Assert.Equal(quantized, ArcDamageEntry.HealthChangeShareRange.Quantize(share));
    }

    [Fact]
    public void Server_event_times_count_from_minus_one_second()
    {
        PendulumRange time = ArcDamageEntry.ServerEventTimeRange;
        Assert.Equal(0UL, time.Quantize(-1));
        Assert.Equal(65535UL, time.Quantize(7200));
        Assert.Equal(1000.0, time.Value(time.Quantize(1000.0)), 1);
        Assert.InRange(time.Scale, 9.10, 9.11);
    }

    [Fact]
    public void The_typed_fields_fit_their_descriptors()
    {
        Assert.Equal(ArcDamageTable.DescriptorId, Arcs.Wasp.Blackboard.InitialState[Arcs.Wasp.Blackboard.DamageSlot].DescriptorId);
        Assert.Equal(ArcDebrisList.DescriptorId, Arcs.Wasp.Blackboard.InitialState[Arcs.Wasp.Blackboard.DebrisSlot].DescriptorId);
        IReadOnlyList<PendulumField> damage = PendulumRegistry.Descriptors[ArcDamageTable.DescriptorId].Fields;
        PendulumArrayField entries = (PendulumArrayField)damage[2];
        Assert.Equal(ArcDamageTable.Capacity, entries.Capacity);
        Assert.Equal(ArcDamageTable.UnknownValuesCapacity, ((PendulumArrayField)damage[3]).Capacity);
        PendulumRange[] ranges =
        [
            ArcDamageEntry.ImpactLocationRange, ArcDamageEntry.ImpactLocationRange, ArcDamageEntry.ImpactLocationRange,
            ArcDamageEntry.CurrentHealthRange, ArcDamageEntry.HealthChangeShareRange, ArcDamageEntry.HealthChangeRange,
            ArcDamageEntry.ServerEventTimeRange,
        ];
        for (int field = 0; field < ranges.Length; field++)
        {
            PendulumScalarField scalar = (PendulumScalarField)entries.ElementFields[field];
            Assert.Equal(ranges[field].Highest + 1, scalar.Maximum);
            // A default entry reads as no change, full health, no time, at the origin.
            Assert.Equal(ranges[field].Quantize(field switch
            {
                3 => 1,
                6 => -1,
                _ => 0,
            }), scalar.Default);
        }

        PendulumArrayField debris = (PendulumArrayField)PendulumRegistry.Descriptors[ArcDebrisList.DescriptorId].Fields[1];
        Assert.Equal(ArcDebrisList.Capacity, debris.Capacity);
        Assert.Equal(ArcDebrisEntry.LocationRange.Highest + 1, ((PendulumScalarField)debris.ElementFields[1]).Maximum);
    }

    [Fact]
    public void An_empty_table_and_list_are_the_defaults()
    {
        Assert.Empty(ArcDamageTable.Empty.Values());
        Assert.Empty(ArcDebrisList.Empty.Values());
        PendulumCodec codec = PendulumCodec.Default;
        Assert.Empty(ArcDamageTable.FromValue(codec.DefaultValue(ArcDamageTable.DescriptorId)).Entries);
        Assert.Empty(ArcDebrisList.FromValue(codec.DefaultValue(ArcDebrisList.DescriptorId)).Entries);
    }

    [Fact]
    public void A_damage_table_survives_its_value_bytes()
    {
        PendulumCodec codec = PendulumCodec.Default;
        ArcDamageTable table = new([s_thrusterBreak, s_frameShare], [7U]);
        byte[] value = codec.Value(ArcDamageTable.DescriptorId, table.Values());
        ArcDamageTable read = ArcDamageTable.FromValue(value);
        Assert.Equal(2, read.Entries.Count);
        Assert.Equal([7U], read.UnknownValues);
        Assert.Equal(value, codec.Value(ArcDamageTable.DescriptorId, read.Values()));

        ArcDamageEntry entry = read.Entries[0];
        // Locations come back within half a step (about 0.8 cm).
        double halfStep = 0.5 / ArcDamageEntry.ImpactLocationRange.Scale;
        Assert.InRange(Math.Abs(entry.ImpactLocation.X - s_thrusterBreak.ImpactLocation.X), 0, halfStep);
        Assert.InRange(Math.Abs(entry.ImpactLocation.Y - s_thrusterBreak.ImpactLocation.Y), 0, halfStep);
        Assert.InRange(Math.Abs(entry.ImpactLocation.Z - s_thrusterBreak.ImpactLocation.Z), 0, halfStep);
        Assert.Equal(0, entry.CurrentHealth);
        Assert.Equal(-1, entry.HealthChangeShare);
        Assert.Equal(-30, entry.HealthChange, 1);
        Assert.Equal(123.4, entry.ServerEventTime, 1);
        Assert.Equal(s_thrusterBreak with
        {
            ImpactLocation = entry.ImpactLocation,
            HealthChange = entry.HealthChange,
            ServerEventTime = entry.ServerEventTime,
        }, entry);
        Assert.Equal(0.25, read.Entries[1].CurrentHealth, 2);
        Assert.False(read.Entries[1].FromOriginalSource);
        Assert.Equal(ArcDamageReason.Damaged, read.Entries[1].Reason);
    }

    [Fact]
    public void Entries_send_only_the_fields_that_differ_from_the_defaults()
    {
        ArcDamageEntry quiet = new(default, 1, 0, 0, -1, int.MaxValue, true, 255, ArcDamageSeverity.Normal, ArcDamageReason.Damaged, ArcDamageType.Blunt, 0, 0);
        Assert.Empty(quiet.Values());
        PendulumValue only = Assert.Single((quiet with { AffectedPartId = 2 }).Values());
        Assert.Equal(new PendulumIntegerValue(9, 2), only);
        Assert.Throws<ArgumentException>(() => new ArcDamageTable([.. Enumerable.Repeat(quiet, ArcDamageTable.Capacity + 1)], []).Values());
    }

    [Fact]
    public void A_debris_list_survives_its_value_bytes()
    {
        PendulumQuaternion rotation = PendulumRotations.FromRotation(30, -10, 5, ArcDebrisEntry.RotationField);
        ArcDebrisEntry wreck = new(rotation, new Vector3D(400000.5, -123456.25, -40000), ArcDebrisEntry.OfPart(0), ArcDebrisEntry.WreckState);
        ArcDebrisEntry part = new(ArcDebrisEntry.RotationField.Default, new Vector3D(1, 2, 3), ArcDebrisEntry.OfPart(6), 0);
        Assert.Equal(0x8000_0006U, part.Id);
        Assert.Equal(6, part.PartId);
        Assert.Throws<ArgumentOutOfRangeException>(() => ArcDebrisEntry.OfPart(-1));

        PendulumCodec codec = PendulumCodec.Default;
        byte[] value = codec.Value(ArcDebrisList.DescriptorId, new ArcDebrisList([wreck, part]).Values());
        ArcDebrisList read = ArcDebrisList.FromValue(value);
        Assert.Equal(2, read.Entries.Count);
        Assert.Equal(rotation, read.Entries[0].Rotation);
        Assert.Equal(400000.5, read.Entries[0].Location.X, 1);
        Assert.Equal(-123456.25, read.Entries[0].Location.Y, 1);
        Assert.Equal(ArcDebrisEntry.WreckState, read.Entries[0].UnknownState);
        Assert.Equal(6, read.Entries[1].PartId);
        Assert.Equal(value, codec.Value(ArcDebrisList.DescriptorId, read.Values()));
        Assert.Throws<ArgumentException>(() => new ArcDebrisList([.. Enumerable.Repeat(part, ArcDebrisList.Capacity + 1)]).Values());
    }

    [Fact]
    public void A_frame_with_damage_and_debris_reads_back_from_the_wire()
    {
        ArcBlackboard wasp = Arcs.Wasp.Blackboard;
        PendulumCodec codec = PendulumCodec.Others;
        Dictionary<int, PendulumSlot> before = wasp.InitialState.ToDictionary(variable => variable.Slot,
            variable => new PendulumSlot(variable.Slot, variable.Position, variable.Size, variable.DescriptorId, codec.Value(variable.DescriptorId, variable.Values)));
        Dictionary<int, PendulumSlot> after = new(before);
        PendulumSlot damage = before[wasp.DamageSlot];
        PendulumSlot debris = before[wasp.DebrisSlot];
        after[wasp.DamageSlot] = damage with { Value = codec.Value(damage.DescriptorId!.Value, new ArcDamageTable([s_thrusterBreak], []).Values()) };
        ArcDebrisEntry wreck = new(ArcDebrisEntry.RotationField.Default, new Vector3D(10, 20, 30), ArcDebrisEntry.OfPart(0), ArcDebrisEntry.WreckState);
        after[wasp.DebrisSlot] = debris with { Value = codec.Value(debris.DescriptorId!.Value, new ArcDebrisList([wreck]).Values()) };

        BitWriter writer = new();
        codec.WriteFrame(writer, after.Values, before);
        Dictionary<int, PendulumSlot> read = codec.ReadFrame(new BitReader(writer.ToArray(), writer.Length), before);
        Assert.Equal(ArcDamageReason.Destroyed, Assert.Single(ArcDamageTable.FromValue(read[wasp.DamageSlot].Value).Entries).Reason);
        Assert.Equal(ArcDebrisEntry.WreckState, Assert.Single(ArcDebrisList.FromValue(read[wasp.DebrisSlot].Value).Entries).UnknownState);
    }
}
