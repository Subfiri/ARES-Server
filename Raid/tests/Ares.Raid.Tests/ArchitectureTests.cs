using System.Reflection;

namespace Ares.Raid.Tests;

/// <summary>
/// Checks the compiled assemblies of the Raid component only reference what its boundary allows.
/// The build already rejects disallowed project/package references; this also catches
/// framework assemblies (e.g. hosting or logging) that a boundary excludes.
/// </summary>
public sealed class ArchitectureTests
{
    private static readonly string[] s_expected = ["Ares.Raid.Transport", "Ares.Raid.World", "ARES-Raid"];

    // 0Harmony is Harmony, which plugins change methods of ARES with.
    private static readonly string[] s_allowedPrefixes = ["System", "netstandard", "mscorlib", "Microsoft.", "Ares.Structs.", "Ares.Common", "Ares.Raid", "ARES-Raid", "0Harmony"];

    public static TheoryData<string> Assemblies => new(s_expected);

    [Theory]
    [MemberData(nameof(Assemblies))]
    public void Assembly_references_stay_inside_the_boundary(string name)
    {
        AssemblyName[] references = Assembly.LoadFrom(PathOf(name)).GetReferencedAssemblies();
        string[] outside =
        [
            .. references
                .Select(reference => reference.Name ?? "")
                .Where(reference => !s_allowedPrefixes.Any(prefix => reference.StartsWith(prefix, StringComparison.Ordinal))),
        ];
        Assert.True(outside.Length == 0, $"{name} references assemblies outside the Raid component's boundary: {string.Join(", ", outside)}");
    }

    private static string PathOf(string name) => Path.Combine(AppContext.BaseDirectory, name + ".dll");
}
