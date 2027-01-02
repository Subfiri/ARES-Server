using Ares.Structs.Game.Pendulum;

namespace Ares.Structs.Game.Enemies;

/// <summary>A part of an ARC that turns about its own axis without end.</summary>
/// <param name="ReferenceTime">The server time at which it was at <see cref="Offset"/>, in seconds.</param>
/// <param name="CyclesPerSecond">How fast it turns; below zero the other way.</param>
/// <param name="Offset">How far it was turned then, from 0 to 1.</param>
public sealed record ArcSpin(double ReferenceTime, double CyclesPerSecond, double Offset)
{
    /// <summary>How far it is turned at a time.</summary>
    /// <param name="now">The server time, in seconds.</param>
    /// <returns>The turn from 0 to 1.</returns>
    public double At(double now)
    {
        double turned = Offset + (CyclesPerSecond * (now - ReferenceTime));
        return turned - Math.Floor(turned);
    }

    /// <summary>The same part at another speed from a time on, without a jump.</summary>
    /// <param name="now">The server time, in seconds.</param>
    /// <param name="cyclesPerSecond">The new speed.</param>
    /// <returns>The spin.</returns>
    public ArcSpin To(double now, double cyclesPerSecond) => new(now, cyclesPerSecond, At(now));
}

/// <summary>The parts of an ARC that turn without end, in the order of its class: clients turn them by themselves from this.</summary>
/// <param name="Spins">The parts, at most <see cref="Capacity"/>.</param>
public sealed record ArcSpins(IReadOnlyList<ArcSpin> Spins)
{
    /// <summary>Descriptor of the variable.</summary>
    public const int DescriptorId = 27;

    /// <summary>Most parts the variable holds.</summary>
    public const int Capacity = 8;

    private const int CountField = 0;
    private const int SpinsField = 1;
    private const int TimeField = 0;
    private const int SpeedField = 1;
    private const int OffsetField = 2;

    private static readonly PendulumRange s_timeRange = new(0, 3600, 18);
    private static readonly PendulumRange s_speedRange = new(-30, 30, 14);
    private static readonly PendulumRange s_offsetRange = new(0, 1, 9);

    private static IReadOnlyList<PendulumField> Fields => PendulumRegistry.Descriptors[DescriptorId].Fields;

    /// <summary>The variable's values that differ from its defaults.</summary>
    /// <returns>The values.</returns>
    /// <exception cref="ArgumentException">There are more parts than <see cref="Capacity"/>.</exception>
    public IReadOnlyList<PendulumValue> Values()
    {
        ArgumentNullException.ThrowIfNull(Spins);
        if (Spins.Count > Capacity)
        {
            throw new ArgumentException("An ARC has at most 8 parts that turn without end");
        }

        IReadOnlyList<PendulumField> spin = ((PendulumArrayField)Fields[SpinsField]).ElementFields;
        List<PendulumValue> values = [];
        ArcSlotValues.AddList(values, CountField, SpinsField,
        [
            .. Spins.Select(each => ArcSlotValues.Changed(spin, [s_timeRange.Quantize(each.ReferenceTime), s_speedRange.Quantize(each.CyclesPerSecond), s_offsetRange.Quantize(each.Offset)])),
        ]);
        return values;
    }

    /// <summary>Reads the parts from the variable's value bytes.</summary>
    /// <param name="value">The value bytes (the descriptor's size).</param>
    /// <returns>The parts.</returns>
    public static ArcSpins Read(byte[] value)
    {
        ArgumentNullException.ThrowIfNull(value);
        IReadOnlyList<PendulumField> spin = ((PendulumArrayField)Fields[SpinsField]).ElementFields;
        return new ArcSpins(
        [
            .. ArcSlotValues.Elements(value, Fields, CountField, SpinsField).Select(element => new ArcSpin(
                s_timeRange.Value(PendulumCodec.Integer(spin[TimeField], element)),
                s_speedRange.Value(PendulumCodec.Integer(spin[SpeedField], element)),
                s_offsetRange.Value(PendulumCodec.Integer(spin[OffsetField], element)))),
        ]);
    }
}
