using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Pendulum;

namespace Ares.Structs.Game.Enemies;

/// <summary>Why a part's health changed (the game's health change reason).</summary>
public enum ArcDamageReason : byte
{
    /// <summary>The part took damage and still has health.</summary>
    Damaged = 1,

    /// <summary>The part's health reached 0.</summary>
    Destroyed = 2,

    /// <summary>The part was destroyed by a chain destruction of the ARC itself (the instigator is the ARC).</summary>
    ChainDestroyed = 4,

    /// <summary>The part broke because its health group broke (the frame's group takes every other part along).</summary>
    GroupDestroyed = 8,
}

/// <summary>How effective a hit was against the part, which picks the look of the shooter's hit feedback.</summary>
public enum ArcDamageSeverity : byte
{
    /// <summary>Ordinary damage.</summary>
    Normal = 0,

    /// <summary>Ordinary damage on a core or weak point.</summary>
    Critical = 1,

    /// <summary>At most 30 % of the raw damage got through (armor).</summary>
    Ineffective = 2,

    /// <summary>Ineffective damage on a core or weak point.</summary>
    IneffectiveCritical = 3,

    /// <summary>More than the raw damage got through (a fragile or weak part).</summary>
    Effective = 4,

    /// <summary>Effective damage on a core or weak point.</summary>
    EffectiveCritical = 5,
}

/// <summary>The kind of damage (the game's damage type).</summary>
public enum ArcDamageType : byte
{
    /// <summary>Bullets and other physical hits.</summary>
    Blunt = 0,

    /// <summary>Explosions.</summary>
    Explosive = 1,

    /// <summary>Fire.</summary>
    Thermal = 2,

    /// <summary>Electricity.</summary>
    Shock = 3,

    /// <summary>Melee hits.</summary>
    Melee = 4,

    /// <summary>Damage that ignores armor.</summary>
    ArmorBypass = 5,

    /// <summary>Damage that only hurts armor.</summary>
    ArmorOnly = 6,
}

/// <summary>The damage of an attack, such as an ARC part's or a lightning strike's (<c>FDamageTypeAndValue</c>).</summary>
/// <param name="Type">The damage type.</param>
/// <param name="Amount">The damage.</param>
public sealed record ArcAttackDamage(ArcDamageType Type, double Amount);

