using System.Globalization;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.Json;
using Ares.Common.Game.Plugins;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using Microsoft.CodeAnalysis.Text;

namespace Ares.Host;

/// <summary>
/// Makes the DLLs of plugins that come as source code, for Host and for the raids. Only a server with such a plugin may use this class: the
/// compiler is loaded with it.
/// </summary>
internal static class PluginCompiler
{
    // Of the errors in a plugin, how many the message has.
    private const int MostErrors = 10;

    // What ARES opens its internal members to.
    private const string HostName = "AresHostPlugin";
    private const string RaidName = "AresRaidPlugin";

    // A project of the .NET SDK has these on its own, so the same files compile with and without one.
    private const string Usings = """
        global using System;
        global using System.Collections.Generic;
        global using System.IO;
        global using System.Linq;
        global using System.Net.Http;
        global using System.Threading;
        global using System.Threading.Tasks;
        """;

    /// <summary>Compiles the source code of the plugins into DLLs in their folders, and changes their manifests to these.</summary>
    /// <param name="plugins">The copies of the plugins.</param>
    /// <param name="raid">The folder of ARES-Raid, or null when Host starts no raids. The halves for raids then stay as they are.</param>
    /// <returns>The plugins to run.</returns>
    /// <exception cref="PluginException">A plugin does not compile.</exception>
    public static InstalledPlugins Compile(InstalledPlugins plugins, string? raid)
    {
        if (raid is not null && !File.Exists(Path.Combine(raid, "Ares.Raid.World.dll")) && plugins.On.FirstOrDefault(plugin => PluginManifest.IsSource(plugin.Manifest.Raid)) is { } unusable)
        {
            throw new PluginException($"plugin {unusable.Manifest.Id}: its code for raids needs the DLLs of ARES-Raid, and {raid} has none. raid-executable must lie next to them.");
        }

        string own = AppContext.BaseDirectory;
        string[] loaded = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        try
        {
            // Raid has DLLs of its own, and takes the rest from the same .NET as Host. A server that brings its own .NET along has all of that
            // in its folder, on Windows with DLLs that are not of .NET.
            MetadataReference[] forHost = References(loaded);
            MetadataReference[] forRaid = raid is null ? []
                : References(Directory.EnumerateFiles(raid, "*.dll").Where(IsOfDotNet).Concat(loaded.Where(file => !file.StartsWith(own, StringComparison.Ordinal)))
                    .DistinctBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase));
            return plugins with { On = [.. plugins.On.Select(plugin => plugin.Manifest.HasSource ? Compile(plugin, forHost, forRaid) : plugin)] };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new PluginException($"Cannot compile the plugins: {error.Message}", error);
        }

        static MetadataReference[] References(IEnumerable<string> files) => [.. files.Select(file => MetadataReference.CreateFromFile(file))];

        static bool IsOfDotNet(string dll)
        {
            try
            {
                using PEReader file = new(File.OpenRead(dll));
                return file.HasMetadata;
            }
            catch (BadImageFormatException)
            {
                return false;
            }
        }
    }

    private static InstalledPlugin Compile(InstalledPlugin plugin, MetadataReference[] forHost, MetadataReference[] forRaid)
    {
        PluginManifest manifest = plugin.Manifest;
        if (PluginManifest.IsSource(manifest.Host))
        {
            manifest = manifest with { Host = Compile(plugin, manifest.Host, HostName, forHost) };
        }

        if (PluginManifest.IsSource(manifest.Raid) && forRaid.Length > 0)
        {
            manifest = manifest with { Raid = Compile(plugin, manifest.Raid, RaidName, forRaid) };
        }

        File.WriteAllText(Path.Combine(plugin.Directory, PluginManifest.FileName), JsonSerializer.Serialize(manifest));
        return plugin with { Manifest = manifest };
    }

    // Compiles one half and returns the name of its DLL.
    private static string Compile(InstalledPlugin plugin, string half, string name, MetadataReference[] references)
    {
        // The C# of the .NET that ARES is made for.
        CSharpParseOptions language = new(LanguageVersion.CSharp14);
        CSharpCompilationOptions options = new(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release, nullableContextOptions: NullableContextOptions.Enable);
        CSharpCompilation code = CSharpCompilation.Create(name, [CSharpSyntaxTree.ParseText(SourceText.From(Usings, Encoding.UTF8), language), .. Files(plugin, half).Select(Read)], references, options);
        string dll = name + ".dll";
        EmitResult result;
        using (FileStream file = File.Create(Path.Combine(plugin.Directory, dll)))
        {
            result = code.Emit(file, options: new EmitOptions(debugInformationFormat: DebugInformationFormat.Embedded));
        }

        if (result.Success)
        {
            return dll;
        }

        string[] errors = [.. result.Diagnostics.Where(problem => problem.Severity == DiagnosticSeverity.Error)
            .OrderBy(problem => problem.Location.SourceTree?.FilePath, StringComparer.Ordinal).ThenBy(problem => problem.Location.SourceSpan.Start).Select(Describe)];
        throw new PluginException($"plugin {plugin.Manifest.Id}: its code does not compile with this version of ARES:\n  " + string.Join("\n  ", errors.Take(MostErrors))
            + (errors.Length > MostErrors ? $"\n  and {errors.Length - MostErrors} more" : ""));

        SyntaxTree Read(string file)
        {
            // The path is what errors and exceptions name.
            using FileStream stream = File.OpenRead(file);
            return CSharpSyntaxTree.ParseText(SourceText.From(stream, Encoding.UTF8), language, Path.GetRelativePath(plugin.Directory, file).Replace('\\', '/'));
        }
    }

    // The source files of one half: the file or folder the manifest names, and what is right in the plugin's folder and neither half's own.
    private static IEnumerable<string> Files(InstalledPlugin plugin, string half)
    {
        string path = Path.Combine(plugin.Directory, half);
        const string Pattern = "*" + PluginManifest.SourceExtension;
        IEnumerable<string> own = File.Exists(path) ? [path]
            // A project somebody works on has generated files in these two.
            : Directory.EnumerateFiles(path, Pattern, SearchOption.AllDirectories).Where(file => Path.GetRelativePath(path, file).Split('/', '\\')[0] is not ("bin" or "obj"));
        IEnumerable<string> shared = Directory.EnumerateFiles(plugin.Directory, Pattern)
            .Where(file => Path.GetFileName(file) != plugin.Manifest.Host && Path.GetFileName(file) != plugin.Manifest.Raid);
        return own.Concat(shared).Order(StringComparer.Ordinal);
    }

    private static string Describe(Diagnostic problem)
    {
        FileLinePositionSpan place = problem.Location.GetLineSpan();
        string where = place.IsValid && place.Path.Length > 0 ? $"{place.Path}({place.StartLinePosition.Line + 1},{place.StartLinePosition.Character + 1}): " : "";
        return $"{where}{problem.Id}: {problem.GetMessage(CultureInfo.InvariantCulture)}";
    }
}
