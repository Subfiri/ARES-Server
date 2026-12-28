using System.Reflection;

namespace Ares.Common.Tests;

/// <summary>
/// Checks the compiled assemblies of the Common component only reference what its boundary allows.
/// The build already rejects disallowed project/package references; this also catches
/// framework assemblies (e.g. hosting or logging) that a boundary excludes.
/// </summary>
public sealed class ArchitectureTests
{
    private static readonly string[] s_expected = ["Ares.Common", "Ares.Common.Control", "Ares.Common.Control.Server", "Ares.Common.Game", "Ares.Common.GameData", "Ares.Common.Ipfs", "Ares.Common.Maps"];
    private static readonly string[] s_allowedPrefixes = ["System", "netstandard", "mscorlib", "Microsoft.Extensions.", "Microsoft.AspNetCore.", "Ares.Structs.", "Ares.Common"];

    // Only the project that fetches archive keys may use the libp2p packages.
    private static readonly string[] s_ipfsPrefixes = [.. s_allowedPrefixes, "Nethermind.Libp2p.", "Nethermind.Multiformats."];

    public static TheoryData<string> Assemblies => new(s_expected);

    [Theory]
    [MemberData(nameof(Assemblies))]
    public void Assembly_references_stay_inside_the_boundary(string name)
    {
        string[] allowedPrefixes = name == "Ares.Common.Ipfs" ? s_ipfsPrefixes : s_allowedPrefixes;
        AssemblyName[] references = Assembly.LoadFrom(PathOf(name)).GetReferencedAssemblies();
        string[] outside =
        [
            .. references
                .Select(reference => reference.Name ?? "")
                .Where(reference => !allowedPrefixes.Any(prefix => reference.StartsWith(prefix, StringComparison.Ordinal))),
        ];
        Assert.True(outside.Length == 0, $"{name} references assemblies outside the Common component's boundary: {string.Join(", ", outside)}");
    }

    private static string PathOf(string name) => Path.Combine(AppContext.BaseDirectory, name + ".dll");
}
