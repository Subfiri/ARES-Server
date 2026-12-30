using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>Reads the box components that react to who touches them (<see cref="TriggerBox"/>).</summary>
internal static class TriggerBoxReader
{
    private const int LocationDigits = 2;
    private const int RotationDigits = 3;

    /// <summary>The box of a box component, in world space.</summary>
    /// <param name="components">What resolves components.</param>
    /// <param name="package">The component's package.</param>
    /// <param name="component">The component.</param>
    /// <param name="scriptDefault">The size the script class of its actor gives it when nothing stores one; null when it is not known.</param>
    /// <exception cref="InvalidDataException">The box does not decode.</exception>
    public static TriggerBox Read(ComponentReader components, CookedPackage package, ZenExport component, ComponentShape? scriptDefault = null)
    {
        Vector3D extent = components.Shape(package, component, CollisionComponentKind.Box, scriptDefault).BoxExtent;
        Transform world = components.Scenes.WorldTransform(package, component);
        Vector3D half = new(
            extent.X * Math.Abs(world.Scale3D.X),
            extent.Y * Math.Abs(world.Scale3D.Y),
            extent.Z * Math.Abs(world.Scale3D.Z));
        return new TriggerBox(
            DecimalRounding.Round(world.Translation, LocationDigits),
            DecimalRounding.Round(TransformMath.ToRotator(world.Rotation), RotationDigits),
            DecimalRounding.Round(half, LocationDigits));
    }
}
