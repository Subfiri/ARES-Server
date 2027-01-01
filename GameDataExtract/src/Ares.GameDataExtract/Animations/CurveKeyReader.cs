using Ares.GameDataExtract.Packages;
using Ares.Structs.Core.Assets;

namespace Ares.GameDataExtract.Animations;

/// <summary>A weighted cubic key of a rich curve.</summary>
internal readonly record struct CurveKey(float Time, float Value, float ArriveTangent, float ArriveWeight, float LeaveTangent, float LeaveWeight);

/// <summary>
/// Reads the keys of a float curve asset whose only stored member is its rich curve, whose only stored member is its
/// keys: two one-member headers, an int32 key count, the keys (<see cref="AnimationFormats.RichCurveKeySize"/> bytes
/// each), then the four-byte zero trailer.
/// </summary>
internal static class CurveKeyReader
{
    private const int Trailer = 4;
    private const int MaxKeys = 1000;

    // Highest ERichCurveInterpMode, ERichCurveTangentMode and ERichCurveTangentWeightMode values.
    private const byte MaxInterpolation = 3;
    private const byte MaxTangentMode = 4;
    private const byte MaxTangentWeightMode = 3;

    // Members of a rich curve: its keys, then those of its base, the value it has without any keys and the ERichCurveExtrapolation
    // before and after them.
    private const int KeysMember = 0;
    private const int DefaultValueMember = 1;
    private const int PreInfinityMember = 2;
    private const int PostInfinityMember = 3;
    private const byte MaxExtrapolation = 5;

    private const int KeysOffset = 8;
    private const int FloatsOffset = 3;
    private static readonly byte[] s_headers = [0x00, 0x03, 0x00, 0x03];

    /// <summary>The keys of <paramref name="export"/> in stored order.</summary>
    /// <exception cref="InvalidDataException">The export is not laid out as described, or a key is not weighted cubic.</exception>
    public static IReadOnlyList<CurveKey> Read(CookedPackage package, ZenExport export)
    {
        ReadOnlySpan<byte> raw = Layout(package, export, out int count);
        CurveKey[] keys = new CurveKey[count];
        for (int key = 0; key < count; key++)
        {
            int at = KeysOffset + (key * AnimationFormats.RichCurveKeySize);
            if (raw[at] != AnimationFormats.CubicInterpolation || raw[at + 2] != AnimationFormats.WeightedBothTangents)
            {
                throw new InvalidDataException($"{package.Name}: key {key} is not a weighted cubic key");
            }

            keys[key] = Key(raw, at);
        }

        return keys;
    }

    /// <summary>
    /// The keys of <paramref name="export"/>, laid out as for <see cref="Read"/>, in stored order, which must be increasing
    /// time. Every key must be cubic; a tangent it does not weight gets the weight that means the same, a third of the
    /// tangent's length across the segment.
    /// </summary>
    /// <exception cref="InvalidDataException">The export is not laid out as described, or a key breaks the rules.</exception>
    public static IReadOnlyList<CurveKey> ReadCubic(CookedPackage package, ZenExport export)
    {
        ReadOnlySpan<byte> raw = Layout(package, export, out int count);
        CurveKey[] keys = new CurveKey[count];
        for (int key = 0; key < count; key++)
        {
            int at = KeysOffset + (key * AnimationFormats.RichCurveKeySize);
            keys[key] = Key(raw, at);
            if (raw[at] != AnimationFormats.CubicInterpolation || raw[at + 2] > MaxTangentWeightMode || (key > 0 && keys[key].Time <= keys[key - 1].Time))
            {
                throw new InvalidDataException($"{package.Name}: key {key} is not cubic, has an unknown weight mode or is not after the key before it");
            }
        }

        for (int key = 0; key < count; key++)
        {
            int weights = raw[KeysOffset + (key * AnimationFormats.RichCurveKeySize) + 2];
            if (key > 0 && (weights & AnimationFormats.WeightedArriveTangent) == 0)
            {
                keys[key] = keys[key] with { ArriveWeight = ThirdOfTangent(keys[key].Time - keys[key - 1].Time, keys[key].ArriveTangent) };
            }

            if (key < count - 1 && (weights & AnimationFormats.WeightedLeaveTangent) == 0)
            {
                keys[key] = keys[key] with { LeaveWeight = ThirdOfTangent(keys[key + 1].Time - keys[key].Time, keys[key].LeaveTangent) };
            }
        }

        return keys;
    }

