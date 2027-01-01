using System.Text;
using Ares.GameDataExtract.Animations;
using Ares.GameDataExtract.Packages;
using Ares.Structs.Core.Assets;
using Ares.Structs.Game.Movement;

namespace Ares.GameDataExtract.Tests;

public sealed class AnimationReaderTests
{
    private const int SampleRate = 30;
    private const string BranchTagPrefix = "BranchTag_";

    [Fact]
    public void Forward_keys_come_from_a_y_only_root_translation()
    {
        byte[] export = PerTrackExport(Track(1, 2, [0f, 10f, 20.5f]), length: 2 / 30f, after: Times(2));

        float[] keys = RootTrackReader.ReadForwardKeys(export, out int codecEnd);

        Assert.Equal([0f, 10f, 20.5f], keys);
        RootTrackReader.CheckKeyTimes(export, codecEnd, keys.Length, SampleRate);
    }

    [Fact]
    public void Forward_keys_need_the_length_and_the_key_times()
    {
        byte[] withoutTimes = PerTrackExport(Track(1, 2, [0f, 10f, 20f]), length: 2 / 30f);
        byte[] withoutLength = PerTrackExport(Track(1, 2, [0f, 10f, 20f]), length: 1f, after: Times(2));

        RootTrackReader.ReadForwardKeys(withoutTimes, out int codecEnd);
        Assert.Throws<InvalidDataException>(() => RootTrackReader.CheckKeyTimes(withoutTimes, codecEnd, 3, SampleRate));
        RootTrackReader.ReadForwardKeys(withoutLength, out codecEnd);
        Assert.Throws<InvalidDataException>(() => RootTrackReader.CheckKeyTimes(withoutLength, codecEnd, 3, SampleRate));
    }

    [Fact]
    public void Forward_keys_reject_other_root_tracks_and_codecs()
    {
        Assert.Throws<InvalidDataException>(() => RootTrackReader.ReadForwardKeys(PerTrackExport(Track(1, 0, [0f, 1f, 2f, 3f, 4f, 5f]), 1f), out _));
        Assert.Throws<InvalidDataException>(() => RootTrackReader.ReadForwardKeys(PerTrackExport(Track(1, 2, [0f, 1f]), 1f, rotation: 0), out _));
        Assert.Throws<InvalidDataException>(() => RootTrackReader.ReadForwardKeys(PerTrackExport(Track(1, 2, [0f, 1f]), 1f, codec: "AnimCompress_PerTrackCompression_3"), out _));
        byte[] twice = PerTrackExport(Track(1, 2, [0f, 1f]), 1f);
        Assert.Throws<InvalidDataException>(() => RootTrackReader.ReadForwardKeys([.. twice, .. Codec("AnimCompress_PerTrackCompression_0")], out _));
    }

    [Fact]
    public void A_horizontal_path_interpolates_between_keyed_frames()
    {
        // X and Y components (flags 1 | 2) with a frame table (8): frame 0 at (2, 4), frame 2 at (6, 8).
        byte[] track = [.. Track(1, 1 | 2 | 8, [2f, 4f, 6f, 8f], keys: 2), 0, 2];

        IReadOnlyList<RootPoint> path = RootTrackReader.ReadHorizontalPath(PerTrackExport(track, 2 / 30f, codec: "AnimCompress_PerTrackCompression_7"), SampleRate);

        Assert.Equal([new RootPoint(-2, 4), new RootPoint(-4, 6), new RootPoint(-6, 8)], path);
    }

    [Fact]
    public void A_horizontal_path_drops_the_vertical_component_and_is_empty_without_a_translation()
    {
        // Y and Z components (2 | 4), one key per frame.
        byte[] track = Track(1, 2 | 4, [1f, 100f, -0f, 50f], keys: 2);

        Assert.Equal([new RootPoint(0, 1), new RootPoint(0, 0)], RootTrackReader.ReadHorizontalPath(PerTrackExport(track, 1 / 30f), SampleRate));
        Assert.True(double.IsPositive(RootTrackReader.ReadHorizontalPath(PerTrackExport(track, 1 / 30f), SampleRate)[1].Forward));
        Assert.Empty(RootTrackReader.ReadHorizontalPath(PerTrackExport(track, 1 / 30f, translation: -1), SampleRate));
        Assert.Throws<InvalidDataException>(() => RootTrackReader.ReadHorizontalPath(PerTrackExport(track, 1f), SampleRate));
    }

