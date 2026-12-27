using Ares.GameDataExtract.Animations;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Assets;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>Reads how long the actors that land things (<c>ALaunchableSpawnOrchestrator</c>) take for a way down or up.</summary>
internal static class LaunchMotionReader
{
    /// <summary>Seconds a motion takes, which is how long its curve is.</summary>
    /// <param name="sources">The packages and script layouts.</param>
    /// <param name="type">The actor's Blueprint, with its class default.</param>
    /// <param name="motion">The member that holds the motion.</param>
    /// <exception cref="InvalidDataException">The class has no such motion, or its curve is empty.</exception>
    public static double Seconds(MapRuleSources sources, ArchetypeClass type, string motion)
    {
        string archetype = type.Archetype;
        ExportRef actor = sources.Export(archetype[..archetype.LastIndexOf('.')], archetype[archetype.LastIndexOf('.')..]);
        (PropertyBag values, CookedPackage package) = sources.Nearest(actor, motion) ?? throw new InvalidDataException($"{actor.Path} has no {motion}");
        ObjectReference reference = values.Get<PropertyBag>(motion).Get<ObjectReference>(FrigateMembers.MotionCurve);
        ExportRef curve = sources.Packages.Reference(package, reference.Value) ?? throw new InvalidDataException($"{actor.Path}: {motion} has no curve");
        double seconds = CurveKeyReader.LatestKeyTime(curve.Package, curve.Export, AnimationFormats.TranslateRotateCurveTrailer);
        return seconds > 0 ? seconds : throw new InvalidDataException($"{actor.Path}: {motion} takes {seconds} s");
    }
}
