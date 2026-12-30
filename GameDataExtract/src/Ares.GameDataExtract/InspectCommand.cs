using System.Text.Json;
using System.Text.Json.Serialization;
using Ares.Common.Archives;
using Ares.Common.CommandLine;
using Ares.Common.Ipfs;
using Ares.GameDataExtract.Archives;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.GameDataExtract.Scripts;
using Ares.GameDataExtract.World;
using Ares.Structs.Core;
using Ares.Structs.Core.Assets;

namespace Ares.GameDataExtract;

internal static class InspectCommand
{
    public const string ListName = "list";
    public const string InspectName = "inspect";

    // Some of the game's numbers are infinite, which JSON has no number for: they are written as text.
    private static readonly JsonSerializerOptions s_json = new() { WriteIndented = true, NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals };
    private static readonly HashSet<string> s_listFlags = ["help"];
    private static readonly HashSet<string> s_inspectFlags = ["help", "props", "raw-names"];

    public static int RunList(string[] args, TextWriter output, TextWriter error)
    {
        string game;
        string keysSrc;
        string? tocKeyFile;
        string containsArg;
        string? outFile;
        try
        {
            CommandLineArguments parsed = CommandLineArguments.Parse(args, s_listFlags);
            if (parsed.HelpRequested)
            {
                output.WriteLine(ExtractCommand.Usage);
                return ExtractCommand.Success;
            }

            game = Required(parsed, "game");
            keysSrc = Required(parsed, "keys");
            tocKeyFile = Optional(parsed, "toc-key");
            containsArg = parsed.GetString("contains") ?? "";
            outFile = Optional(parsed, "out");
            parsed.RejectUnknown();
        }
        catch (CommandLineException failure)
        {
            error.WriteLine(ExtractCommand.Usage);
            error.WriteLine($"ARES-GameDataExtract: error: {failure.Message}");
            return ExtractCommand.UsageError;
        }

        string gameDir = Path.GetFullPath(game);
        if (!ValidatePaths(gameDir, outFile, error))
        {
            return ExtractCommand.UsageError;
        }

        string[] terms = containsArg.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (!TryOpen(gameDir, keysSrc, tocKeyFile, error, out GameArchive? archive, out int exitCode) || archive is null)
        {
            return exitCode;
        }

        try
        {
            using (archive)
            {
                Dictionary<string, List<string>> matches = new(StringComparer.Ordinal);
                foreach (string term in terms)
                {
                    matches[term] =
                    [
                        .. archive.PackagePaths
                            .Where(p => p.Contains(term, StringComparison.OrdinalIgnoreCase))
                            .Order(StringComparer.Ordinal),
                    ];
                }

                string json = JsonSerializer.Serialize(new
                {
                    packageCount = archive.PackageCount,
                    listedCount = archive.PackagePaths.Count,
                    matches,
                }, s_json);
                WriteOut(json, outFile, output);
            }

            return ExtractCommand.Success;
        }
        catch (Exception failure) when (failure is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            error.WriteLine($"ARES-GameDataExtract: error: cannot read the game's archives or write the output: {failure.Message}");
            return ExtractCommand.ReadError;
        }
    }

