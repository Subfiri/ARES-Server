using Ares.Structs.Game.Pendulum;

namespace Ares.Structs.Game.Enemies;

/// <summary>How an ARC's animation plays (the game's animation play mode).</summary>
public enum ArcAnimationPlayMode : byte
{
    /// <summary>It has not played since the ARC spawned.</summary>
    Stopped = 0,

    /// <summary>It plays, or has played, to its end.</summary>
    Forward = 1,

    /// <summary>It plays, or has played, back to its start.</summary>
    Backward = 2,
}

/// <summary>One of an ARC's animations.</summary>
/// <param name="PlayMode">How it plays.</param>
/// <param name="RestartCounter">For one that plays from its start each time: 1 once it has played, and one more each time it plays again in the same mode. 0 for any other.</param>
/// <param name="StartTime">When it started, in seconds, for an animation that keeps time with the server; <see cref="NotTimed"/> for any other.</param>
public sealed record ArcAnimation(ArcAnimationPlayMode PlayMode, byte RestartCounter = 0, double StartTime = ArcAnimation.NotTimed)
{
    /// <summary>The <see cref="StartTime"/> of an animation the client plays when it hears of it.</summary>
    public const double NotTimed = -1;
}

/// <summary>
/// An ARC's animations: one entry per animation of its class, in the class's order. The client plays an entry whose mode or
/// counter changes. <see cref="ArcCombatRecord"/> is this variable for a class whose one animation shows that it fights.
/// </summary>
/// <param name="Animations">The animations.</param>
public sealed record ArcAnimations(IReadOnlyList<ArcAnimation> Animations)
{
    /// <summary>Descriptor of the animations variable.</summary>
    public const int DescriptorId = ArcCombatRecord.DescriptorId;

    /// <summary>Most animations the variable holds.</summary>
    public const int Capacity = 13;

    private const int CountField = 0;
    private const int EntriesField = 1;
    private const int StartTimeField = 0;
    private const int PlayModeField = 1;
    private const int RestartCounterField = 2;

    /// <summary>Quantization of a start time, in seconds.</summary>
    public static PendulumRange StartTimeRange { get; } = new(-1000000, 1000000, 24);

    private static IReadOnlyList<PendulumField> Fields => PendulumRegistry.Descriptors[DescriptorId].Fields;

    /// <summary>The animations of a freshly spawned ARC: none has played.</summary>
    /// <param name="count">How many animations its class has.</param>
    /// <returns>The animations.</returns>
    public static ArcAnimations Unplayed(int count) => new([.. Enumerable.Repeat(new ArcAnimation(ArcAnimationPlayMode.Stopped), count)]);

    /// <summary>The variable's values that differ from its defaults.</summary>
    /// <returns>The values.</returns>
    public IReadOnlyList<PendulumValue> Values()
    {
        ArgumentNullException.ThrowIfNull(Animations);
        if (Animations.Count > Capacity)
        {
            throw new ArgumentException("An ARC has at most 13 animations");
        }

        IReadOnlyList<PendulumField> entry = ((PendulumArrayField)Fields[EntriesField]).ElementFields;
        List<PendulumValue> values = [];
        ArcSlotValues.AddList(values, CountField, EntriesField,
        [
            .. Animations.Select(animation => animation.PlayMode <= ArcAnimationPlayMode.Backward
                ? ArcSlotValues.Changed(entry, [StartTimeRange.Quantize(animation.StartTime), (ulong)animation.PlayMode, animation.RestartCounter])
                : throw new ArgumentException("Not an animation play mode")),
        ]);
        return values;
    }

    /// <summary>Reads the animations from the variable's value bytes.</summary>
    /// <param name="value">The value bytes (the descriptor's size).</param>
    /// <returns>The animations; a start time comes back within a step of about 0.1 seconds.</returns>
    public static ArcAnimations Read(byte[] value)
    {
        ArgumentNullException.ThrowIfNull(value);
        IReadOnlyList<PendulumField> entry = ((PendulumArrayField)Fields[EntriesField]).ElementFields;
        ulong notTimed = StartTimeRange.Quantize(ArcAnimation.NotTimed);
        return new ArcAnimations(
        [
            .. ArcSlotValues.Elements(value, Fields, CountField, EntriesField).Select(element =>
            {
                ulong start = PendulumCodec.Integer(entry[StartTimeField], element);
                return new ArcAnimation(
                    (ArcAnimationPlayMode)PendulumCodec.Integer(entry[PlayModeField], element),
                    (byte)PendulumCodec.Integer(entry[RestartCounterField], element),
                    start == notTimed ? ArcAnimation.NotTimed : StartTimeRange.Value(start));
            }),
        ]);
    }
}
