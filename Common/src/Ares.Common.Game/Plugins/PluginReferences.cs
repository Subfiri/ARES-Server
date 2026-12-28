using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace Ares.Common.Game.Plugins;

/// <summary>
/// Compares what a plugin uses of ARES with what this version of ARES has, without running the plugin: every type, method and field of ARES
/// that its DLL, or a library in its folder, names. .NET itself would notice a missing one only when the code that uses it runs.
/// </summary>
internal sealed class PluginReferences
{
    private const string OwnAssemblies = "Ares.";

    private const BindingFlags AllMembers = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    // Lets a plugin use what is not public, which its author has asked the compiler for.
    private const string IgnoresAccessChecks = "IgnoresAccessChecksToAttribute";

    // How the methods of properties and events start.
    private static readonly string[] s_accessors = ["get_", "set_", "add_", "remove_"];

    private readonly SortedSet<string> _missing = new(StringComparer.Ordinal);
    private readonly HashSet<Assembly> _checked = [];
    private readonly AssemblyLoadContext _context;

    private PluginReferences(AssemblyLoadContext context) => _context = context;

    /// <summary>Names what a plugin uses of ARES that this version does not have.</summary>
    /// <param name="context">Where the plugin is loaded.</param>
    /// <param name="plugin">The plugin's DLL.</param>
    /// <returns>The missing types and members, in the order of their names.</returns>
    /// <exception cref="BadImageFormatException">A DLL is damaged.</exception>
    public static IReadOnlyCollection<string> Missing(AssemblyLoadContext context, Assembly plugin)
    {
        PluginReferences references = new(context);
        references.Check(plugin, main: true);
        return references._missing;
    }

    private void Check(Assembly assembly, bool main)
    {
        if (!_checked.Add(assembly))
        {
            return;
        }

        using PEReader file = new(File.OpenRead(assembly.Location));
        MetadataReader reader = file.GetMetadataReader();
        HashSet<AssemblyReferenceHandle> own = CheckAssemblies(reader, main);
        Module module = assembly.ManifestModule;
        bool anyAccess = reader.TypeDefinitions.Any(type => reader.GetString(reader.GetTypeDefinition(type).Name) == IgnoresAccessChecks);
        string? user = assembly.GetName().Name;
        HashSet<TypeReferenceHandle> missing = [.. reader.TypeReferences.Where(type => IsOwn(reader, type, own)
            && !Resolve(NameOf(reader, type), () => module.ResolveType(MetadataTokens.GetToken(type)), anyAccess, user))];

        foreach (MemberReferenceHandle handle in reader.MemberReferences)
        {
            MemberReference member = reader.GetMemberReference(handle);
            if (OwnerOf(reader, member.Parent) is not { } owner || !IsOwn(reader, owner, own) || missing.Contains(owner))
            {
                continue;
            }

            string name = reader.GetString(member.Name);
            string called = NameOf(reader, owner, name);
            Resolve(called, () => module.ResolveMember(MetadataTokens.GetToken(handle)), anyAccess, user,
                () => module.ResolveType(MetadataTokens.GetToken(owner)).GetMember(name, AllMembers).Length > 0 ? $"{called} (changed)" : called);
        }

        CheckOverrides(assembly);
    }

    // Finds the references to ARES's own assemblies, and goes on with the libraries the plugin brings.
    private HashSet<AssemblyReferenceHandle> CheckAssemblies(MetadataReader reader, bool main)
    {
        HashSet<AssemblyReferenceHandle> own = [];
        foreach (AssemblyReferenceHandle handle in reader.AssemblyReferences)
        {
            string name = reader.GetString(reader.GetAssemblyReference(handle).Name);
            Assembly loaded;
            try
            {
                loaded = _context.LoadFromAssemblyName(new AssemblyName(name));
            }
            catch (Exception error) when (error is IOException or BadImageFormatException)
            {
                // A library may name others it can do without.
                if (main && name.StartsWith(OwnAssemblies, StringComparison.Ordinal))
                {
                    _missing.Add($"{name}.dll");
                }

                continue;
            }

            if (AssemblyLoadContext.GetLoadContext(loaded) == _context)
            {
                Check(loaded, main: false);
            }
            else if (name.StartsWith(OwnAssemblies, StringComparison.Ordinal))
            {
                own.Add(handle);
            }
        }

        return own;
    }

    // Whether the plugin can use a type or member, as far as that can be known.
    private bool Resolve(string name, Func<MemberInfo?> resolve, bool anyAccess, string? user, Func<string>? whenMissing = null)
    {
        try
        {
            if (resolve() is not { } member || anyAccess || IsOpen(member, user))
            {
                return true;
            }

            _missing.Add($"{name} (not public)");
        }
        catch (Exception error) when (error is MissingMemberException or TypeLoadException)
        {
            _missing.Add(whenMissing?.Invoke() ?? name);
        }
        catch (Exception error) when (error is ArgumentException or BadImageFormatException or IOException)
        {
            // Members of a generic type can depend on types that are known only while the plugin runs, and libraries can be missing.
            return true;
        }

        return false;
    }

