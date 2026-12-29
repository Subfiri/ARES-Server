using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Assets;

namespace Ares.GameDataExtract.Enemies;

/// <summary>A static mesh or a proxy without any that is a part of an ARC's style, which no bone of its skeletal mesh is.</summary>
/// <param name="Name">The name of its component.</param>
/// <param name="Tags">Its tags.</param>
/// <param name="Socket">The socket or bone of the skeletal mesh it is attached to; null when the style names none.</param>
internal sealed record StaticPart(string Name, IReadOnlyList<string> Tags, string? Socket);

/// <summary>
/// Finds the cooked objects of an ARC class: its class export, its parent Blueprint classes, the components of its class
/// default, and the style class with the tag config and skeletal mesh that style imports.
/// </summary>
internal sealed class ArcBlueprints
{
    /// <summary>The script class of a skeletal mesh.</summary>
    public const string SkeletalMeshClass = "/Script/Engine.SkeletalMesh";

    private const string StaticMeshPartClass = "/Script/Angelscript.StaticMeshStyleComponent";
    private const string ProxyPartClass = "/Script/EmbarkConstructable.ConstructableStyleProxyComponent";
    private const string PartTagsMember = "PartTags";
    private const string DefaultPrefix = "Default__";
    private const string TemplateSuffix = "_GEN_VARIABLE";
    private const int MaxDepth = 32;

    /// <summary>The native base class of a static mesh style component, whose first member holds its part's tags.</summary>
    private static readonly StructSchema s_staticMeshPart = new("ConstructableStaticMeshStyleComponent",
        [new PropertyField(PartTagsMember, PropertyType.StructOf(EngineStructs.GameplayTagContainer))]);

    /// <summary>The native class of a style proxy component, whose first member holds its part's tags too; no script class adds to it.</summary>
    private static readonly StructSchema s_proxyPart = new("ConstructableStyleProxyComponent",
        [new PropertyField(PartTagsMember, PropertyType.StructOf(EngineStructs.GameplayTagContainer))]);

    private readonly ItemSources _sources;

    /// <summary>A finder over <paramref name="sources"/>.</summary>
    public ArcBlueprints(ItemSources sources) => _sources = sources;

    /// <summary>The export at <paramref name="objectPath"/> (<c>/Game/Package.Object</c>).</summary>
    /// <exception cref="InvalidDataException">The package is not in the game archives or has no such export.</exception>
    public ExportRef Export(string objectPath)
    {
        int dot = objectPath.LastIndexOf('.');
        CookedPackage package = _sources.Packages.Load(objectPath[..dot]) ?? throw new InvalidDataException($"{objectPath[..dot]} is not in the game archives");
        ZenExport export = package.Exports.FirstOrDefault(candidate => package.Header.ExportPath(candidate.Index) == objectPath)
            ?? throw new InvalidDataException($"{package.Name} has no export {objectPath}");
        return new ExportRef(package, export);
    }

    /// <summary>The class default object of the Blueprint class <paramref name="classExport"/>.</summary>
    /// <exception cref="InvalidDataException">Its package has no class default object for it.</exception>
    public static ExportRef ClassDefault(ExportRef classExport)
    {
        string path = $"{classExport.Package.Name}.{DefaultPrefix}{classExport.Export.Name}";
        return classExport.Package.Exports.FirstOrDefault(export => classExport.Package.Header.ExportPath(export.Index) == path) is { } found
            ? new ExportRef(classExport.Package, found)
            : throw new InvalidDataException($"{classExport.Path} has no class default object");
    }

    /// <summary><paramref name="classExport"/>, then each parent Blueprint class up to the first script class.</summary>
    /// <exception cref="InvalidDataException">A super class cannot be resolved, or the chain is too long.</exception>
    private List<ExportRef> ClassChain(ExportRef classExport)
    {
        List<ExportRef> chain = [classExport];
        while (chain[^1].Export.Super.Kind == PackageObjectKind.PackageImport)
        {
            if (chain.Count > MaxDepth)
            {
                throw new InvalidDataException($"{classExport.Path}: the class chain is too long");
            }

            chain.Add(_sources.Packages.Resolve(chain[^1].Package, chain[^1].Export.Super)
                ?? throw new InvalidDataException($"{chain[^1].Path}: the super class cannot be resolved"));
        }

        return chain;
    }

    /// <summary>The script class the Blueprint class <paramref name="classExport"/> derives from (its first script super class).</summary>
    /// <exception cref="InvalidDataException">The class chain cannot be followed or ends at no known script class.</exception>
    public string ScriptClass(ExportRef classExport)
    {
        ExportRef last = ClassChain(classExport)[^1];
        return last.Export.Super.Kind == PackageObjectKind.ScriptImport && _sources.Packages.ScriptPath(last.Export.Super) is { } path
            ? path
            : throw new InvalidDataException($"{classExport.Path} derives from no known script class");
    }

