using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Pendulum;

namespace Ares.Structs.Game.Enemies;

/// <summary>Where one foot of a giant walking ARC is and where it steps. The client works out the leg between the foot and the body.</summary>
/// <param name="Rotation">
/// How the foot is turned in the world: flat on the ground of its last foothold, pointing away from its hip (see <see cref="ArcFeet.RotationField"/>).
/// </param>
/// <param name="Location">Where its ankle is, in world centimetres.</param>
/// <param name="Bend">
/// Where its knee points, in centimetres in the body's own space: <see cref="ArcFeet.BendDistance"/> from the middle between
/// hip and ankle, at a right angle to the line between them.
/// </param>
/// <param name="Foothold">Where it stands or comes down next, on the ground, in world centimetres.</param>
/// <param name="Standing">Whether it stands; otherwise it is on its way to its foothold.</param>
/// <param name="Surface">What the ground at its last foothold is made of.</param>
public sealed record ArcFoot(PendulumQuaternion Rotation, Vector3D Location, Vector3D Bend, Vector3D Foothold, bool Standing, PhysicalSurfaceType Surface = PhysicalSurfaceType.Default)
{
    /// <summary><see cref="ForcedStart"/> of a foot that is not on a forced step.</summary>
    public const double NoTime = -1;

    /// <summary>Whether its leg is destroyed.</summary>
    public bool Destroyed { get; init; }

    /// <summary>When the step it is on began, in seconds of the server's world time, if that is one out of its turn; <see cref="NoTime"/> for any other.</summary>
    public double ForcedStart { get; init; } = NoTime;

    /// <summary>How long its last step out of its turn took, in units of <see cref="ForcedUnit"/>; 0 before the first one.</summary>
    public int ForcedLength { get; init; }

    /// <summary>Which end of its leg it is: the foot (0), or the next one up that is left.</summary>
    public int Sole { get; init; }

    /// <summary>The unit of <see cref="ForcedLength"/>, in seconds.</summary>
    public const double ForcedUnit = 34.1 / 1023;

    // The value for the foot itself; the ones below are for none.
    private const ulong FirstSole = 128;

    // Bits of the flags field.
    private const ulong StandingFlag = 1;
    private const ulong DestroyedFlag = 2;

    // Fields of an entry, in wire order.
    private const int Rotated = 0;
    private const int LocationX = 1;
    private const int BendX = 4;
    private const int ForcedStartField = 7;
    private const int FootholdX = 8;
    private const int ForcedLengthField = 11;
    private const int SoleField = 12;
    private const int FlagsField = 13;
    private const int SurfaceField = 14;

    private static readonly PendulumRange s_timeRange = new(-1_000_000, 1_000_000, 24);

    /// <summary>The foot as array element values: the fields that differ from their defaults.</summary>
    /// <returns>The element's values.</returns>
    /// <exception cref="ArgumentException">A value doesn't fit its field.</exception>
    internal IReadOnlyList<PendulumValue> Values()
    {
        IReadOnlyList<PendulumField> fields = ArcFeet.ElementFields;
        if (ForcedLength < 0 || (ulong)ForcedLength >= ((PendulumScalarField)fields[ForcedLengthField]).Maximum
            || Sole < 0 || FirstSole + (ulong)Sole >= ((PendulumScalarField)fields[SoleField]).Maximum
            || (ulong)Surface >= ((PendulumScalarField)fields[SurfaceField]).Maximum)
        {
            throw new ArgumentException($"A foot on {Surface} with a step of {ForcedLength} and sole {Sole} can't be sent");
        }

        List<PendulumValue> values = [];
        if (Rotation != ArcFeet.RotationField.Default)
        {
            values.Add(new PendulumQuaternionValue(Rotated, Rotation));
        }

        AddPoint(LocationX, Location);
        AddPoint(BendX, Bend);
        ArcMotionFields.Add(fields, values, ForcedStartField, s_timeRange.Quantize(ForcedStart));
        AddPoint(FootholdX, Foothold);
        ArcMotionFields.Add(fields, values, ForcedLengthField, (ulong)ForcedLength);
        ArcMotionFields.Add(fields, values, SoleField, FirstSole + (ulong)Sole);
        ulong flags = (Standing ? StandingFlag : 0) | (Destroyed ? DestroyedFlag : 0);
        if (flags != 0)
        {
            values.Add(new PendulumIntegerValue(FlagsField, flags));
        }

        ArcMotionFields.Add(fields, values, SurfaceField, (ulong)Surface);
        return values;

        void AddPoint(int xField, Vector3D point)
        {
            ArcMotionFields.Add(fields, values, xField, ArcFeet.PointRange.Quantize(point.X));
            ArcMotionFields.Add(fields, values, xField + 1, ArcFeet.PointRange.Quantize(point.Y));
            ArcMotionFields.Add(fields, values, xField + 2, ArcFeet.PointRange.Quantize(point.Z));
        }
    }