    [Fact]
    public void The_play_length_is_the_whole_frame_value_that_fits_the_root_path()
    {
        byte[] export = [.. Floats(1f, 0.5f, 2f, 2f, 0.05f), .. new byte[128]];

        Assert.Equal(0.5f, RootTrackReader.PlayLength(export, SampleRate, lastSampleTime: 0.45, sampleStep: 0.05));
        Assert.Equal(2f, RootTrackReader.PlayLength(export, SampleRate, lastSampleTime: null, sampleStep: 0.05));
        Assert.Throws<InvalidDataException>(() => RootTrackReader.PlayLength(export, SampleRate, lastSampleTime: 5, sampleStep: 0.05));
    }

    [Fact]
    public void The_play_length_is_looked_for_as_far_as_the_events_before_it_reach()
    {
        byte[] export = [.. new byte[200], .. Floats(1f, 2.5f, 1f, 2.5f), .. new byte[128]];

        Assert.Throws<InvalidDataException>(() => RootTrackReader.PlayLength(export, SampleRate, lastSampleTime: null, sampleStep: 0.05));
        Assert.Equal(2.5f, RootTrackReader.PlayLength(export, SampleRate, lastSampleTime: null, sampleStep: 0.05, RootTrackReader.LongLengthSearchBytes));
    }

    [Fact]
    public void An_events_time_further_in_does_not_hide_the_play_length()
    {
        const float Length = 103f / SampleRate;
        byte[] export = [.. Floats(Length), .. new byte[196], .. Floats(Length + (1f / SampleRate)), .. new byte[128]];

        Assert.Equal(Length, RootTrackReader.PlayLength(export, SampleRate, lastSampleTime: Length, sampleStep: 1.0 / SampleRate, RootTrackReader.LongLengthSearchBytes));
    }

    [Fact]
    public void A_scale_of_one_is_not_the_play_length_when_another_value_fits()
    {
        const float Length = 29f / SampleRate;

        Assert.Equal(Length, RootTrackReader.PlayLength([.. Floats(1f, Length), .. new byte[128]], SampleRate, lastSampleTime: Length, sampleStep: 1.0 / SampleRate));
        Assert.Equal(1f, RootTrackReader.PlayLength([.. Floats(1f), .. new byte[128]], SampleRate, lastSampleTime: Length, sampleStep: 1.0 / SampleRate));
    }

    [Fact]
    public void The_play_length_ignores_the_rounding_of_a_notify_that_lasts_to_the_end()
    {
        const float Length = 1.6f;
        byte[] export = [.. Floats(MathF.BitDecrement(Length), Length), .. new byte[128]];

        Assert.Equal(Length, RootTrackReader.PlayLength(export, SampleRate, lastSampleTime: 1.6, sampleStep: 0.05));
        Assert.Throws<InvalidDataException>(() => RootTrackReader.PlayLength([.. Floats(Length - (1f / SampleRate)), .. export], SampleRate, lastSampleTime: 1.55, sampleStep: 0.1));
    }