    /// <summary>The component <paramref name="name"/> of the class default of <paramref name="classExport"/> or of the nearest parent class that has it.</summary>
    public ExportRef? Component(ExportRef classExport, string name)
    {
        foreach (ExportRef type in ClassChain(classExport))
        {
            string path = $"{type.Package.Name}.{DefaultPrefix}{type.Export.Name}:{name}";
            if (type.Package.Exports.FirstOrDefault(export => type.Package.Header.ExportPath(export.Index) == path) is { } found)
            {
                return new ExportRef(type.Package, found);
            }
        }

        return null;
    }

    /// <summary>The component of script class <paramref name="scriptClass"/> that <paramref name="classExport"/> or its nearest parent class adds, if any.</summary>
    /// <exception cref="InvalidDataException">The class chain cannot be followed.</exception>
    public ExportRef? Template(ExportRef classExport, string scriptClass)
    {
        foreach (ExportRef type in ClassChain(classExport))
        {
            if (type.Package.Exports.FirstOrDefault(export => _sources.Packages.ScriptPath(export.Class) == scriptClass && export.Name.EndsWith(TemplateSuffix, StringComparison.Ordinal)) is { } found)
            {
                return new ExportRef(type.Package, found);
            }
        }

        return null;
    }

    /// <summary>The function <paramref name="name"/> of the Blueprint class <paramref name="classExport"/> or of the nearest parent Blueprint class that has it.</summary>
    /// <exception cref="InvalidDataException">The class chain cannot be followed.</exception>
    public ExportRef? Function(ExportRef classExport, string name)
    {
        foreach (ExportRef type in ClassChain(classExport))
        {
            string path = $"{type.Path}:{name}";
            if (type.Package.Exports.FirstOrDefault(export => type.Package.Header.ExportPath(export.Index) == path) is { } found)
            {
                return new ExportRef(type.Package, found);
            }
        }

        return null;
    }

    /// <summary>The style class the class default's spawn size component names.</summary>
    /// <exception cref="InvalidDataException">The class has no spawn size component, or it names no style class.</exception>
    public ExportRef StyleClass(ExportRef classExport)
    {
        ExportRef component = Component(classExport, "SpawnSizeComponent") ?? throw new InvalidDataException($"{classExport.Path}: no spawn size component");
        return _sources.Holder(component, "StyleAssemblyClass") is ({ } own, { } package)
            && _sources.Packages.Reference(package, own.Get<ObjectReference>("StyleAssemblyClass").Value) is { } style
            ? style
            : throw new InvalidDataException($"{classExport.Path}: the spawn size component names no style class");
    }

    /// <summary>
    /// The tag config and the skeletal mesh the style class (or the nearest parent Blueprint class importing either) imports;
    /// null for a style of static mesh parts alone (<see cref="StaticParts"/>), which has no tag config.
    /// </summary>
    /// <exception cref="InvalidDataException">The style does not import exactly one of each, or has no parts at all.</exception>
    public (ExportRef TagConfig, ExportRef Mesh)? StyleAssets(ExportRef styleClass)
    {
        List<ExportRef> configs = [];
        List<ExportRef> meshes = [];
        foreach (ExportRef type in ClassChain(styleClass))
        {
            foreach (string name in type.Package.Header.ImportedPackageNames.Where(name => name.StartsWith("/Game/", StringComparison.Ordinal)))
            {
                if (_sources.Packages.Load(name) is not { } imported)
                {
                    continue;
                }

                foreach (ZenExport export in imported.Exports)
                {
                    switch (_sources.Packages.ScriptPath(export.Class))
                    {
                        case StyleTagConfigReader.TagConfigClass:
                            configs.Add(new ExportRef(imported, export));
                            break;
                        case SkeletalMeshClass:
                            meshes.Add(new ExportRef(imported, export));
                            break;
                    }
                }
            }

            if (configs.Count > 0 || meshes.Count > 0)
            {
                break;
            }
        }

        return configs.Count == 1 && meshes.Count == 1
            ? (configs[0], meshes[0])
            : configs.Count == 0 && StaticParts(styleClass).Count > 0 ? null
            : throw new InvalidDataException($"{styleClass.Path}: expected one tag config and one skeletal mesh, found {configs.Count} and {meshes.Count}");
    }