    /// <summary>Reads a foot from an array element's bytes.</summary>
    /// <param name="element">The element bytes (the array's stride).</param>
    /// <returns>The foot.</returns>
    internal static ArcFoot FromElement(byte[] element)
    {
        IReadOnlyList<PendulumField> fields = ArcFeet.ElementFields;
        return new ArcFoot(PendulumCodec.Quaternion(ArcFeet.RotationField, element), Point(LocationX), Point(BendX), Point(FootholdX),
            (Get(FlagsField) & StandingFlag) != 0, (PhysicalSurfaceType)Get(SurfaceField))
        {
            Destroyed = (Get(FlagsField) & DestroyedFlag) != 0,
            ForcedStart = s_timeRange.Value(Get(ForcedStartField)),
            ForcedLength = (int)Get(ForcedLengthField),
            Sole = (int)Get(SoleField) - (int)FirstSole,
        };

        Vector3D Point(int xField) => new(ArcFeet.PointRange.Value(Get(xField)), ArcFeet.PointRange.Value(Get(xField + 1)), ArcFeet.PointRange.Value(Get(xField + 2)));

        ulong Get(int field) => PendulumCodec.Integer(fields[field], element);
    }
}

/// <summary>
/// The feet of a giant walking ARC, such as the Queen: the variable that tells clients how it walks, in place of the
/// <see cref="ArcPartPoses"/> of the smaller ones.
/// </summary>
/// <param name="Feet">The feet, always in the same order.</param>
public sealed record ArcFeet(IReadOnlyList<ArcFoot> Feet)
{
    /// <summary>Descriptor of the variable.</summary>
    public const int DescriptorId = 111;

    /// <summary>Most feet it holds.</summary>
    public const int Capacity = 6;

    /// <summary>How far <see cref="ArcFoot.Bend"/> is from the middle between hip and ankle, in centimetres.</summary>
    public const double BendDistance = 1000;

    private const int CountField = 0;
    private const int FeetField = 1;

    /// <summary>The field each foot's rotation is stored in.</summary>
    public static PendulumQuaternionField RotationField => (PendulumQuaternionField)ElementFields[0];

    /// <summary>Quantization of each axis of a foot's points.</summary>
    internal static PendulumRange PointRange { get; } = new(-ArcTransform.PositionRange, ArcTransform.PositionRange, 21);

    /// <summary>The fields of one foot, in wire order.</summary>
    internal static IReadOnlyList<PendulumField> ElementFields => ((PendulumArrayField)PendulumRegistry.Descriptors[DescriptorId].Fields[FeetField]).ElementFields;

    /// <summary>The feet as the variable's field values: the fields that differ from their defaults.</summary>
    /// <returns>The values.</returns>
    /// <exception cref="ArgumentException">There are more than <see cref="Capacity"/> feet.</exception>
    public IReadOnlyList<PendulumValue> Values()
    {
        ArgumentNullException.ThrowIfNull(Feet);
        if (Feet.Count > Capacity)
        {
            throw new ArgumentException($"At most {Capacity} feet can be sent, not {Feet.Count}");
        }

        List<PendulumValue> values = [];
        ArcSlotValues.AddList(values, CountField, FeetField, [.. Feet.Select(foot => foot.Values())]);
        return values;
    }

    /// <summary>Reads the feet from the variable's value bytes.</summary>
    /// <param name="value">The value bytes (the descriptor's size).</param>
    /// <returns>The feet.</returns>
    public static ArcFeet FromValue(byte[] value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new ArcFeet([.. ArcSlotValues.Elements(value, PendulumRegistry.Descriptors[DescriptorId].Fields, CountField, FeetField).Select(ArcFoot.FromElement)]);
    }
}