/// <summary>
/// One part's latest health change in an ARC's damage table (<see cref="ArcDamageTable"/>): the client turns a new
/// entry into the shooter's hit feedback when <see cref="Instigator"/> is its own pawn, and breaks the part off when its
/// health reaches 0.
/// </summary>
/// <param name="ImpactLocation">Where the hit landed, in world units (see <see cref="ImpactLocationRange"/>).</param>
/// <param name="CurrentHealth">The part's health after the change as a share of its maximum, 0 to 1 (see <see cref="CurrentHealthRange"/>).</param>
/// <param name="HealthChangeShare">The change as a share of the part's maximum health, -1 to 1 (see <see cref="HealthChangeShareRange"/>).</param>
/// <param name="HealthChange">The change in health points, negative for damage (see <see cref="HealthChangeRange"/>).</param>
/// <param name="ServerEventTime">The server's world time of the change in seconds, or -1 for none (see <see cref="ServerEventTimeRange"/>).</param>
/// <param name="EventId">Id of the damage event, unique on the server.</param>
/// <param name="FromOriginalSource">Whether the part was hit itself (false: damage passed on from a hit part to the frame or a parent).</param>
/// <param name="AffectedPartId">The part whose health changed.</param>
/// <param name="Severity">How effective the hit was.</param>
/// <param name="Reason">Why the health changed.</param>
/// <param name="DamageType">The kind of damage.</param>
/// <param name="ReplicationCounter">
/// 1 on the part's first health change, and never the number of the change before: a client passes over an entry with the number it last
/// saw of the part.
/// </param>
/// <param name="Instigator">Network id of the pawn that caused the change (the ARC itself for a chain destruction), 0 for none.</param>
public sealed record ArcDamageEntry(
    Vector3D ImpactLocation,
    double CurrentHealth,
    double HealthChangeShare,
    double HealthChange,
    double ServerEventTime,
    uint EventId,
    bool FromOriginalSource,
    byte AffectedPartId,
    ArcDamageSeverity Severity,
    ArcDamageReason Reason,
    ArcDamageType DamageType,
    byte ReplicationCounter,
    uint Instigator)
{
    /// <summary>Quantization of each impact location axis.</summary>
    public static PendulumRange ImpactLocationRange { get; } = new(-800000, 800000, 20);

    /// <summary>Quantization of <see cref="CurrentHealth"/>.</summary>
    public static PendulumRange CurrentHealthRange { get; } = new(0, 1, 8);

    /// <summary>Quantization of <see cref="HealthChangeShare"/>.</summary>
    public static PendulumRange HealthChangeShareRange { get; } = new(-1, 1, 4);

    /// <summary>Quantization of <see cref="HealthChange"/>: steps of 2000 / 65535 health points.</summary>
    public static PendulumRange HealthChangeRange { get; } = new(-1000, 1000, 16);

    /// <summary>Quantization of <see cref="ServerEventTime"/>: about 9.1 steps per second, up to two hours.</summary>
    public static PendulumRange ServerEventTimeRange { get; } = new(-1, 7200, 16);

    /// <summary>The <see cref="EventId"/> flag every event id carries above its counter.</summary>
    public const uint EventIdFlag = 0x8000_0000;

    /// <summary>The element fields, in wire order.</summary>
    internal static IReadOnlyList<PendulumField> Fields =>
        ((PendulumArrayField)PendulumRegistry.Descriptors[ArcDamageTable.DescriptorId].Fields[ArcDamageTable.EntriesField]).ElementFields;

    /// <summary>The entry as array element values: the fields that differ from their defaults.</summary>
    /// <returns>The element's values.</returns>
    public IReadOnlyList<PendulumValue> Values()
    {
        ulong[] wire =
        [
            ImpactLocationRange.Quantize(ImpactLocation.X),
            ImpactLocationRange.Quantize(ImpactLocation.Y),
            ImpactLocationRange.Quantize(ImpactLocation.Z),
            CurrentHealthRange.Quantize(CurrentHealth),
            HealthChangeShareRange.Quantize(HealthChangeShare),
            HealthChangeRange.Quantize(HealthChange),
            ServerEventTimeRange.Quantize(ServerEventTime),
            EventId,
            FromOriginalSource ? 1UL : 0UL,
            AffectedPartId,
            (ulong)Severity,
            (ulong)Reason,
            (ulong)DamageType,
            ReplicationCounter,
            Instigator,
        ];
        return ArcSlotValues.Changed(Fields, wire);
    }

    /// <summary>Reads an entry from an array element's bytes.</summary>
    /// <param name="element">The element bytes (the array's stride).</param>
    /// <returns>The entry.</returns>
    public static ArcDamageEntry FromElement(byte[] element)
    {
        ArgumentNullException.ThrowIfNull(element);
        IReadOnlyList<PendulumField> fields = Fields;
        return new ArcDamageEntry(
            new Vector3D(ImpactLocationRange.Value(Get(0)), ImpactLocationRange.Value(Get(1)), ImpactLocationRange.Value(Get(2))),
            CurrentHealthRange.Value(Get(3)),
            HealthChangeShareRange.Value(Get(4)),
            HealthChangeRange.Value(Get(5)),
            ServerEventTimeRange.Value(Get(6)),
            (uint)Get(7),
            Get(8) != 0,
            (byte)Get(9),
            (ArcDamageSeverity)Get(10),
            (ArcDamageReason)Get(11),
            (ArcDamageType)Get(12),
            (byte)Get(13),
            (uint)Get(14));

        ulong Get(int field) => PendulumCodec.Integer(fields[field], element);
    }
}

/// <summary>
/// An ARC's damage table: the variable in <see cref="ArcBlackboard.DamageSlot"/>. It holds one entry per part that
/// has taken damage, in the order the parts were first damaged; a part's newer change replaces its entry in place.
/// </summary>
/// <param name="Entries">The entries, at most what the ARC's descriptor holds (see <see cref="CapacityOf"/>).</param>
/// <param name="UnknownValues">A second list of up to <see cref="UnknownValuesCapacity"/> values, normally empty.</param>
public sealed record ArcDamageTable(IReadOnlyList<ArcDamageEntry> Entries, IReadOnlyList<uint> UnknownValues)
{
    /// <summary>Descriptor of the damage table variable.</summary>
    public const int DescriptorId = 17;

    /// <summary>Most entries the table holds.</summary>
    public const int Capacity = 31;

    /// <summary>Descriptor of the damage table variable of an ARC with more parts than <see cref="Capacity"/>; its entries are the same.</summary>
    public const int LargeDescriptorId = 13;

    /// <summary>Most entries the table of <see cref="LargeDescriptorId"/> holds.</summary>
    public const int LargeCapacity = 63;

    /// <summary>Descriptor of the damage table variable of an ARC with more parts than <see cref="LargeCapacity"/>; its entries are the same.</summary>
    public const int VeryLargeDescriptorId = 14;

    /// <summary>Most entries the table of <see cref="VeryLargeDescriptorId"/> holds.</summary>
    public const int VeryLargeCapacity = 100;

    /// <summary>Most values <see cref="UnknownValues"/> holds.</summary>
    public const int UnknownValuesCapacity = 4;

    internal const int CountField = 0;
    internal const int UnknownCountField = 1;
    internal const int EntriesField = 2;
    internal const int UnknownValuesField = 3;

    /// <summary>A table without entries (a freshly spawned ARC's).</summary>
    public static ArcDamageTable Empty { get; } = new([], []);