    private static float ThirdOfTangent(float span, float tangent) => MathF.Sqrt((span * span) + (span * tangent * span * tangent)) / 3;

    /// <summary>
    /// The keys of <paramref name="export"/>, laid out as for <see cref="Read"/>, with any interpolation, in stored order,
    /// which must be increasing time. A cubic key must not weight its tangents.
    /// </summary>
    /// <exception cref="InvalidDataException">The export is not laid out as described, or a key breaks the rules.</exception>
    public static IReadOnlyList<FloatCurveKey> ReadUnweighted(CookedPackage package, ZenExport export)
    {
        ReadOnlySpan<byte> raw = Layout(package, export, out int count);
        FloatCurveKey[] keys = new FloatCurveKey[count];
        for (int key = 0; key < count; key++)
        {
            int at = KeysOffset + (key * AnimationFormats.RichCurveKeySize);
            byte interpolation = raw[at];
            if (interpolation > MaxInterpolation || raw[at + 1] > MaxTangentMode || raw[at + 2] > MaxTangentWeightMode
                || (interpolation == AnimationFormats.CubicInterpolation && raw[at + 2] != 0))
            {
                throw new InvalidDataException($"{package.Name}: key {key} has unknown modes or weighted cubic tangents");
            }

            CurveKey read = Key(raw, at);
            if (key > 0 && read.Time <= keys[key - 1].Time)
            {
                throw new InvalidDataException($"{package.Name}: the curve keys are not in increasing time");
            }

            keys[key] = new FloatCurveKey(read.Time, read.Value, (CurveInterpolation)interpolation, read.ArriveTangent, read.LeaveTangent);
        }

        return keys;
    }

    /// <summary>
    /// The latest key time of a curve asset whose stored members are all rich curves that store only their keys (an int32
    /// key count and the keys, any interpolation) and how they go on outside them, followed by at most
    /// <paramref name="trailer"/> zero bytes, or 0 when all its keys are before that. The keys of every curve must be in time order.
    /// </summary>
    /// <exception cref="InvalidDataException">The export is not laid out as described.</exception>
    public static float LatestKeyTime(CookedPackage package, ZenExport export, int trailer)
    {
        float latest = 0;
        foreach ((_, int at, int count) in Curves(package, export, trailer))
        {
            latest = Math.Max(latest, Key(package.Data, at + ((count - 1) * AnimationFormats.RichCurveKeySize)).Time);
        }

        return latest;
    }

    /// <summary>
    /// The keys of curve <paramref name="curve"/> (its member index) of a curve asset laid out as for
    /// <see cref="LatestKeyTime"/>, or none when the asset does not store it. A cubic key must not weight its tangents.
    /// </summary>
    /// <exception cref="InvalidDataException">The export is not laid out as described, or a key weights its tangents.</exception>
    public static IReadOnlyList<FloatCurveKey> ReadUnweighted(CookedPackage package, ZenExport export, int trailer, int curve)
    {
        List<FloatCurveKey> keys = [];
        foreach ((_, int first, int count) in Curves(package, export, trailer).Where(stored => stored.Curve == curve))
        {
            for (int key = 0; key < count; key++)
            {
                int at = first + (key * AnimationFormats.RichCurveKeySize);
                if (package.Data[at] == AnimationFormats.CubicInterpolation && package.Data[at + 2] != 0)
                {
                    throw new InvalidDataException($"{package.Name}: key {key} of curve {curve} has weighted cubic tangents");
                }

                CurveKey read = Key(package.Data, at);
                keys.Add(new FloatCurveKey(read.Time, read.Value, (CurveInterpolation)package.Data[at], read.ArriveTangent, read.LeaveTangent));
            }
        }

        return keys;
    }

    /// <summary>
    /// The keys of curve <paramref name="curve"/> of a curve asset laid out as for <see cref="LatestKeyTime"/>, or none when
    /// the asset does not store it. Segments with weighted tangents are split (<see cref="WeightedCurveSplitter"/>).
    /// </summary>
    /// <exception cref="InvalidDataException">The export is not laid out as described.</exception>
    public static IReadOnlyList<FloatCurveKey> ReadSplit(CookedPackage package, ZenExport export, int trailer, int curve)
    {
        foreach ((_, int first, int count) in Curves(package, export, trailer).Where(stored => stored.Curve == curve))
        {
            int[] places = [.. Enumerable.Range(0, count).Select(key => first + (key * AnimationFormats.RichCurveKeySize))];
            return WeightedCurveSplitter.Split(
                [.. places.Select(at => Key(package.Data, at))],
                [.. places.Select(at => (CurveInterpolation)package.Data[at])],
                [.. places.Select(at => package.Data[at + 2])]);
        }

        return [];
    }