    public static int RunInspect(string[] args, TextWriter output, TextWriter error)
    {
        string game;
        string keysSrc;
        string? tocKeyFile;
        string pkgsArg;
        string? outFile;
        bool readProps;
        bool rawNames;
        try
        {
            CommandLineArguments parsed = CommandLineArguments.Parse(args, s_inspectFlags);
            if (parsed.HelpRequested)
            {
                output.WriteLine(ExtractCommand.Usage);
                return ExtractCommand.Success;
            }

            game = Required(parsed, "game");
            keysSrc = Required(parsed, "keys");
            tocKeyFile = Optional(parsed, "toc-key");
            pkgsArg = Required(parsed, "packages");
            outFile = Optional(parsed, "out");
            readProps = parsed.Has("props");
            rawNames = parsed.Has("raw-names");
            parsed.RejectUnknown();
        }
        catch (CommandLineException failure)
        {
            error.WriteLine(ExtractCommand.Usage);
            error.WriteLine($"ARES-GameDataExtract: error: {failure.Message}");
            return ExtractCommand.UsageError;
        }

        string gameDir = Path.GetFullPath(game);
        if (!ValidatePaths(gameDir, outFile, error))
        {
            return ExtractCommand.UsageError;
        }

        string[] pkgPaths = pkgsArg.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (!TryOpen(gameDir, keysSrc, tocKeyFile, error, out GameArchive? archive, out int exitCode) || archive is null)
        {
            return exitCode;
        }

        try
        {
            using (archive)
            {
                PackageCache cache = PackageCache.FromArchive(archive);
                MapRuleSources sources = new(cache, ScriptLayouts.Current);

                List<object> results = [];
                foreach (string path in pkgPaths)
                {
                    CookedPackage? pkg = cache.Load(path);
                    if (pkg is null)
                    {
                        results.Add(new { path, found = false });
                        continue;
                    }

                    List<object> exports = [];
                    foreach (ZenExport exp in pkg.Exports)
                    {
                        string? classPath = archive.ResolveObjectPath(pkg.Header, exp.Class);
                        string? superPath = archive.ResolveObjectPath(pkg.Header, exp.Super);
                        string? templatePath = archive.ResolveObjectPath(pkg.Header, exp.Template);
                        string? outerPath = exp.Outer.Kind == PackageObjectKind.Null ? null : archive.ResolveObjectPath(pkg.Header, exp.Outer);

                        object? declaredMembers = null;
                        if (exp.Class.Kind == PackageObjectKind.ScriptImport && classPath is not null && classPath.Contains("BlueprintGeneratedClass"))
                        {
                            try
                            {
                                IReadOnlyList<PropertyField> members = BlueprintClassReader.DeclaredMembers(pkg, exp, _ => null);
                                declaredMembers = members.Select(m => new { m.Name, type = m.Type.ToString() }).ToArray();
                            }
                            catch (Exception ex)
                            {
                                declaredMembers = new { error = ex.Message };
                            }
                        }

                        object? props = null;
                        bool? propsComplete = null;
                        string? propError = null;
                        if (readProps && exp.SerialSize > 0)
                        {
                            try
                            {
                                ExportRef eref = new(pkg, exp);
                                StructSchema schema = sources.SchemaFor(eref);
                                PropertyBag bag = PropertyReader.ReadPrefix(pkg, CookedPackage.StartOf(exp), schema, out bool complete);
                                props = FormatBag(bag, pkg, cache);
                                propsComplete = complete;
                            }
                            catch (Exception ex)
                            {
                                propError = ex.Message;
                            }
                        }

                        exports.Add(new
                        {
                            index = exp.Index,
                            name = exp.Name,
                            exportPath = pkg.Header.ExportPath(exp.Index),
                            @class = classPath,
                            super = superPath,
                            template = templatePath,
                            outer = outerPath,
                            serialSize = exp.SerialSize,
                            declaredMembers,
                            properties = props,
                            propertiesComplete = propsComplete,
                            propertyError = propError,
                        });
                    }

                    results.Add(new
                    {
                        path,
                        found = true,
                        packageName = pkg.Name,
                        importedPackages = pkg.Header.ImportedPackageNames,
                        names = rawNames ? pkg.Header.Names.ToArray() : null,
                        exportCount = pkg.Exports.Count,
                        exports,
                    });
                }

                string json = JsonSerializer.Serialize(results, s_json);
                WriteOut(json, outFile, output);
            }

            return ExtractCommand.Success;
        }
        catch (Exception failure) when (failure is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            error.WriteLine($"ARES-GameDataExtract: error: cannot read the game's archives or write the output: {failure.Message}");
            return ExtractCommand.ReadError;
        }
    }

    private static bool ValidatePaths(string gameDir, string? outFile, TextWriter error)
    {
        if (!Directory.Exists(gameDir))
        {
            error.WriteLine($"ARES-GameDataExtract: error: game folder not found: {gameDir}");
            return false;
        }

        if (outFile is null)
        {
            return true;
        }

        string fullOut = Path.GetFullPath(outFile);
        if (!ExtractCommand.IsInside(fullOut, gameDir))
        {
            return true;
        }

        error.WriteLine($"ARES-GameDataExtract: error: the output path {fullOut} is inside the game folder");
        return false;
    }

    /// <summary>What <c>inspect</c> prints for one property value.</summary>
    /// <param name="value">The value.</param>
    /// <param name="package">The package it is from.</param>
    /// <param name="cache">The packages its references are looked up in.</param>
    /// <returns>The JSON.</returns>
    internal static string Json(object? value, CookedPackage package, PackageCache cache) => JsonSerializer.Serialize(FormatValue(value, package, cache, 0), s_json);

    private static Dictionary<string, object?> FormatBag(PropertyBag bag, CookedPackage pkg, PackageCache cache)
    {
        Dictionary<string, object?> dict = new(StringComparer.Ordinal);
        foreach (string name in bag.Names)
        {
            object raw = bag.Get<object>(name);
            dict[name] = FormatValue(raw, pkg, cache, 0);
        }

        return dict;
    }

    private static object? FormatValue(object? val, CookedPackage pkg, PackageCache cache, int depth)
    {
        if (val is null || depth > 5)
        {
            return val?.ToString();
        }

        return val switch
        {
            bool or byte or sbyte or short or ushort or int or uint or long or ulong or float or double or string or double[] or float[] or uint[] => val,
            PropertyBag sub => FormatBag(sub, pkg, cache),
            ObjectReference oref => new { refVal = oref.Value, resolved = ResolveRef(pkg, cache, oref.Value) },
            SoftObjectPath sop => sop.Path,
            TextValue { History: TextHistory.StringTableEntry } entry => new { table = entry.Namespace, key = entry.Key },
            TextValue tv => tv.Source,
            byte[] bytes => $"<bytes:{bytes.Length}>",
            object[] arr => arr.Select(x => FormatValue(x, pkg, cache, depth + 1)).ToArray(),
            KeyValuePair<object, object>[] map => map.Select(kv => new { k = FormatValue(kv.Key, pkg, cache, depth + 1), v = FormatValue(kv.Value, pkg, cache, depth + 1) }).ToArray(),
            _ => val.ToString(),
        };
    }

