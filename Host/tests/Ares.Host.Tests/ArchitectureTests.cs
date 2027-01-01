using System.Reflection;
using Ares.Common;

namespace Ares.Host.Tests;

/// <summary>
/// Checks the compiled assemblies of the Host component only reference what its boundary allows.
/// The build already rejects disallowed project/package references; this also catches
/// framework assemblies (e.g. hosting or logging) that a boundary excludes.
/// </summary>
public sealed class ArchitectureTests
{
    private static readonly string[] s_expected = ["Ares.Host.Services", "ARES-Host"];
    private static readonly string[] s_allowedPrefixes = ["System", "netstandard", "mscorlib", "Microsoft.", "Ares.Structs.", "Ares.Common", "Ares.Host", "ARES-Host", "MongoDB.", "BouncyCastle."];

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
        Assert.True(outside.Length == 0, $"{name} references assemblies outside the Host component's boundary: {string.Join(", ", outside)}");
    }

    // A build of downloaded sources, without Git, has none.
    [Fact]
    public void Host_knows_the_commit_it_was_built_from()
    {
        Assert.Matches("^(?:[0-9a-f]{9,40} of 20[0-9]{2}-[0-9]{2}-[0-9]{2}|unknown)$", AresVersion.CommitOf(Assembly.LoadFrom(PathOf("ARES-Host"))));
        Assert.Equal("unknown", AresVersion.CommitOf(typeof(ArchitectureTests).Assembly));
    }

    private static string PathOf(string name) => Path.Combine(AppContext.BaseDirectory, name + ".dll");
}