    // An override of a method that is gone compiles into a method nobody calls, and .NET does not mind.
    private void CheckOverrides(Assembly assembly)
    {
        IEnumerable<MethodInfo> methods;
        try
        {
            methods = [.. assembly.GetTypes().Where(type => type is { IsInterface: false, BaseType: not null })
                .SelectMany(type => type.GetMethods(AllMembers | BindingFlags.DeclaredOnly))];
        }
        catch (ReflectionTypeLoadException)
        {
            // Loading the plugin's classes fails with a message of its own.
            return;
        }

        foreach (MethodInfo method in methods.Where(method => method.IsVirtual && !method.Attributes.HasFlag(MethodAttributes.NewSlot)
            && method.GetBaseDefinition().DeclaringType == method.DeclaringType))
        {
            if (BaseTypes(method.DeclaringType!).FirstOrDefault(type => type.Assembly.GetName().Name!.StartsWith(OwnAssemblies, StringComparison.Ordinal)
                && AssemblyLoadContext.GetLoadContext(type.Assembly) != _context) is { } extended)
            {
                _missing.Add($"{extended.FullName}.{Plain(method.Name)}");
            }
        }
    }

    private static IEnumerable<Type> BaseTypes(Type type)
    {
        for (Type? extended = type.BaseType; extended is not null; extended = extended.BaseType)
        {
            yield return extended;
        }
    }

    private static bool IsOpen(MemberInfo member, string? user) => member switch
    {
        Type type => type.IsVisible || type is { IsNestedFamily: true, DeclaringType.IsVisible: true } or { IsNestedFamORAssem: true, DeclaringType.IsVisible: true }
            || (!IsPrivate(type) && IsFriend(type.Assembly, user)),
        MethodBase method => method.IsPublic || method.IsFamily || method.IsFamilyOrAssembly || (!method.IsPrivate && IsFriend(method.Module.Assembly, user)),
        FieldInfo field => field.IsPublic || field.IsFamily || field.IsFamilyOrAssembly || (!field.IsPrivate && IsFriend(field.Module.Assembly, user)),
        _ => true,
    };

    private static bool IsPrivate(Type? type) => type is not null && (type.IsNestedPrivate || IsPrivate(type.DeclaringType));

    // ARES opens its internal members to the names a plugin's DLL has when its author wants them.
    private static bool IsFriend(Assembly ares, string? user) =>
        ares.GetCustomAttributes<InternalsVisibleToAttribute>().Any(friend => friend.AssemblyName == user);

    private static bool IsOwn(MetadataReader reader, TypeReferenceHandle type, HashSet<AssemblyReferenceHandle> own)
    {
        EntityHandle scope = type;
        while (scope.Kind == HandleKind.TypeReference)
        {
            scope = reader.GetTypeReference((TypeReferenceHandle)scope).ResolutionScope;
        }

        return scope.Kind == HandleKind.AssemblyReference && own.Contains((AssemblyReferenceHandle)scope);
    }

    // The type a member belongs to; for one of a generic type, the type without its arguments.
    private static TypeReferenceHandle? OwnerOf(MetadataReader reader, EntityHandle parent)
    {
        EntityHandle type = parent.Kind == HandleKind.TypeSpecification
            ? GenericTypeOf(reader.GetBlobReader(reader.GetTypeSpecification((TypeSpecificationHandle)parent).Signature))
            : parent;
        return type.Kind == HandleKind.TypeReference ? (TypeReferenceHandle)type : null;
    }

    private static EntityHandle GenericTypeOf(BlobReader signature)
    {
        if (signature.ReadSignatureTypeCode() != SignatureTypeCode.GenericTypeInstance)
        {
            return default;
        }

        // Whether it is a class or a struct.
        _ = signature.ReadCompressedInteger();
        return signature.ReadTypeHandle();
    }

    private static string NameOf(MetadataReader reader, TypeReferenceHandle handle, string? member = null)
    {
        TypeReference type = reader.GetTypeReference(handle);
        string name = reader.GetString(type.Name).Split('`')[0];
        if (type.ResolutionScope.Kind == HandleKind.TypeReference)
        {
            name = $"{NameOf(reader, (TypeReferenceHandle)type.ResolutionScope)}.{name}";
        }
        else if (!type.Namespace.IsNil)
        {
            name = $"{reader.GetString(type.Namespace)}.{name}";
        }

        return member switch
        {
            null => name,
            ".ctor" => $"the constructor of {name}",
            "<Clone>$" => $"\"with\" on {name}",
            _ => $"{name}.{Plain(member)}",
        };
    }

    // The name a property or event has in code.
    private static string Plain(string method) =>
        s_accessors.FirstOrDefault(accessor => method.StartsWith(accessor, StringComparison.Ordinal)) is { } prefix ? method[prefix.Length..] : method;
}
