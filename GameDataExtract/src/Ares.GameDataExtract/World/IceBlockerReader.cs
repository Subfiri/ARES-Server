using System.Collections.Immutable;
using System.Globalization;
using Ares.Common.Maps;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>
/// Reads the placed <c>AIceBlockerActor</c> walls of a map (<see cref="IceBlocker"/>): their locations, resistance and
/// refreeze tuning, whole and half collision boxes, and initial state. Read the persistent level and every cell with
/// <see cref="ReadLevel"/>, then <see cref="Build"/>.
/// </summary>
/// <param name="sources">The packages and script layouts.</param>
/// <param name="components">Resolves the walls' collision boxes and world transforms.</param>
internal sealed class IceBlockerReader(MapRuleSources sources, ComponentReader components)
{
    private const int LocationDigits = 2;
    private const int RotationDigits = 3;
    private const int MaxClassDepth = 32;

    private static readonly PackageObjectIndex s_scriptClass = PackageObjectIndex.FromScriptPath(IceBlockerClasses.ScriptClass);

    private readonly Dictionary<string, string?> _scriptClasses = new(StringComparer.Ordinal);
    private readonly List<IceBlocker> _blockers = [];

    /// <summary>Reads the <c>AIceBlockerActor</c> walls placed in <paramref name="package"/> for <paramref name="cell"/>.</summary>
    /// <remarks>A wall that cannot be decoded is skipped so it never drops the whole map from the extract.</remarks>
    public void ReadLevel(MapCell cell, CookedPackage package)
    {
        foreach (ZenExport actor in PlacedActors.Actors(package))
        {
            if (!IsIceBlocker(package, actor.Class))
            {
                continue;
            }

            try
            {
                _blockers.Add(ReadBlocker(cell, new ExportRef(package, actor)));
            }
            catch (InvalidDataException)
            {
                // Skip unreadable walls rather than failing the entire map extract.
            }
        }
    }

    /// <summary>The walls, ordered by cell and actor name (ordinal).</summary>
    public ImmutableArray<IceBlocker> Build() =>
    [
        .. _blockers.OrderBy(blocker => blocker.Cell, StringComparer.Ordinal).ThenBy(blocker => blocker.Actor, StringComparer.Ordinal),
    ];

    private IceBlocker ReadBlocker(MapCell cell, ExportRef actor)
    {
        PropertyBag values = sources.Members(actor, IceBlockerClasses.Members);
        IceBlockerBox? whole = ReadBox(actor.Package, actor.Export, IceBlockerClasses.CollisionBoxWhole);
        IceBlockerBox? half = ReadBox(actor.Package, actor.Export, IceBlockerClasses.CollisionBoxHalf);
        Vector3D location = ReadLocation(actor.Package, actor.Export, whole);

        return new IceBlocker(
            cell.PackageName,
            actor.Export.Name,
            location,
            ReadOptionalDouble(values, IceBlockerClasses.BluntResistAmount),
            ReadOptionalDouble(values, IceBlockerClasses.MeleeResistAmount),
            ReadOptionalDouble(values, IceBlockerClasses.FireResistAmount),
            ReadOptionalDouble(values, IceBlockerClasses.RefreezeDelay),
            ReadOptionalDouble(values, IceBlockerClasses.RefreezeAmount),
            ReadOptionalDouble(values, IceBlockerClasses.RefreezeInterval),
            ReadOptionalDouble(values, IceBlockerClasses.FlashFreezeRefreezeDelay),
            whole,
            half,
            ReadInitialState(values));
    }

    private Vector3D ReadLocation(CookedPackage package, ZenExport actor, IceBlockerBox? whole)
    {
        if (package.Child(actor.Index, IceBlockerClasses.RootComponent) is not { } root)
        {
            return whole?.Center ?? default;
        }

        Transform world = components.Scenes.WorldTransform(package, root);
        return DecimalRounding.Round(world.Translation, LocationDigits);
    }

    private IceBlockerBox? ReadBox(CookedPackage package, ZenExport actor, string componentName)
    {
        if (package.Child(actor.Index, componentName) is not { } component)
        {
            return null;
        }

        ComponentShape shape;
        try
        {
            shape = components.Shape(package, component, CollisionComponentKind.Box);
        }
        catch (InvalidDataException)
        {
            // Script class defaults like Default__IceBlockerActor:CollisionBoxWhole do not carry BoxExtent in cooked data.
            return null;
        }

        Transform world = components.Scenes.WorldTransform(package, component);
        Vector3D halfSize = new(
            shape.BoxExtent.X * Math.Abs(world.Scale3D.X),
            shape.BoxExtent.Y * Math.Abs(world.Scale3D.Y),
            shape.BoxExtent.Z * Math.Abs(world.Scale3D.Z));

        return new IceBlockerBox(
            DecimalRounding.Round(world.Translation, LocationDigits),
            DecimalRounding.Round(TransformMath.ToRotator(world.Rotation), RotationDigits),
            DecimalRounding.Round(halfSize, LocationDigits));
    }

    private static double? ReadOptionalDouble(PropertyBag values, string name) =>
        values.Contains(name) ? Convert.ToDouble(values.Get<object>(name), CultureInfo.InvariantCulture) : null;

    private static IceBlockerInitialState? ReadInitialState(PropertyBag values)
    {
        if (!values.Contains(IceBlockerClasses.CurrentIceBlockerState))
        {
            return null;
        }

        object raw = values.Get<object>(IceBlockerClasses.CurrentIceBlockerState);
        if (raw is string text)
        {
            int separator = text.LastIndexOf("::", StringComparison.Ordinal);
            string member = separator >= 0 ? text[(separator + 2)..] : text;
            return Enum.TryParse(member, ignoreCase: false, out IceBlockerInitialState parsed)
                ? parsed
                : throw new InvalidDataException($"Unknown EIceBlockerState value '{text}'");
        }

        long numeric = Convert.ToInt64(raw, CultureInfo.InvariantCulture);
        return Enum.IsDefined(typeof(IceBlockerInitialState), (int)numeric)
            ? (IceBlockerInitialState)(int)numeric
            : throw new InvalidDataException($"Unknown EIceBlockerState numeric value {numeric}");
    }

    private bool IsIceBlocker(CookedPackage package, PackageObjectIndex classIndex)
    {
        if (classIndex == s_scriptClass)
        {
            return true;
        }

        return sources.Packages.Resolve(package, classIndex) is { } type &&
               string.Equals(ScriptClassOf(type), IceBlockerClasses.ScriptClass, StringComparison.Ordinal);
    }

    private string? ScriptClassOf(ExportRef type)
    {
        if (_scriptClasses.TryGetValue(type.Path, out string? known))
        {
            return known;
        }

        string? scriptClass = FirstScriptClass(type);
        _scriptClasses[type.Path] = scriptClass;
        return scriptClass;
    }

    /// <summary>The path of the first class of <paramref name="blueprint"/>'s super chain that is not a Blueprint.</summary>
    private string? FirstScriptClass(ExportRef blueprint)
    {
        ExportRef current = blueprint;
        for (int depth = 0; depth < MaxClassDepth; depth++)
        {
            if (sources.Packages.Resolve(current.Package, current.Export.Super) is not { } super)
            {
                return sources.Packages.ScriptPath(current.Export.Super);
            }

            current = super;
        }

        throw new InvalidDataException($"{blueprint.Path}: the class chain is too long");
    }
}