    /// <summary>The curves of a curve asset that store keys: their member index, where their first key is and how many they have.</summary>
    private static List<(int Curve, int At, int Count)> Curves(CookedPackage package, ZenExport export, int trailer)
    {
        int start = CookedPackage.StartOf(export);
        int end = start + (int)export.SerialSize;
        ReadOnlySpan<byte> data = package.Data.AsSpan(0, end);
        UnversionedHeader curves = UnversionedHeader.Read(data, start);
        if (curves.Members.Count == 0 || curves.NonZeroCount != curves.Members.Count)
        {
            throw new InvalidDataException($"{package.Name}: the curve asset stores no curve or a zero member");
        }

        List<(int, int, int)> found = [];
        int at = curves.ValuesOffset;
        foreach (UnversionedMember stored in curves.Members)
        {
            UnversionedHeader curve = UnversionedHeader.Read(data, at);
            at = curve.ValuesOffset;
            foreach (UnversionedMember member in curve.Members.Where(member => member.IsNonZero))
            {
                switch (member.Index)
                {
                    case KeysMember:
                        int count = Keys(package, data, ref at);
                        found.Add((stored.Index, at - (count * AnimationFormats.RichCurveKeySize), count));
                        break;
                    case DefaultValueMember when at + sizeof(float) <= end:
                        at += sizeof(float);
                        break;
                    case PreInfinityMember or PostInfinityMember when at < end && data[at] <= MaxExtrapolation:
                        at += sizeof(byte);
                        break;
                    default:
                        throw new InvalidDataException($"{package.Name}: a curve stores member {member.Index}, not only its keys and its extrapolation");
                }
            }
        }

        if (end - at > trailer || data[at..end].ContainsAnyExcept((byte)0))
        {
            throw new InvalidDataException($"{package.Name}: {end - at} unread bytes follow the curves");
        }

        return found;
    }

    /// <summary>The number of a curve's keys, stored at <paramref name="at"/> in <paramref name="data"/>, which moves behind them; they are in time order.</summary>
    private static int Keys(CookedPackage package, ReadOnlySpan<byte> data, ref int at)
    {
        int count = ExportBytes.Int32(data, at);
        if (count is < 1 or > MaxKeys)
        {
            throw new InvalidDataException($"{package.Name}: unexpected key count {count}");
        }

        at += sizeof(int);
        float previous = float.NegativeInfinity;
        for (int key = 0; key < count; key++, at += AnimationFormats.RichCurveKeySize)
        {
            if (at + AnimationFormats.RichCurveKeySize > data.Length || data[at] > MaxInterpolation || data[at + 1] > MaxTangentMode || data[at + 2] > MaxTangentWeightMode)
            {
                throw new InvalidDataException($"{package.Name}: key {key} runs past the export or has unknown modes");
            }

            float time = Key(data, at).Time;
            if (time < previous)
            {
                throw new InvalidDataException($"{package.Name}: curve keys out of order, {time} s after {previous} s");
            }

            previous = time;
        }

        return count;
    }

    private static ReadOnlySpan<byte> Layout(CookedPackage package, ZenExport export, out int count)
    {
        ReadOnlySpan<byte> raw = package.Data.AsSpan(CookedPackage.StartOf(export), (int)export.SerialSize);
        count = raw.Length >= KeysOffset ? ExportBytes.Int32(raw, 4) : -1;
        if (count < 1 || count > MaxKeys || raw.Length != KeysOffset + (count * AnimationFormats.RichCurveKeySize) + Trailer || !raw[..s_headers.Length].SequenceEqual(s_headers)
            || raw[^Trailer..].ContainsAnyExcept((byte)0))
        {
            throw new InvalidDataException($"{package.Name}: unsupported curve serialization");
        }

        return raw;
    }

    private static CurveKey Key(ReadOnlySpan<byte> raw, int at)
    {
        int floats = at + FloatsOffset;
        return new CurveKey(ExportBytes.Single(raw, floats), ExportBytes.Single(raw, floats + 4), ExportBytes.Single(raw, floats + 8),
            ExportBytes.Single(raw, floats + 12), ExportBytes.Single(raw, floats + 16), ExportBytes.Single(raw, floats + 20));
    }
}
