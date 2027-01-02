using Ares.Structs.Game.Pendulum;

namespace Ares.Structs.Game.Enemies;

/// <summary>How hot the hull of an ARC is that burns who stands on it; clients show it glow.</summary>
public enum ArcHullState : byte
{
    /// <summary>It is cold.</summary>
    Inactive = 0,

    /// <summary>It heats up.</summary>
    BuildingUp = 1,

    /// <summary>It burns who stands on it.</summary>
    Active = 2,

    /// <summary>It cools down.</summary>
    CoolingDown = 3,
}

/// <summary>The heat of an ARC's hull as a variable of its blackboard.</summary>
public static class ArcHullHeat
{
    /// <summary>Descriptor of the variable.</summary>
    public const int DescriptorId = 36;

    private const int StateField = 0;

    private static IReadOnlyList<PendulumField> Fields => PendulumRegistry.Descriptors[DescriptorId].Fields;

    /// <summary>The variable's values that differ from its defaults.</summary>
    /// <param name="state">How hot the hull is.</param>
    /// <returns>The values.</returns>
    public static IReadOnlyList<PendulumValue> Values(ArcHullState state) => ArcSlotValues.Changed(Fields, [(ulong)state]);

    /// <summary>Reads the heat from the variable's value bytes.</summary>
    /// <param name="value">The value bytes (the descriptor's size).</param>
    /// <returns>How hot the hull is.</returns>
    public static ArcHullState Read(byte[] value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return (ArcHullState)PendulumCodec.Integer(Fields[StateField], value);
    }
}
