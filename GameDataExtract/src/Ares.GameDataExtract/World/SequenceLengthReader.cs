using Ares.GameDataExtract.Animations;
using Ares.GameDataExtract.Loot;
using Ares.GameDataExtract.Packages;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>
/// Reads how long an animation component of a Blueprint (<see cref="ExtractionMembers.AnimationComponentClass"/>) plays, and where it moves its component. Its
/// tracks hold a native struct of unknown layout, so their curves are the packages the tracks' bytes refer to (four-byte
/// package import references), audio left out; each must be a rich-curve asset.
/// </summary>
internal static class SequenceLengthReader
{
    private const int TracksIndex = 0;
    private const int PlaySpeedIndex = 1;
    private const string AudioFolder = "/Game/Pioneer/Audio/";

    /// <summary>
    /// The seconds <paramref name="animation"/> plays: the latest key of its tracks' curves, as a float, over the animation
    /// class's default play speed.
    /// </summary>
    /// <exception cref="InvalidDataException">The template sets no tracks, or a play speed of its own; or a curve does not decode.</exception>
    public static double Seconds(MapRuleSources sources, ExportRef animation)
    {
        float latest = Curves(sources, animation)
            .Select(curve => CurveKeyReader.LatestKeyTime(curve, curve.Exports[0], AnimationFormats.TranslateRotateCurveTrailer)).DefaultIfEmpty().Max();
        return LootNumbers.Single(latest) / ExtractionDefaults.AnimationPlaySpeed;
    }

    /// <summary>
    /// How far <paramref name="animation"/> has moved its component from its place after <paramref name="seconds"/>, for an
    /// animation of a single translate-rotate curve.
    /// </summary>
    /// <exception cref="InvalidDataException">As for <see cref="Seconds"/>, or the animation has several curves.</exception>
    public static Vector3D Offset(MapRuleSources sources, ExportRef animation, double seconds)
    {
        CookedPackage curve = Curve(sources, animation);
        return new Vector3D(Moved(0), Moved(1), Moved(2));

        double Moved(int axis) => FloatCurve.Evaluate(Track(curve, AnimationFormats.TranslateRotateCurveTranslation + axis), seconds * ExtractionDefaults.AnimationPlaySpeed, 0);
    }

    /// <summary>
    /// How <paramref name="animation"/> turns its component, for an animation of a single translate-rotate curve. The animation
    /// class plays at <see cref="ExtractionDefaults.AnimationPlaySpeed"/>, so the curve's times are seconds.
    /// </summary>
    /// <exception cref="InvalidDataException">As for <see cref="Offset"/>.</exception>
    public static MultiProbeTilt Tilt(MapRuleSources sources, ExportRef animation)
    {
        CookedPackage curve = Curve(sources, animation);
        return new MultiProbeTilt(Turned(0), Turned(1), Turned(2));

        IReadOnlyList<FloatCurveKey> Turned(int axis) => Track(curve, AnimationFormats.TranslateRotateCurveRotation + axis);
    }

    private static CookedPackage Curve(MapRuleSources sources, ExportRef animation) => Curves(sources, animation) is [var curve]
        ? curve
        : throw new InvalidDataException($"{animation.Path} does not refer to one curve");

    private static IReadOnlyList<FloatCurveKey> Track(CookedPackage curve, int member) =>
        CurveKeyReader.ReadUnweighted(curve, curve.Exports[0], AnimationFormats.TranslateRotateCurveTrailer, member);

    /// <summary>The curve packages the tracks of <paramref name="animation"/> refer to, in name order, each with its one curve.</summary>
    private static IReadOnlyList<CookedPackage> Curves(MapRuleSources sources, ExportRef animation)
    {
        string[] reflected = [.. sources.Layouts.Type(ExtractionMembers.AnimationComponentClass).Members.Take(2).Select(member => member.Name)];
        if (!reflected.SequenceEqual([ExtractionMembers.AnimationTracks, ExtractionMembers.StandardPlaySpeed], StringComparer.Ordinal))
        {
            throw new InvalidDataException($"{ExtractionMembers.AnimationComponentClass} members start ({string.Join(", ", reflected)})");
        }

        CookedPackage package = animation.Package;
        int start = CookedPackage.StartOf(animation.Export);
        UnversionedHeader header = UnversionedHeader.Read(package.Data, start);
        if (!header.IsNonZero(TracksIndex) || header.Contains(PlaySpeedIndex) || ExportBytes.Int32(package.Data, header.ValuesOffset) <= 0)
        {
            throw new InvalidDataException($"{animation.Path} has no tracks, or its own play speed");
        }

        ReadOnlySpan<byte> body = package.Data.AsSpan(header.ValuesOffset, start + (int)animation.Export.SerialSize - header.ValuesOffset);
        SortedSet<string> curves = new(StringComparer.Ordinal);
        for (int at = 0; at + sizeof(int) <= body.Length; at++)
        {
            if (ImportedPackage(package, ExportBytes.Int32(body, at)) is { } name && !name.StartsWith(AudioFolder, StringComparison.Ordinal))
            {
                curves.Add(name);
            }
        }

        if (curves.Count == 0)
        {
            throw new InvalidDataException($"{animation.Path} refers to no curve");
        }

        return [.. curves.Select(name => sources.Load(name) is { Exports.Count: 1 } curve
            ? curve
            : throw new InvalidDataException($"{name}: expected one curve export"))];
    }

    /// <summary>The package a reference value of <paramref name="package"/> imports, when it is a package import.</summary>
    private static string? ImportedPackage(CookedPackage package, int value)
    {
        return package.IsImportReference(value) && package.Header.Imports[-value - 1] is { Kind: PackageObjectKind.PackageImport } import
            ? package.Header.ImportedPackageNames[import.ImportedPackageIndex]
            : null;
    }
}