    [Fact]
    public void Tag_windows_give_one_window_per_tag_of_each_tag_object()
    {
        // The second object raises its tag twice.
        byte[] sequence =
        [
            0, 0, 0, 0, .. NotifyEvent(stateClass: 2, start: 0.5f, duration: 0.25f), .. NotifyEvent(stateClass: 3, start: 0.1f, duration: 0.2f),
            .. NotifyEvent(stateClass: 3, start: 1f, duration: 0.5f), 0, 0, 0, 0,
        ];
        CookedPackage package = CookedPackage.Parse(SyntheticArchives.Package("/Game/Anims/Vault",
        [
            ("Vault", PackageObjectIndex.Null, PackageObjectIndex.Null, 0, sequence),
            (AnimationFormats.AnimTagExport, PackageObjectIndex.FromExport(0), PackageObjectIndex.Null, 0, Tags(5, 4)),
            (AnimationFormats.AnimTagExport + "_1", PackageObjectIndex.FromExport(0), PackageObjectIndex.Null, 0, Tags(4)),
        ], extraNames: ["Tag.A", "Tag.B"]));

        Assert.Equal([new TagWindow("Tag.A", 0.1f, 0.1f + 0.2f), new TagWindow("Tag.A", 0.5f, 0.75f), new TagWindow("Tag.B", 0.5f, 0.75f), new TagWindow("Tag.A", 1f, 1.5f)],
            TagWindowReader.Read(package, package.Exports[0]));
        return;

        // The container's names, by their place in the name map: the package, the three exports, then the tags.
        static byte[] Tags(params int[] names) =>
            [.. PropertyBlocks.Header(0), .. BitConverter.GetBytes(names.Length), .. names.SelectMany(name => BitConverter.GetBytes((long)name)), 0, 0, 0, 0];
    }

    [Fact]
    public void Float_curves_are_constant_or_linear_between_their_keys()
    {
        CookedPackage package = Curves(AnimationFormats.LinearCurve);

        FloatCurveReader moving = FloatCurveReader.Read(package, package.Exports[0], "moving")!;
        Assert.Equal((1f, 1f, 2f, 3f, 3f), (moving.At(0), moving.At(0.5f), moving.At(1), moving.At(1.5f), moving.At(9)));
        Assert.Equal(7f, FloatCurveReader.Read(package, package.Exports[0], "Still")!.At(4f));
        Assert.Null(FloatCurveReader.Read(package, package.Exports[0], "Missing"));

        CookedPackage cubic = Curves(3);
        Assert.Throws<InvalidDataException>(() => FloatCurveReader.Read(cubic, cubic.Exports[0], "Moving"));
        return;

        // Two curves, whose names (2 and 3 of the name map) the sequence lists before the codec's path and stream.
        static CookedPackage Curves(byte format)
        {
            byte[] stream =
            [
                AnimationFormats.ConstantCurve, 0, 0, 0, .. Floats(7f), .. BitConverter.GetBytes(24),
                format, AnimationFormats.SingleKeyTimes, 0, 0, .. BitConverter.GetBytes(2), .. BitConverter.GetBytes(24), .. Floats(0.5f, 1.5f, 1f, 3f),
            ];
            byte[] sequence =
            [
                .. BitConverter.GetBytes(2), .. BitConverter.GetBytes(2L), .. BitConverter.GetBytes(3L), .. Codec(AnimationFormats.CurveCodecName),
                .. BitConverter.GetBytes(stream.Length), .. stream,
            ];
            return CookedPackage.Parse(SyntheticArchives.Package("/Game/Anims/Vault", [("Vault", PackageObjectIndex.Null, PackageObjectIndex.Null, 0, sequence)],
                extraNames: ["Still", "Moving"]));
        }
    }

    [Fact]
    public void Branch_windows_come_from_the_notify_events_of_state_raising_tags()
    {
        byte[] sequence = [0, 0, 0, 0, .. NotifyEvent(stateClass: 2, start: 0.5f, duration: 0.25f), .. NotifyEvent(stateClass: 3, start: 0.1f, duration: 0.2f), 0, 0, 0, 0];
        CookedPackage package = Package(sequence, shiftEnds: false);

        BranchWindow window = Assert.Single(BranchWindowReader.Read(package, package.Exports[0], BranchTagPrefix, 1));

        Assert.Equal(new BranchWindow(4, 0.5f, 0.75f), window);
    }

    [Fact]
    public void Branch_windows_need_one_event_per_tag_and_a_matching_end()
    {
        CookedPackage missing = Package([0, 0, 0, 0, .. NotifyEvent(stateClass: 2, start: 0.5f, duration: 0.25f), 0, 0, 0, 0], shiftEnds: false);
        CookedPackage shifted = Package([0, 0, 0, 0, .. NotifyEvent(stateClass: 2, start: 0.5f, duration: 0.25f), .. NotifyEvent(stateClass: 3, start: 0.1f, duration: 0.2f), 0, 0], shiftEnds: true);

        Assert.Throws<InvalidDataException>(() => BranchWindowReader.Read(missing, missing.Exports[0], BranchTagPrefix, 1));
        Assert.Throws<InvalidDataException>(() => BranchWindowReader.Read(shifted, shifted.Exports[0], BranchTagPrefix, 1));
    }