    private static string? ResolveRef(CookedPackage pkg, PackageCache cache, int index)
    {
        try
        {
            switch (index)
            {
                case 0:
                    return null;
                case > 0:
                {
                    int expIdx = index - 1;
                    return expIdx < pkg.Exports.Count ? pkg.Header.ExportPath(expIdx) : $"export:{expIdx}";
                }
            }

            int impIdx = -index - 1;
            if (impIdx >= pkg.Header.Imports.Count)
            {
                return $"import:{impIdx}";
            }

            PackageObjectIndex objIdx = pkg.Header.Imports[impIdx];
            if (objIdx.Kind == PackageObjectKind.ScriptImport)
            {
                return cache.ScriptPath(objIdx);
            }

            ExportRef? target = cache.Resolve(pkg, objIdx);
            return target?.Path;
        }
        catch (Exception ex)
        {
            return $"<unresolved:{ex.Message}>";
        }
    }

    private static bool TryOpen(string gameDir, string keysSrc, string? tocKeyFile, TextWriter error, out GameArchive? archive, out int exitCode)
    {
        archive = null;
        exitCode = ExtractCommand.UsageError;

        IReadOnlyList<string> sources = [.. ArchiveKeysLoader.SplitSources(keysSrc).Select(s => ArchiveKeysLoader.IsRemote(s) ? s : Path.GetFullPath(s))];
        LoadedArchiveKeys loaded;
        try
        {
            loaded = ArchiveKeysLoader.Load(sources, GameBuild.ArchiveKeysSha256, requireTocKey: tocKeyFile is null, ArchiveKeysLoader.DefaultCacheFile(GameBuild.SteamBuildId));
        }
        catch (ArchiveKeysException failure)
        {
            error.WriteLine($"ARES-GameDataExtract: error: archive keys for game build {GameBuild.GameDataBuildId}: {failure.Message}");
            return false;
        }

        TocKey? tocKey = ReadTocKey(tocKeyFile, loaded.Keys, error);
        if (tocKey is null)
        {
            return false;
        }

        try
        {
            archive = GameArchive.Open(gameDir, loaded.Keys, tocKey);
            exitCode = ExtractCommand.Success;
            return true;
        }
        catch (WrongTocKeyException)
        {
            string source = tocKeyFile is null ? $"the toc-key of {loaded.Source}" : $"TOC key file {Path.GetFullPath(tocKeyFile)}";
            error.WriteLine($"ARES-GameDataExtract: error: {source}: the key does not decrypt the game's .utoc files (wrong key, or a key for another game build)");
            return false;
        }
        catch (DirectoryNotFoundException failure)
        {
            error.WriteLine($"ARES-GameDataExtract: error: {failure.Message}. Is {gameDir} the game folder?");
            return false;
        }
        catch (Exception failure) when (failure is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            error.WriteLine($"ARES-GameDataExtract: error: cannot read the game's archives: {failure.Message}");
            exitCode = ExtractCommand.ReadError;
            return false;
        }
    }

    private static TocKey? ReadTocKey(string? tocKeyFile, ArchiveKeys keys, TextWriter error)
    {
        if (tocKeyFile is null)
        {
            if (keys.TocKey is { } bytes)
            {
                return TocKey.FromBytes(bytes);
            }

            error.WriteLine("ARES-GameDataExtract: error: the archive keys have no toc-key line; add one or pass --toc-key");
            return null;
        }

        string fullPath = Path.GetFullPath(tocKeyFile);
        if (!File.Exists(fullPath))
        {
            error.WriteLine($"ARES-GameDataExtract: error: TOC key file not found: {fullPath}");
            return null;
        }

        try
        {
            return TocKey.Parse(File.ReadAllText(fullPath));
        }
        catch (Exception failure) when (failure is IOException or FormatException or UnauthorizedAccessException)
        {
            error.WriteLine($"ARES-GameDataExtract: error: TOC key file {fullPath}: {failure.Message}");
            return null;
        }
    }

    private static void WriteOut(string json, string? outFile, TextWriter output)
    {
        if (!string.IsNullOrEmpty(outFile))
        {
            string fullOut = Path.GetFullPath(outFile);
            string? dir = Path.GetDirectoryName(fullOut);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            File.WriteAllText(fullOut, json);
            output.WriteLine($"Wrote {fullOut} ({json.Length} chars)");
        }
        else
        {
            output.WriteLine(json);
        }
    }

    private static string Required(CommandLineArguments arguments, string name) =>
        arguments.GetString(name) is { Length: > 0 } value ? value : throw new CommandLineException($"--{name} is required");

    private static string? Optional(CommandLineArguments arguments, string name) =>
        arguments.GetString(name) is { Length: > 0 } value ? value : null;
}
