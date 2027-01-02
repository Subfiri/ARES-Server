using Ares.Structs.Game.Pendulum;

namespace Ares.Structs.Game.Enemies;

/// <summary>One landing leg.</summary>
/// <param name="Angle">How far it is swung out, as a share of its range from 0 to 1.</param>
/// <param name="Extension">How far it is drawn out, as a share of its range from 0 to 1.</param>
public sealed record ArcLandingLeg(double Angle, double Extension);

/// <summary>The legs an ARC lands on (the variable of its landing gear): clients ease each leg there.</summary>
/// <param name="Landing">Where it is between floating and standing.</param>
/// <param name="Legs">Its legs, at most <see cref="Capacity"/>.</param>
public sealed record ArcLandingGear(ArcLandingState Landing, IReadOnlyList<ArcLandingLeg> Legs)
{
    /// <summary>Descriptor of the variable.</summary>
    public const int DescriptorId = 43;

    /// <summary>Most legs the variable holds.</summary>
    public const int Capacity = 4;

    private const int CountField = 0;
    private const int LandingField = 1;
    private const int LegsField = 2;
    private const int AngleField = 0;
    private const int ExtensionField = 1;

    private static readonly PendulumRange s_angleRange = new(0, 1, 10);
    private static readonly PendulumRange s_extensionRange = new(0, 1, 8);

    private static IReadOnlyList<PendulumField> Fields => PendulumRegistry.Descriptors[DescriptorId].Fields;

    /// <summary>The variable's values that differ from its defaults.</summary>
    /// <returns>The values.</returns>
    /// <exception cref="ArgumentException">There are more legs than <see cref="Capacity"/>.</exception>
    public IReadOnlyList<PendulumValue> Values()
    {
        ArgumentNullException.ThrowIfNull(Legs);
        if (Legs.Count > Capacity)
        {
            throw new ArgumentException("A landing gear has at most 4 legs");
        }

        IReadOnlyList<PendulumField> leg = ((PendulumArrayField)Fields[LegsField]).ElementFields;
        List<PendulumValue> values = [];
        ArcSlotValues.AddList(values, CountField, LegsField, [.. Legs.Select(each => ArcSlotValues.Changed(leg, [s_angleRange.Quantize(each.Angle), s_extensionRange.Quantize(each.Extension)]))]);
        ArcMotionFields.Add(Fields, values, LandingField, (ulong)Landing);
        return values;
    }

    /// <summary>Reads the legs from the variable's value bytes.</summary>
    /// <param name="value">The value bytes (the descriptor's size).</param>
    /// <returns>The legs.</returns>
    public static ArcLandingGear Read(byte[] value)
    {
        ArgumentNullException.ThrowIfNull(value);
        IReadOnlyList<PendulumField> leg = ((PendulumArrayField)Fields[LegsField]).ElementFields;
        return new ArcLandingGear(
            (ArcLandingState)PendulumCodec.Integer(Fields[LandingField], value),
            [
                .. ArcSlotValues.Elements(value, Fields, CountField, LegsField).Select(element => new ArcLandingLeg(
                    s_angleRange.Value(PendulumCodec.Integer(leg[AngleField], element)), s_extensionRange.Value(PendulumCodec.Integer(leg[ExtensionField], element)))),
            ]);
    }
}