    [Fact]
    public void Curve_keys_are_weighted_cubic_keys()
    {
        byte[] key = [2, 0, 3, .. Floats(1f, 2f, 3f, 4f, 5f, 6f)];
        CookedPackage package = CookedPackage.Parse(SyntheticArchives.Package("/Game/Curve", [("Curve", PackageObjectIndex.Null, PackageObjectIndex.Null, 0, [0x00, 0x03, 0x00, 0x03, .. BitConverter.GetBytes(1), .. key, 0, 0, 0, 0])]));
        CookedPackage linear = CookedPackage.Parse(SyntheticArchives.Package("/Game/Curve", [("Curve", PackageObjectIndex.Null, PackageObjectIndex.Null, 0, [0x00, 0x03, 0x00, 0x03, .. BitConverter.GetBytes(1), 1, .. key[1..], 0, 0, 0, 0])]));

        Assert.Equal(new CurveKey(1f, 2f, 3f, 4f, 5f, 6f), Assert.Single(CurveKeyReader.Read(package, package.Exports[0])));
        Assert.Throws<InvalidDataException>(() => CurveKeyReader.Read(linear, linear.Exports[0]));
    }

    [Fact]
    public void The_keys_of_one_curve_of_an_asset_are_read_when_their_tangents_are_unweighted()
    {
        // Curves 0 and 2 are stored: a linear key, and two cubic ones that rise from 0 to 10 with flat tangents.
        CookedPackage package = Curves(0);
        CookedPackage weighted = Curves(3);

        Assert.Equal([new FloatCurveKey(1, 5, CurveInterpolation.Linear, 0, 0)], CurveKeyReader.ReadUnweighted(package, package.Exports[0], 8, 0));
        Assert.Empty(CurveKeyReader.ReadUnweighted(package, package.Exports[0], 8, 1));
        IReadOnlyList<FloatCurveKey> cubic = CurveKeyReader.ReadUnweighted(package, package.Exports[0], 8, 2);
        Assert.Equal(5, FloatCurve.Evaluate(cubic, 1, 0), 1e-9);
        Assert.Equal(1.5625, FloatCurve.Evaluate(cubic, 0.5, 0), 1e-9);
        Assert.Throws<InvalidDataException>(() => CurveKeyReader.ReadUnweighted(weighted, weighted.Exports[0], 8, 2));

        return;

        // Header fragments: skip in bits 0-6, last fragment in bit 8, count from bit 9.
        static CookedPackage Curves(byte weightMode) => CookedPackage.Parse(SyntheticArchives.Package("/Game/Curves", [("Curves", PackageObjectIndex.Null, PackageObjectIndex.Null, 0,
        [
            0x00, 0x02, 0x01, 0x03,
            0x00, 0x03, .. BitConverter.GetBytes(1), 0, 0, 0, .. Floats(1f, 5f, 0f, 0f, 0f, 0f),
            0x00, 0x03, .. BitConverter.GetBytes(2), 2, 0, weightMode, .. Floats(0f, 0f, 0f, 0f, 0f, 0f), 2, 0, weightMode, .. Floats(2f, 10f, 0f, 0f, 0f, 0f),
        ])]));
    }

    [Fact]
    public void The_value_a_curve_has_without_keys_is_passed_over()
    {
        CookedPackage package = CookedPackage.Parse(SyntheticArchives.Package("/Game/Curves", [("Curves", PackageObjectIndex.Null, PackageObjectIndex.Null, 0,
        [
            0x00, 0x05,
            0x00, 0x05, .. BitConverter.GetBytes(1), 0, 0, 0, .. Floats(2f, 5f, 0f, 0f, 0f, 0f), .. Floats(7f),
            0x00, 0x03, .. BitConverter.GetBytes(1), 0, 0, 0, .. Floats(3f, 6f, 0f, 0f, 0f, 0f), 0, 0, 0, 0,
        ])]));

        Assert.Equal([new FloatCurveKey(2, 5, CurveInterpolation.Linear, 0, 0)], CurveKeyReader.ReadUnweighted(package, package.Exports[0], 8, 0));
        Assert.Equal([new FloatCurveKey(3, 6, CurveInterpolation.Linear, 0, 0)], CurveKeyReader.ReadUnweighted(package, package.Exports[0], 8, 1));
    }

