using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>Follows the power of placed actors: from a power component to the actors it powers.</summary>
/// <param name="sources">The packages and script layouts.</param>
internal sealed class PoweredActors(MapRuleSources sources)
{
    private const string LevelPrefix = "PersistentLevel.";

    /// <summary>A component of a placed actor.</summary>
    /// <exception cref="InvalidDataException">The actor has no such component.</exception>
    public static ExportRef Component(CookedPackage package, ZenExport actor, string name) =>
        new(package, package.Child(actor.Index, name) ?? throw new InvalidDataException($"{package.Header.ExportPath(actor.Index)} has no {name}"));

    /// <summary>Whether a placed actor's class is one of the Blueprints in <paramref name="blueprints"/>.</summary>
    public static bool Is(CookedPackage package, PackageObjectIndex index, IReadOnlyList<string> blueprints) =>
        index.Kind == PackageObjectKind.PackageImport
        && index.ImportedPackageIndex < package.Header.ImportedPackageNames.Count
        && blueprints.Contains(package.Header.ImportedPackageNames[index.ImportedPackageIndex], StringComparer.Ordinal);

    /// <summary>The placed actors a power component powers: those of its own level it refers to, then those it names by path.</summary>
    /// <exception cref="InvalidDataException">It powers something that is not an actor of a level.</exception>
    public ExportRef[] Powers(ExportRef component) =>
    [
        .. sources.Nearest(component, HiddenBunkerClasses.Powers) is { } stored
            ? stored.Values.Get<object[]>(HiddenBunkerClasses.Powers, []).Cast<ObjectReference>().Select(reference => Referred(stored.Package, reference))
            : [],
        .. sources.Members(component, HiddenBunkerClasses.RelayPowers).Get<object[]>(HiddenBunkerClasses.RelayPowers, []).Cast<SoftObjectPath>().Select(Placed),
    ];

    /// <summary>A powered door.</summary>
    /// <exception cref="InvalidDataException">The powered actor is not a door, which has no such member.</exception>
    public PoweredDoor Door(ExportRef door)
    {
        bool opens = sources.Flags(door, [PowerCircuitClasses.OpensWithPower]).GetValueOrDefault(PowerCircuitClasses.OpensWithPower, PowerCircuitClasses.DefaultOpensWithPower);
        return new PoweredDoor(door.Package.Name, door.Export.Name, opens);
    }

    /// <summary>A powered door, or null when the powered actor is not a door (for example a lamp or puzzle relay).</summary>
    public PoweredDoor? TryDoor(ExportRef actor) => sources.Has(actor, PowerCircuitClasses.OpensWithPower) ? Door(actor) : null;

    private ExportRef Referred(CookedPackage package, ObjectReference reference) =>
        sources.Packages.Reference(package, reference.Value) ?? throw new InvalidDataException($"{package.Name}: a power component powers nothing by one of its references");

    /// <summary>The placed actor a path names.</summary>
    /// <exception cref="InvalidDataException">It names no actor of a level.</exception>
    public ExportRef Placed(SoftObjectPath path) => path.SubPath.StartsWith(LevelPrefix, StringComparison.Ordinal)
        ? sources.Export(path.PackageName, ":" + path.SubPath)
        : throw new InvalidDataException($"{path.Path} is not an actor of a level");
}