    /// <summary>Most entries a damage table variable holds.</summary>
    /// <param name="descriptorId">The variable's descriptor: <see cref="DescriptorId"/>, <see cref="LargeDescriptorId"/> or <see cref="VeryLargeDescriptorId"/>.</param>
    /// <returns>The count.</returns>
    public static int CapacityOf(int descriptorId) => descriptorId switch
    {
        DescriptorId => Capacity,
        LargeDescriptorId => LargeCapacity,
        VeryLargeDescriptorId => VeryLargeCapacity,
        _ => throw new ArgumentOutOfRangeException(nameof(descriptorId), descriptorId, "Not a damage table's descriptor"),
    };

    /// <summary>The table as the variable's field values: the fields that differ from their defaults.</summary>
    /// <param name="descriptorId">The variable's descriptor: <see cref="DescriptorId"/>, <see cref="LargeDescriptorId"/> or <see cref="VeryLargeDescriptorId"/>.</param>
    /// <returns>The values.</returns>
    /// <exception cref="ArgumentException">A list holds more than its capacity.</exception>
    public IReadOnlyList<PendulumValue> Values(int descriptorId = DescriptorId)
    {
        ArgumentNullException.ThrowIfNull(Entries);
        ArgumentNullException.ThrowIfNull(UnknownValues);
        if (Entries.Count > CapacityOf(descriptorId) || UnknownValues.Count > UnknownValuesCapacity)
        {
            throw new ArgumentException("A damage table holds at most 31 entries, a large one 63, a very large one 100, and 4 unknown values");
        }

        List<PendulumValue> values = [];
        ArcSlotValues.AddList(values, CountField, EntriesField, [.. Entries.Select(entry => entry.Values())]);
        IReadOnlyList<PendulumField> unknownFields = ((PendulumArrayField)PendulumRegistry.Descriptors[DescriptorId].Fields[UnknownValuesField]).ElementFields;
        ArcSlotValues.AddList(values, UnknownCountField, UnknownValuesField, [.. UnknownValues.Select(value => ArcSlotValues.Changed(unknownFields, [value]))]);
        return values;
    }

    /// <summary>Reads a table from the variable's value bytes.</summary>
    /// <param name="value">The value bytes (the descriptor's size).</param>
    /// <param name="descriptorId">The variable's descriptor: <see cref="DescriptorId"/>, <see cref="LargeDescriptorId"/> or <see cref="VeryLargeDescriptorId"/>.</param>
    /// <returns>The table.</returns>
    public static ArcDamageTable FromValue(byte[] value, int descriptorId = DescriptorId)
    {
        ArgumentNullException.ThrowIfNull(value);
        IReadOnlyList<PendulumField> fields = PendulumRegistry.Descriptors[descriptorId].Fields;
        PendulumArrayField unknown = (PendulumArrayField)fields[UnknownValuesField];
        return new ArcDamageTable(
            [.. ArcSlotValues.Elements(value, fields, CountField, EntriesField).Select(ArcDamageEntry.FromElement)],
            [.. ArcSlotValues.Elements(value, fields, UnknownCountField, UnknownValuesField).Select(element => (uint)PendulumCodec.Integer(unknown.ElementFields[0], element))]);
    }
}

/// <summary>Turns typed blackboard lists into Pendulum values and back.</summary>
internal static class ArcSlotValues
{
    /// <summary>Integer values of the fields whose value differs from the field's default.</summary>
    public static IReadOnlyList<PendulumValue> Changed(IReadOnlyList<PendulumField> fields, IReadOnlyList<ulong> wire)
    {
        List<PendulumValue> values = [];
        for (int field = 0; field < wire.Count; field++)
        {
            if (wire[field] != Default(fields[field]))
            {
                values.Add(new PendulumIntegerValue(field, wire[field]));
            }
        }

        return values;
    }

    /// <summary>Adds a counted list: its count field and its array's non-default elements.</summary>
    public static void AddList(List<PendulumValue> values, int countField, int arrayField, IReadOnlyList<IReadOnlyList<PendulumValue>> elements)
    {
        if (elements.Count == 0)
        {
            return;
        }

        values.Add(new PendulumIntegerValue(countField, (ulong)elements.Count));
        List<PendulumArrayElement> changed = [.. elements.Select((element, index) => new PendulumArrayElement(index, element)).Where(element => element.Values.Count > 0)];
        if (changed.Count > 0)
        {
            values.Add(new PendulumArrayValue(arrayField, changed));
        }
    }

    /// <summary>The bytes of a counted list's elements in a value.</summary>
    public static IEnumerable<byte[]> Elements(byte[] value, IReadOnlyList<PendulumField> fields, int countField, int arrayField)
    {
        PendulumArrayField array = (PendulumArrayField)fields[arrayField];
        int count = (int)Math.Min(PendulumCodec.Integer(fields[countField], value), (ulong)array.Capacity);
        for (int index = 0; index < count; index++)
        {
            int at = array.Offset + (index * array.Stride);
            yield return value[at..(at + array.Stride)];
        }
    }

    private static ulong Default(PendulumField field) => field switch
    {
        PendulumScalarField scalar => scalar.Default,
        PendulumBitfieldField bits => bits.Default,
        PendulumObjectField => 0,
        _ => throw new InvalidOperationException("Not an integer field of a typed ARC list"),
    };
}