    /// <summary>
    /// The static mesh parts of a style: the static mesh style components of the style class and its parent
    /// Blueprint classes, which are parts beside the skeletal mesh's bones. A style proxy component, which has tags and a
    /// place but no mesh, counts like one. A component a class overrides counts once.
    /// </summary>
    /// <exception cref="InvalidDataException">A component's tags or its place do not decode.</exception>
    public IReadOnlyList<StaticPart> StaticParts(ExportRef styleClass)
    {
        Dictionary<string, string> sockets = new(StringComparer.Ordinal);
        Dictionary<string, IReadOnlyList<string>> tags = new(StringComparer.Ordinal);
        foreach (ExportRef type in ClassChain(styleClass))
        {
            foreach (ZenExport export in type.Package.Exports.Where(export => !tags.ContainsKey(export.Name)))
            {
                if (_sources.Packages.ScriptPath(export.Class) is (StaticMeshPartClass or ProxyPartClass) and var kind)
                {
                    tags[export.Name] = PartTags(new ExportRef(type.Package, export), kind == ProxyPartClass ? static _ => s_proxyPart : Scripted);
                }
            }

            foreach (PropertyBag node in ConstructionNodes.Read(type.Package))
            {
                if (node.Get(ConstructionNodes.AttachedTo, CookedPackage.NoneName) is var socket && socket != CookedPackage.NoneName)
                {
                    _ = sockets.TryAdd(node.Get(ConstructionNodes.ComponentName, CookedPackage.NoneName), socket);
                }
            }
        }

        return [.. tags.Select(part => Part(part.Key.EndsWith(TemplateSuffix, StringComparison.Ordinal) ? part.Key[..^TemplateSuffix.Length] : part.Key, part.Value))];

        StaticPart Part(string name, IReadOnlyList<string> own) => new(name, own, sockets.GetValueOrDefault(name));

        StructSchema Scripted(ExportRef component) => _sources.ChainOf(component) is var script ? new StructSchema(script.Name, script.Members, s_staticMeshPart) : s_staticMeshPart;
    }

    /// <summary>The tags the style component <paramref name="component"/> or its nearest archetype storing any gives its part.</summary>
    private string[] PartTags(ExportRef component, Func<ExportRef, StructSchema> schemaOf)
    {
        foreach (ExportRef archetype in _sources.Defaults.Archetypes(component))
        {
            PropertyBag own = PropertyReader.ReadPrefix(archetype.Package, CookedPackage.StartOf(archetype.Export), schemaOf(archetype), out _);
            if (own.Contains(PartTagsMember))
            {
                return own.Get<string[]>(PartTagsMember);
            }
        }

        return [];
    }

    /// <summary>The components of a script class <paramref name="blueprint"/> itself adds or sets.</summary>
    /// <param name="blueprint">The Blueprint class.</param>
    /// <param name="script">The components' script class.</param>
    /// <returns>Their exports.</returns>
    public IReadOnlyList<ExportRef> Components(ExportRef blueprint, string script)
    {
        string prefix = blueprint.Path + ":";
        return
        [
            .. blueprint.Package.Exports.Select(export => new ExportRef(blueprint.Package, export))
                .Where(export => export.Path.StartsWith(prefix, StringComparison.Ordinal) && _sources.Packages.ScriptPath(export.Export.Class) is { } path
                    && _sources.Layouts.NameOf(path, "U") is { } name && _sources.Derives(name, script)),
        ];
    }

    /// <summary>
    /// The script members <paramref name="target"/> resolves to along its archetype chain, read up to the members past the
    /// known part of each object's chain (the native base classes, which hold nothing these readers use).
    /// </summary>
    /// <exception cref="InvalidDataException">An object of the chain stores a member inside the known chain that cannot be read.</exception>
    public PropertyBag ScriptMembers(ExportRef target)
    {
        IReadOnlyList<ExportRef> chain = _sources.Defaults.Archetypes(target);
        PropertyBag? merged = null;
        for (int i = chain.Count - 1; i >= 0; i--)
        {
            PropertyBag own = OwnScriptMembers(chain[i]);
            merged = merged is null ? own : own.Over(merged);
        }

        return merged ?? throw new InvalidOperationException("An archetype chain holds at least the object itself");
    }

    /// <summary>
    /// The script members of the most derived object along <paramref name="target"/>'s archetype chain that stores
    /// <paramref name="member"/>, with its package (object references resolve against it), or <see langword="null"/>.
    /// </summary>
    /// <exception cref="InvalidDataException">An object of the chain stores a member inside the known chain that cannot be read.</exception>
    public (PropertyBag Values, CookedPackage Package)? ScriptHolder(ExportRef target, string member)
    {
        foreach (ExportRef archetype in _sources.Defaults.Archetypes(target))
        {
            PropertyBag own = OwnScriptMembers(archetype);
            if (own.Contains(member))
            {
                return (own, archetype.Package);
            }
        }

        return null;
    }

    /// <summary>The script members <paramref name="target"/> stores itself (see <see cref="ScriptMembers"/>).</summary>
    /// <exception cref="InvalidDataException">The object stores a member inside the known chain that cannot be read.</exception>
    public PropertyBag OwnScriptMembers(ExportRef target)
    {
        StructSchema schema = _sources.ChainOf(target);
        int start = CookedPackage.StartOf(target.Export);
        PropertyBag own = PropertyReader.ReadPrefix(target.Package, start, schema, out bool complete);
        return complete || UnversionedHeader.Read(target.Package.Data, start).Members.All(member => !member.IsNonZero || member.Index >= schema.ChainLength || schema.At(member.Index).Field is not null)
            ? own
            : throw new InvalidDataException($"{target.Path} stores an unknown member of {schema.Name}");
    }
}
