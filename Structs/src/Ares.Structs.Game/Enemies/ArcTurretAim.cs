using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Pendulum;

namespace Ares.Structs.Game.Enemies;

/// <summary>
/// One gun part's aim in an ARC's turret aim (<see cref="ArcTurretAim"/>). While <see cref="ArcTurretAim.Tracking"/> the
/// client turns the gun after the target itself; while <see cref="ArcTurretAim.Locked"/> it holds it on
/// <see cref="AimPoint"/>. The aim point keeps its last value while tracking.
/// </summary>
/// <param name="PartId">The gun part.</param>
/// <param name="Mode"><see cref="ArcTurretAim.Tracking"/> or <see cref="ArcTurretAim.Locked"/>.</param>
/// <param name="AimPoint">The locked aim point, in centimetres.</param>
/// <param name="UnknownOffsets">Three quantized values around <see cref="ArcTurretAim.NeutralOffset"/> that drift while the ARC aims.</param>
/// <param name="UnknownStamp">
/// When this aim was set, in steps of the raid's world time (<see cref="ArcPartFacing.StampsPerSecond"/>); 0 by default. It is
/// never ahead of the time clients are told.
/// </param>
/// <param name="Target">The target's <see cref="ArcAiState.TargetComponentName"/> component; 0 for none.</param>
/// <param name="UnknownKind">A value each ARC class has its own of (<see cref="ArcClass.TurretAimKind"/>).</param>
public sealed record ArcGunAim(int PartId, int Mode, Vector3D AimPoint, (int X, int Y, int Z) UnknownOffsets, int UnknownStamp, ulong Target, int UnknownKind = 1)
{
    private const int AimPointXField = 0;
    private const int UnknownOffsetXField = 12;
    private const int UnknownStampField = 17;
    private const int PartIdField = 19;
    private const int ModeField = 21;
    private const int UnknownKindField = 22;
    private const int TargetField = 23;

    internal static IReadOnlyList<PendulumField> Fields =>
        ((PendulumArrayField)PendulumRegistry.Descriptors[ArcTurretAim.DescriptorId].Fields[ArcTurretAim.EntriesField]).ElementFields;

    /// <summary>The entry's values that differ from their defaults.</summary>
    /// <returns>The values.</returns>
    public IReadOnlyList<PendulumValue> Values()
    {
        IReadOnlyList<PendulumField> fields = Fields;
        PendulumScalarField stamp = (PendulumScalarField)fields[UnknownStampField];
        long stampValue = stamp.Default + UnknownStamp;
        int[] offsets = [UnknownOffsets.X, UnknownOffsets.Y, UnknownOffsets.Z];
        PendulumScalarField offset = (PendulumScalarField)fields[UnknownOffsetXField];
        if (PartId is < 0 or >= byte.MaxValue || Mode is not (ArcTurretAim.Tracking or ArcTurretAim.Locked) || Target > uint.MaxValue
            || UnknownKind is < 0 or > byte.MaxValue || stampValue < 0 || stampValue >= stamp.Maximum || offsets.Any(value => value < 0 || value >= offset.Maximum))
        {
            throw new ArgumentException("Turret aim value outside its field");
        }

        List<PendulumValue> values = [];
        Add(values, fields, AimPointXField, ArcTurretAim.AimPointRange.Quantize(AimPoint.X));
        Add(values, fields, AimPointXField + 1, ArcTurretAim.AimPointRange.Quantize(AimPoint.Y));
        Add(values, fields, AimPointXField + 2, ArcTurretAim.AimPointRange.Quantize(AimPoint.Z));
        for (int index = 0; index < offsets.Length; index++)
        {
            Add(values, fields, UnknownOffsetXField + index, (ulong)offsets[index]);
        }

        Add(values, fields, UnknownStampField, (ulong)stampValue);
        Add(values, fields, PartIdField, (ulong)PartId);
        Add(values, fields, ModeField, (ulong)Mode);
        Add(values, fields, UnknownKindField, (ulong)UnknownKind);
        Add(values, fields, TargetField, Target);
        return values;
    }

