using System.Reflection;

namespace Ares.Common;

/// <summary>The ARES release version: <c>YYYYMMDDNN</c> (see <c>Directory.Build.props</c>), or <c>dev</c> for a build that is no release.</summary>
public static class AresVersion
{
    private const string Unknown = "unknown";

    /// <summary>This build's version.</summary>
    public static string Current { get; } =
        typeof(AresVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? Unknown;

    /// <summary>The commit the running program was built from.</summary>
    /// <seealso cref="CommitOf"/>
    public static string Commit { get; } = CommitOf(Assembly.GetEntryAssembly());

    /// <summary>
    /// The commit a program was built from with its date, such as <c>9e6c9f4f5 of 2027-01-01</c>, from <c>Directory.Build.targets</c>.
    /// Many builds share a version, since that only changes with a release.
    /// </summary>
    /// <param name="program">One of the programs of ARES.</param>
    /// <returns>The commit; <c>unknown</c> for a build without Git, such as one of downloaded sources.</returns>
    public static string CommitOf(Assembly? program) =>
        program?.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(static entry => entry.Key == "AresCommit")?.Value ?? Unknown;
}
