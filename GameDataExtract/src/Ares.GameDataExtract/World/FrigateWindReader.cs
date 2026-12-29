using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>Reads where wind blows on the Frigate (<see cref="FrigateWind"/>) from the exhausts in the ship's level.</summary>
internal static class FrigateWindReader
{
    // How far a box may be tilted, in degrees, and how far its scale may be from 1.
    private const double Tolerance = 1e-3;

    /// <summary>The winds of the exhausts in <paramref name="level"/>, by the name of the exhaust (ordinal).</summary>
    /// <param name="sources">The packages and script layouts.</param>
    /// <param name="level">The ship's level.</param>
    /// <exception cref="InvalidDataException">An exhaust does not decode as expected.</exception>
    public static IReadOnlyList<FrigateWind> Read(MapRuleSources sources, CookedPackage level)
    {
        ComponentReader components = new(sources.Packages);
        return
        [
            .. PlacedActors.Actors(level)
                .Where(actor => actor.Class.Kind == PackageObjectKind.PackageImport && sources.NativeClassOf(level, actor.Class, level.Name) == FrigateExhaustMembers.ActorClass)
                .Select(actor => Wind(sources, components, new ExportRef(level, actor)))
                .OrderBy(wind => wind.Actor, StringComparer.Ordinal),
        ];
    }

    private static FrigateWind Wind(MapRuleSources sources, ComponentReader components, ExportRef exhaust)
    {
        PropertyBag values = sources.Members(exhaust, FrigateExhaustMembers.Speed, FrigateExhaustMembers.StartsAfter, FrigateExhaustMembers.Cycle, FrigateExhaustMembers.Falloff);
        ZenExport box = Component(exhaust, FrigateExhaustMembers.Box);

        // The game takes the box from where the exhaust's root is in its own parent, whatever that is attached to.
        Transform place = TransformMath.Compose(Place(components, exhaust, box), Place(components, exhaust, Component(exhaust, FrigateExhaustMembers.Root)));
        Rotator rotation = TransformMath.ToRotator(place.Rotation);
        (double x, double y, double z) = place.Scale3D;
        if (Math.Abs(rotation.Pitch) + Math.Abs(rotation.Roll) > Tolerance || Math.Abs(x - 1) + Math.Abs(y - 1) + Math.Abs(z - 1) > Tolerance)
        {
            throw new InvalidDataException($"The wind of {exhaust.Path} is tilted by {rotation} or scaled by {place.Scale3D}");
        }

        Vector3D extent = components.Shape(exhaust.Package, box, CollisionComponentKind.Box).BoxExtent;
        return new FrigateWind(exhaust.Export.Name, place.Translation, rotation.Yaw, extent, values.Get(FrigateExhaustMembers.Speed, FrigateExhaustMembers.DefaultSpeed),
            values.Get(FrigateExhaustMembers.StartsAfter, 0f), Keys(exhaust, values, FrigateExhaustMembers.Cycle), Keys(exhaust, values, FrigateExhaustMembers.Falloff));
    }

    private static ZenExport Component(ExportRef exhaust, string name) =>
        exhaust.Package.Child(exhaust.Export.Index, name) ?? throw new InvalidDataException($"{exhaust.Path} has no {name}");

    private static Transform Place(ComponentReader components, ExportRef exhaust, ZenExport component)
    {
        RelativePlace place = components.Scenes.RelativePlace(exhaust.Package, component);
        return TransformMath.FromParts(place.Location, place.Rotation, place.Scale);
    }

    private static IReadOnlyList<FloatCurveKey> Keys(ExportRef exhaust, PropertyBag values, string member) =>
        values.Get<PropertyBag?>(member, null) is { } curve
            && curve.Get("ExternalCurve", default(ObjectReference)).IsNull
            && curve.Get<PropertyBag?>("EditorCurveData", null)?.Get<object[]>("Keys", []) is { Length: > 0 } keys
            ? [.. keys.Cast<FloatCurveKey>()]
            : throw new InvalidDataException($"{exhaust.Path}: {member} has no keys of its own");
}