    /// <summary>Reads an entry from its element bytes.</summary>
    /// <param name="element">The element bytes (the array's stride).</param>
    /// <returns>The entry.</returns>
    public static ArcGunAim FromElement(byte[] element)
    {
        ArgumentNullException.ThrowIfNull(element);
        IReadOnlyList<PendulumField> fields = Fields;
        PendulumScalarField stamp = (PendulumScalarField)fields[UnknownStampField];
        return new ArcGunAim(
            (int)Get(PartIdField),
            (int)Get(ModeField),
            new Vector3D(ArcTurretAim.AimPointRange.Value(Get(AimPointXField)), ArcTurretAim.AimPointRange.Value(Get(AimPointXField + 1)),
                ArcTurretAim.AimPointRange.Value(Get(AimPointXField + 2))),
            ((int)Get(UnknownOffsetXField), (int)Get(UnknownOffsetXField + 1), (int)Get(UnknownOffsetXField + 2)),
            (int)((long)Get(UnknownStampField) - stamp.Default),
            Get(TargetField),
            (int)Get(UnknownKindField));

        ulong Get(int field) => PendulumCodec.Integer(fields[field], element);
    }

    private static void Add(List<PendulumValue> values, IReadOnlyList<PendulumField> fields, int field, ulong value)
    {
        ulong fieldDefault = fields[field] is PendulumScalarField scalar ? scalar.Default : 0;
        if (value != fieldDefault)
        {
            values.Add(new PendulumIntegerValue(field, value));
        }
    }
}

/// <summary>
/// An ARC's turret aim, the variable in its blackboard's <see cref="ArcBlackboard.TurretAimSlot"/>: one entry per gun
/// part while a weapon capability runs (the Wasp's two rifle parts), none otherwise. The client turns the guns as it says.
/// </summary>
/// <param name="Guns">The gun parts' aims.</param>
public sealed record ArcTurretAim(IReadOnlyList<ArcGunAim> Guns)
{
    /// <summary>Descriptor of the turret aim variable.</summary>
    public const int DescriptorId = 24;

    /// <summary>Most gun entries the variable holds.</summary>
    public const int Capacity = 10;

    /// <summary>Mode of a gun following its target while the weapon winds up.</summary>
    public const int Tracking = 4;

    /// <summary>Mode of a gun held on its aim point while the weapon fires.</summary>
    public const int Locked = 2;

    /// <summary>Neutral value of an entry's <see cref="ArcGunAim.UnknownOffsets"/> (their default).</summary>
    public const int NeutralOffset = 512;

    internal const int CountField = 0;
    internal const int EntriesField = 2;

    /// <summary>No gun aims (its value when spawned).</summary>
    public static ArcTurretAim None { get; } = new([]);

    /// <summary>World units mapped onto an aim point component's 24 bits.</summary>
    public static PendulumRange AimPointRange { get; } = new(-1000000, 1000000, 24);

    /// <summary>The variable's values that differ from its defaults.</summary>
    /// <returns>The values.</returns>
    public IReadOnlyList<PendulumValue> Values()
    {
        ArgumentNullException.ThrowIfNull(Guns);
        if (Guns.Count > Capacity)
        {
            throw new ArgumentException("A turret aim holds at most 10 guns");
        }

        List<PendulumValue> values = [];
        ArcSlotValues.AddList(values, CountField, EntriesField, [.. Guns.Select(gun => gun.Values())]);
        return values;
    }

    /// <summary>Reads a turret aim from the variable's value bytes.</summary>
    /// <param name="value">The value bytes (the descriptor's size).</param>
    /// <returns>The turret aim.</returns>
    public static ArcTurretAim Read(byte[] value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new ArcTurretAim([.. ArcSlotValues.Elements(value, PendulumRegistry.Descriptors[DescriptorId].Fields, CountField, EntriesField)
            .Select(ArcGunAim.FromElement)]);
    }
}
