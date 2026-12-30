using Ares.GameDataExtract.Animations;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>Reads the hole the Frigate leaves in the clouds (<see cref="FrigateCloudHole"/>) from the actor that flies it down.</summary>
internal static class FrigateCloudReader
{
    /// <summary>The hole, or null when the actor leaves none.</summary>
    /// <param name="sources">The packages and script layouts.</param>
    /// <param name="descent">The class of the actor that flies the ship down.</param>
    /// <param name="parts">The curves of the parts of its way down.</param>
    /// <exception cref="InvalidDataException">The hole does not follow the ship's way as expected, or a value does not decode.</exception>
    public static FrigateCloudHole? Read(MapRuleSources sources, ExportRef descent, IReadOnlyList<ExportRef> parts)
    {
        if (descent.Package.Exports.FirstOrDefault(export => sources.Packages.ScriptPath(export.Class) == FrigateCloudMembers.ComponentClass) is not { } component)
        {
            return null;
        }

        ExportRef template = new(descent.Package, component);
        PropertyBag values = sources.Members(template, FrigateCloudMembers.FollowsPath, FrigateCloudMembers.LeadSeconds, FrigateCloudMembers.Offset);
        if (!values.Get(FrigateCloudMembers.FollowsPath, false) || values.Get(FrigateCloudMembers.Offset, default(Vector3D)) != default || parts is not [var way])
        {
            throw new InvalidDataException($"{template.Path} does not open the clouds on the one way of the ship");
        }

        ExportRef actor = sources.Asset(template, FrigateCloudMembers.Actor);
        ExportRef opening = sources.Asset(sources.Export(actor.Package.Name, $".Default__{actor.Export.Name}"), FrigateCloudMembers.Opening);
        double seconds = CurveKeyReader.LatestKeyTime(opening.Package, opening.Export, AnimationFormats.TranslateRotateCurveTrailer);
        return seconds > 0
            ? new FrigateCloudHole(actor.Path, values.Get(FrigateCloudMembers.LeadSeconds, 0.0), seconds, Track(0), Track(1), Track(2))
            : throw new InvalidDataException($"{opening.Path} lasts {seconds} s");

        IReadOnlyList<FloatCurveKey> Track(int axis) =>
            CurveKeyReader.ReadUnweighted(way.Package, way.Export, AnimationFormats.TranslateRotateCurveTrailer, AnimationFormats.TranslateRotateCurveTranslation + axis);
    }
}