    [Fact]
    public void A_curve_with_weights_is_split_into_one_without_that_runs_the_same()
    {
        // A steep start with a long weight, a flat end without one, then a straight line.
        CurveKey[] keys = [new(0, 0, 0, 0, 4, 5), new(3, 6, 0, 0, 0, 0), new(5, 1, 0, 0, 0, 0)];
        WeightedCurveKey[] weighted = [new(0, 0, 0, 0, 4, 5), new(3, 6, 0, 1, 0, 0)];

        IReadOnlyList<FloatCurveKey> split = WeightedCurveSplitter.Split(keys, [CurveInterpolation.Cubic, CurveInterpolation.Linear, CurveInterpolation.Cubic], [2, 0, 0]);

        Assert.All(Enumerable.Range(0, 61), step => Assert.Equal(WeightedCurve.Evaluate(weighted, step / 20.0), FloatCurve.Evaluate(split, step / 20.0, 0), 2e-3));
        Assert.Equal(3.5, FloatCurve.Evaluate(split, 4, 0), 1e-6);
    }

    [Fact]
    public void Cubic_keys_with_and_without_weights_make_one_weighted_curve()
    {
        // From 0 to 3 in 3 seconds: a tangent of slope 1 without a weight, and a flat one with a weight.
        CookedPackage package = Curve(2, 2);
        CookedPackage linear = Curve(1, 2);

        IReadOnlyList<CurveKey> keys = CurveKeyReader.ReadCubic(package, package.Exports[0]);

        Assert.Equal(MathF.Sqrt(18) / 3, keys[0].LeaveWeight, 1e-6f);
        Assert.Equal((0.5f, 0f), (keys[1].ArriveWeight, keys[1].ArriveTangent));
        Assert.Throws<InvalidDataException>(() => CurveKeyReader.ReadCubic(linear, linear.Exports[0]));
        return;

        static CookedPackage Curve(byte first, byte second) => CookedPackage.Parse(SyntheticArchives.Package("/Game/Curve", [("Curve", PackageObjectIndex.Null, PackageObjectIndex.Null, 0,
        [
            0x00, 0x03, 0x00, 0x03, .. BitConverter.GetBytes(2), first, 0, 0, .. Floats(0f, 0f, 0f, 0f, 1f, 9f), second, 0, 1, .. Floats(3f, 3f, 0f, 0.5f, 0f, 0f), 0, 0, 0, 0,
        ])]));
    }

    [Fact]
    public void The_latest_key_time_spans_every_rich_curve_of_the_asset()
    {
        CookedPackage package = Curves([.. Key(0.5f), .. Key(2f)], new byte[8]);
        CookedPackage unordered = Curves([.. Key(2f), .. Key(0.5f)], new byte[8]);
        CookedPackage unread = Curves([.. Key(0.5f), .. Key(2f)], [0, 0, 0, 1]);

        Assert.Equal(3.5f, CurveKeyReader.LatestKeyTime(package, package.Exports[0], 8));
        Assert.Throws<InvalidDataException>(() => CurveKeyReader.LatestKeyTime(unordered, unordered.Exports[0], 8));
        Assert.Throws<InvalidDataException>(() => CurveKeyReader.LatestKeyTime(unread, unread.Exports[0], 8));

        return;

        static byte[] Key(float time) => [1, 0, 0, .. Floats(time, 0f, 0f, 0f, 0f, 0f)];
        static CookedPackage Curves(byte[] first, byte[] trailer) => CookedPackage.Parse(SyntheticArchives.Package("/Game/Curves", [("Curves", PackageObjectIndex.Null, PackageObjectIndex.Null, 0,
            [0x00, 0x05, 0x00, 0x03, .. BitConverter.GetBytes(2), .. first, 0x00, 0x03, .. BitConverter.GetBytes(1), .. Key(3.5f), .. trailer])]));
    }

