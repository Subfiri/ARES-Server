using Ares.GameDataExtract.Animations;
using Ares.GameDataExtract.Enemies;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.GameDataExtract.Tests;

/// <summary>The readers behind the ARC damage tables: style tag configs, reference skeletons and falloff curves.</summary>
public sealed class ArcDamageReaderTests
{
    // Names after the package path and the export name.
    private const int Frame = 2;
    private const int Normal = 3;
    private const int FrameTag = 4;
    private const int Child = 5;

    [Fact]
    public void A_tag_config_gives_each_bone_its_tags_and_resistance_group()
    {
        // Members 4 and 5: one header fragment (skip 4, last, 2 values).
        byte[] payload = [0x04, 0x05, .. Map([.. Name(Frame), .. Name(Normal)]), .. Map([.. Name(Frame), .. Int(1), .. Name(FrameTag)]), 0, 0, 0, 0];
        CookedPackage package = Package(payload);

        StyleTagConfig config = StyleTagConfigReader.Read(package, package.Exports[0]);

        Assert.Equal("EPartResistanceGroup::Normal", Assert.Single(config.ResistanceGroups, pair => pair.Key == "Frame_01").Value);
        Assert.Equal(["Part.Decorator.ID.Frame"], Assert.Single(config.PartTags, pair => pair.Key == "Frame_01").Value);

        // Member 1 holds the tags of joints, member 2 others, which member 5 already includes.
        byte[] tags = Map([.. Name(Frame), .. Int(1), .. Name(FrameTag)]);
        CookedPackage authored = Package([0x01, 0x04, 0x02, 0x03, .. Map([.. Name(Child), .. Int(1), .. Name(FrameTag)]), .. tags, .. tags, 0, 0, 0, 0]);
        StyleTagConfig both = StyleTagConfigReader.Read(authored, authored.Exports[0]);
        Assert.Equal(["Part.Decorator.ID.Frame"], Assert.Single(both.PartTags).Value);
        Assert.Equal("Child_01", Assert.Single(both.JointTags).Key);
        Assert.Equal(["Part.Decorator.ID.Frame"], both.JointTags[0].Value);

        // Member 6 is not read.
        CookedPackage unknown = Package([0x06, 0x03, .. Map([.. Name(Frame), .. Int(0)]), 0, 0, 0, 0]);
        Assert.Throws<InvalidDataException>(() => StyleTagConfigReader.Read(unknown, unknown.Exports[0]));
    }

    [Fact]
    public void Collision_thresholds_can_be_left_at_their_defaults_replaced_or_removed()
    {
        KeyValuePair<object, object> heavy = new("EConstructableCollisionType::Heavy", 250f);

        Assert.Equal(5, ArcDamageModelReader.Thresholds(null).Length);
        Assert.Equal([(ArcCollisionType.Heavy, 250.0)], ArcDamageModelReader.Thresholds(new[] { heavy }));
        Assert.Equal([ArcCollisionType.Medium, ArcCollisionType.VeryHeavy, ArcCollisionType.Heavy],
            ArcDamageModelReader.Thresholds(new MapChange(["EConstructableCollisionType::VerySmall", "EConstructableCollisionType::Small"], [heavy])).Select(entry => entry.Type));
        Assert.Throws<InvalidDataException>(() => ArcDamageModelReader.Thresholds(1));
    }

    [Fact]
    public void The_reference_skeleton_is_found_after_other_data_and_checked_against_its_name_map()
    {
        byte[] skeleton = [.. Int(2), .. Name(Frame), .. Int(-1), .. Name(Child), .. Int(0), .. Int(2), .. Pose(), .. Pose(), .. Int(2)];
        CookedPackage package = Package([0xFF, 0x01, 0x02, .. skeleton, .. Name(Frame), .. Int(0), .. Name(Child), .. Int(1), 0, 0, 0, 0]);
        CookedPackage swapped = Package([.. skeleton, .. Name(Frame), .. Int(1), .. Name(Child), .. Int(0)]);

        Transform identity = new(Quaternion.Identity, default, Vector3D.One);
        Assert.Equal([new SkeletonBone("Frame_01", -1, identity), new SkeletonBone("Child_01", 0, identity)], ReferenceSkeletonReader.Read(package, package.Exports[0]));
        Assert.Throws<InvalidDataException>(() => ReferenceSkeletonReader.Read(swapped, swapped.Exports[0]));
    }

    [Fact]
    public void Falloff_curves_keep_their_interpolation_and_refuse_weighted_or_unordered_keys()
    {
        byte[] linear = [0, 0, 0, .. AnimationReaderTests.Floats(0f, 1.2f, 0f, 0f, 0f, 0f)];
        byte[] constant = [1, 0, 0, .. AnimationReaderTests.Floats(500f, 1f, 0f, 0f, 0f, 0f)];
        byte[] weighted = [2, 0, 3, .. AnimationReaderTests.Floats(500f, 1f, 0f, 0f, 0f, 0f)];
        CookedPackage package = Curve(linear, constant);

        Assert.Equal(
            [new FloatCurveKey(0, 1.2f, CurveInterpolation.Linear, 0, 0), new FloatCurveKey(500, 1, CurveInterpolation.Constant, 0, 0)],
            CurveKeyReader.ReadUnweighted(package, package.Exports[0]));
        CookedPackage unordered = Curve(constant, linear);
        CookedPackage cubic = Curve(linear, weighted);
        Assert.Throws<InvalidDataException>(() => CurveKeyReader.ReadUnweighted(unordered, unordered.Exports[0]));
        Assert.Throws<InvalidDataException>(() => CurveKeyReader.ReadUnweighted(cubic, cubic.Exports[0]));
        return;

        static CookedPackage Curve(byte[] first, byte[] second) => CookedPackage.Parse(SyntheticArchives.Package("/Game/Curve",
            [("Curve", PackageObjectIndex.Null, PackageObjectIndex.Null, 0, [0x00, 0x03, 0x00, 0x03, .. Int(2), .. first, .. second, 0, 0, 0, 0])]));
    }

    private static CookedPackage Package(byte[] payload) => CookedPackage.Parse(SyntheticArchives.Package("/Game/Config",
        [("Config", PackageObjectIndex.Null, PackageObjectIndex.Null, 0, payload)],
        extraNames: ["Frame_01", "EPartResistanceGroup::Normal", "Part.Decorator.ID.Frame", "Child_01"]));

    private static byte[] Int(int value) => BitConverter.GetBytes(value);

    private static byte[] Name(int index) => [.. Int(index), .. Int(0)];

    /// <summary>A map of one entry: no removed keys, a count of one, the entry.</summary>
    private static byte[] Map(byte[] entry) => [.. Int(0), .. Int(1), .. entry];

    /// <summary>An identity transform: unit quaternion, zero translation, unit scale.</summary>
    private static byte[] Pose() => [.. new double[] { 0, 0, 0, 1, 0, 0, 0, 1, 1, 1 }.SelectMany(BitConverter.GetBytes)];
}