    /// <summary>
    /// An export holding one track's compressed bone data: the track-to-bone table, an empty pair table, the stream
    /// size, a word holding the sequence length, the track offsets, the track stream and the codec name, then <paramref name="after"/>.
    /// </summary>
    internal static byte[] PerTrackExport(byte[] track, float length, int translation = 0, int rotation = -1, string codec = "AnimCompress_PerTrackCompression_0", byte[]? after = null)
    {
        byte[] head = [.. BitConverter.GetBytes(1), .. BitConverter.GetBytes(0), .. BitConverter.GetBytes(0)];
        byte[] blob = [.. BitConverter.GetBytes(length), .. BitConverter.GetBytes(translation), .. BitConverter.GetBytes(rotation), .. BitConverter.GetBytes(-1), .. track];
        int sizeAt = head.Length;
        int end = sizeAt + 4 + blob.Length;
        return [.. head, .. BitConverter.GetBytes(end - sizeAt - 8), .. blob, .. Codec(codec), .. after ?? []];
    }

    private static byte[] Codec(string name)
    {
        byte[] text = [.. Encoding.ASCII.GetBytes(name), 0];
        return [.. BitConverter.GetBytes(text.Length), .. text];
    }

    /// <summary>A track stream: its word (format, flags, key count) and the key floats.</summary>
    internal static byte[] Track(int format, int flags, float[] values, int? keys = null)
    {
        uint word = ((uint)format << 28) | ((uint)flags << 24) | (uint)(keys ?? values.Length);
        return [.. BitConverter.GetBytes(word), .. Floats(values)];
    }

    /// <summary>A key time table at 30 Hz: 0 and the next <paramref name="count"/> − 1 frame times.</summary>
    internal static byte[] Times(int count) => Floats([.. Enumerable.Range(0, count).Select(frame => (float)(frame / 30.0))]);

    internal static byte[] Floats(params float[] values) => [.. values.SelectMany(BitConverter.GetBytes)];

    /// <summary>A notify event storing only its state class, duration, end link and start; every other member is zero.</summary>
    internal static byte[] NotifyEvent(int stateClass, float start, float duration)
    {
        const uint Stored = (1u << 5) | (1u << 6) | (1u << 7) | (1u << 24);
        const uint ZeroMask = ((1u << 26) - 1) & ~Stored;
        return
        [
            0x80, 0x35, .. BitConverter.GetBytes(ZeroMask),
            .. BitConverter.GetBytes(stateClass), .. BitConverter.GetBytes(duration),
            .. PropertyBlocks.Header(7), .. BitConverter.GetBytes(start + duration),
            .. BitConverter.GetBytes(start),
        ];
    }

    /// <summary>
    /// A package of a sequence export, a branch tag raising state 4 (reference 2) and one raising none (reference 3);
    /// with <paramref name="shiftEnds"/>, every end link is moved 0.01 s later.
    /// </summary>
    private static CookedPackage Package(byte[] sequence, bool shiftEnds)
    {
        if (shiftEnds)
        {
            for (int at = 0; at + 2 <= sequence.Length; at++)
            {
                if (sequence[at] != 0x80 || sequence[at + 1] != 0x35)
                {
                    continue;
                }

                int link = at + 2 + 4 + 4 + 4 + 2;
                BitConverter.TryWriteBytes(sequence.AsSpan(link), BitConverter.ToSingle(sequence, link) + 0.01f);
            }
        }

        byte[] raising = [.. PropertyBlocks.Header(1), 4, 0, 0, 0, 0];
        byte[] silent = [.. PropertyBlocks.Header(), 0, 0, 0, 0];
        return CookedPackage.Parse(SyntheticArchives.Package("/Game/Anims/Roll",
        [
            ("Roll", PackageObjectIndex.Null, PackageObjectIndex.Null, 0, sequence),
            (BranchTagPrefix + "0", PackageObjectIndex.FromExport(0), PackageObjectIndex.Null, 0, raising),
            (BranchTagPrefix + "1", PackageObjectIndex.FromExport(0), PackageObjectIndex.Null, 0, silent),
        ]));
    }
}
