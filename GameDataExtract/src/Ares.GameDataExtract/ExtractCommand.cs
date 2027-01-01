using System.Diagnostics;
using System.Globalization;
using Ares.Common;
using Ares.Common.Archives;
using Ares.Common.CommandLine;
using Ares.Common.GameData;
using Ares.Common.Ipfs;
using Ares.GameDataExtract.Archives;
using Ares.GameDataExtract.Output;
using Ares.GameDataExtract.Profiles;
using Ares.GameDataExtract.Registry;
using Ares.GameDataExtract.Scripts;
using Ares.GameDataExtract.World;
using Ares.Structs.Core;
using Ares.Structs.Game;
using Ares.Structs.Game.Collision;

namespace Ares.GameDataExtract;

/// <summary>
/// <c>ARES-GameDataExtract extract</c>: reads the installed game read-only and writes the game data into the output
/// folder (created when missing, never inside the game folder): each raid map's files and tables (see
/// <see cref="MapExtraction"/>) under <c>maps/&lt;map&gt;/</c>, the global tables (see <see cref="GlobalExtraction"/>), then
/// <c>manifest.json</c> (layout in <see cref="GameDataFiles"/>). A map that cannot be read is reported and left out; the
/// others are written. Each file replaces an earlier one only once complete. Prints what was written and which components
/// could not be decoded.
/// </summary>
internal sealed class ExtractCommand
{
    /// <summary>The command name.</summary>
    public const string Name = "extract";

    /// <summary>Exit code of a successful run.</summary>
    public const int Success = 0;

    /// <summary>Exit code when the game's files cannot be read with the given keys, or no map could be read.</summary>
    public const int ReadError = 1;

    /// <summary>Exit code of invalid usage, a missing game folder or an unusable or wrong keys file.</summary>
    public const int UsageError = 2;

    /// <summary>Exit code when the game data was written without some of the maps, which could not be read.</summary>
    public const int MapsMissing = 3;

    /// <summary>Command-line help.</summary>
    public static readonly string Usage = $"""
        Usage:
          ARES-GameDataExtract extract --game <dir> --keys <list> [--toc-key <file>] [--maps <list>]
                                       [--older-game <dir> --older-keys <file>] --out <dir>
          ARES-GameDataExtract list --game <dir> --keys <list> [--toc-key <file>] [--contains <terms>] [--out <file>]
          ARES-GameDataExtract inspect --game <dir> --keys <list> [--toc-key <file>] --packages <paths> [--props] [--raw-names] [--out <file>]

        Reads an installed game (never changing its files) and writes the game data ARES loads:
        manifest.json, the global tables and the map files under maps/<map>/.
        Run it again after every game update.
        Use `list` to search package paths and `inspect` to dump exports/properties of specific packages.

          --game <dir>       Game folder, the one holding {GameBuild.ProjectName}/
          --keys <list>      Archive keys, the same sources as ARES-Host's archive-keys-file: keys files,
                             http(s):// URLs or ipfs://<cid>, comma-separated; the first usable one wins.
                             Keys from the network are cached per game build. Without --toc-key the
                             keys need a toc-key line.
          --toc-key <file>   TOC key file: the key of the game's .utoc files as 64 hex digits
                             (optional 0x prefix; whitespace and # comments are ignored); it takes
                             precedence over the keys' toc-key line
          --maps <list>      World names of the maps to extract, comma-separated (default: every map).
                             The game data then holds only these. Maps:
                             {string.Join(", ", GameNames.Maps.Extracted.Take(4))},
                             {string.Join(", ", GameNames.Maps.Extracted.Skip(4))}
          --older-game <dir> Folder of an older copy of the game that still holds how ARCs learned to walk,
                             which game build {GameBuild.GameDataBuildId} no longer does (default: none, and those ARCs
                             walk the way ARES computes)
          --older-keys <file> Keys file of that older game build, with its toc-key line
          --out <dir>        Folder for the game data (created when missing; not inside the game folder)
          --help             Show this help
          --version          Show the ARES and game build versions

        Exit codes: {Success} success, {ReadError} the game's files could not be read, {UsageError} invalid usage or inputs,
        {MapsMissing} written without the maps that could not be read.
        """;

    private static readonly HashSet<string> s_flags = ["help"];

    private string? _keysSource;

    private ExtractCommand(string gameDirectory, IReadOnlyList<string> keySources, string? tocKeyFile, IReadOnlyList<string> maps, OlderGame? older, string outputDirectory)
    {
        Older = older;
        GameDirectory = gameDirectory;
        KeySources = keySources;
        TocKeyFile = tocKeyFile;
        Maps = maps;
        OutputDirectory = outputDirectory;
    }

    private string GameDirectory { get; }

    private IReadOnlyList<string> KeySources { get; }

    private string? TocKeyFile { get; }

    private IReadOnlyList<string> Maps { get; }

    private OlderGame? Older { get; }

    private string OutputDirectory { get; }

    /// <summary>Parses the options after the command name.</summary>
    /// <exception cref="HelpRequestedException">--help was given.</exception>
    /// <exception cref="CommandLineException">An option is missing, unknown, repeated or invalid.</exception>
    public static ExtractCommand Parse(IReadOnlyList<string> args)
    {
        CommandLineArguments arguments = CommandLineArguments.Parse(args, s_flags);
        if (arguments.HelpRequested)
        {
            throw new HelpRequestedException();
        }

        string game = Required(arguments, "game");
        string keys = Required(arguments, "keys");
        string? tocKey = arguments.GetString("toc-key") is { Length: > 0 } value ? value : null;
        IReadOnlyList<string> maps = arguments.GetString("maps") is { Length: > 0 } list ? MapList(list) : GameNames.Maps.Extracted;
        OlderGame? older = arguments.GetString("older-game") is { Length: > 0 } olderGame
            ? new OlderGame(Path.GetFullPath(olderGame), Path.GetFullPath(Required(arguments, "older-keys")))
            : null;
        string output = Required(arguments, "out");
        arguments.RejectUnknown();
        IReadOnlyList<string> keySources = [.. ArchiveKeysLoader.SplitSources(keys).Select(source => ArchiveKeysLoader.IsRemote(source) ? source : Path.GetFullPath(source))];
        return new ExtractCommand(Path.GetFullPath(game), keySources, tocKey is null ? null : Path.GetFullPath(tocKey), maps, older, Path.GetFullPath(output));
    }

    /// <summary>Runs the command and returns its exit code.</summary>
    public int Run(TextWriter output, TextWriter error)
    {
        if (!Directory.Exists(GameDirectory))
        {
            error.WriteLine($"ARES-GameDataExtract: error: game folder not found: {GameDirectory}");
            return UsageError;
        }

        if (Older is not null && !Directory.Exists(Older.Directory))
        {
            error.WriteLine($"ARES-GameDataExtract: error: folder of the older game not found: {Older.Directory}");
            return UsageError;
        }

        if (ReadKeys(error) is not { } keys || ReadTocKey(error, keys) is not { } tocKey)
        {
            return UsageError;
        }

        return Run(keys, tocKey, output, error);
    }

    /// <summary>Runs the command with the keys already read and returns its exit code.</summary>
    /// <param name="keys">The archive keys.</param>
    /// <param name="tocKey">The TOC key.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <param name="gameAssetTables">
    /// Whether to extract the item tables and the map gameplay tables; tests with a synthetic game leave them out, since
    /// they need the game's whole item catalogue and its gameplay assets (game mode, rounds, lighting, extraction).
    /// </param>
    /// <param name="layouts">The script layouts cooked blocks are read by; <see cref="ScriptLayouts.Current"/> by default.</param>
    internal int Run(ArchiveKeys keys, TocKey tocKey, TextWriter output, TextWriter error, bool gameAssetTables = true, ScriptLayouts? layouts = null)
    {
        layouts ??= ScriptLayouts.Current;
        if (IsInside(OutputDirectory, GameDirectory) || (Older is not null && IsInside(OutputDirectory, Older.Directory)))
        {
            error.WriteLine($"ARES-GameDataExtract: error: the output folder {OutputDirectory} is inside the game folder");
            return UsageError;
        }

        Stopwatch watch = Stopwatch.StartNew();
        try
        {
            Older?.Check();
            using GameArchive archive = GameArchive.Open(GameDirectory, keys, tocKey);
            CollisionProfiles profiles;
            IReadOnlyList<string> gameplayTags;
            IReadOnlyDictionary<string, string> scenarios;
            AssetRegistry registry;

            // The collision config pak is the main pak: it also holds the gameplay tags, the game settings and the asset registry.
            using (PakFile configPak = PakFile.Open(Path.Combine(GameDirectory, CollisionProfileConfig.ConfigPak), keys))
            {
                profiles = CollisionProfiles.Load(configPak);
                gameplayTags = GameplayTagReader.Read(configPak);
                scenarios = gameAssetTables ? RaidMapReader.Scenarios(configPak) : new Dictionary<string, string>();
                registry = AssetRegistry.Load(configPak);
            }

            using GameDataWriter writer = new(OutputDirectory);
            List<MapContribution> maps = [];
            foreach (string name in Maps)
            {
                if (ReadMap(archive, profiles, layouts, name, gameAssetTables, error) is not { } map)
                {
                    continue;
                }

                map.Write(writer);
                map.Describe(output);
                maps.Add(map.Contribution);
            }

            if (maps.Count == 0)
            {
                return ReadError;
            }

            GlobalExtraction global = GlobalExtraction.Read(archive, registry, profiles, layouts, gameplayTags, maps, scenarios, gameAssetTables);
            global.Write(writer);
            global.Describe(output);
            UnresolvedReferencesReport unresolved = new();
            unresolved.WriteSummary(output);
            if (Older is not null)
            {
                Older.WriteWalks(global.ArcWalkers, writer, output);
            }
            else if (gameAssetTables)
            {
                OlderGame.Write([], writer);
            }

            string manifest = writer.WriteManifest(GameBuild.GameDataBuildId, AresVersion.Current);
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"Wrote {maps.Count} of {Maps.Count} maps, the global tables and {manifest} ({writer.TotalBytes / (1024.0 * 1024.0):F1} MB) in {watch.Elapsed.TotalSeconds:F1} s"));
            output.Write(writer.FormatSummaryManifest(GameBuild.GameDataBuildId, AresVersion.Current));
            return maps.Count == Maps.Count ? Success : MapsMissing;
        }
        catch (WrongTocKeyException)
        {
            string source = TocKeyFile is null ? $"the toc-key of {_keysSource ?? "the archive keys"}" : $"TOC key file {TocKeyFile}";
            error.WriteLine($"ARES-GameDataExtract: error: {source}: the key does not decrypt the game's .utoc files (wrong key, or a key for another game build)");
            return UsageError;
        }
        catch (OlderGameException failure)
        {
            error.WriteLine($"ARES-GameDataExtract: error: older game: {failure.Message}");
            return UsageError;
        }
        catch (DirectoryNotFoundException failure)
        {
            error.WriteLine($"ARES-GameDataExtract: error: {failure.Message}. Is {GameDirectory} the game folder?");
            return UsageError;
        }
        catch (Exception failure) when (failure is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            error.WriteLine($"ARES-GameDataExtract: error: cannot read the game's archives or write the game data: {failure.Message}");
            return ReadError;
        }
    }

    /// <summary>Reads a map, or reports why it cannot be read and returns null: the other maps do not need it.</summary>
    private static MapExtraction? ReadMap(GameArchive archive, CollisionProfiles profiles, ScriptLayouts layouts, string name, bool gameAssetTables, TextWriter error)
    {
        try
        {
            return MapExtraction.Read(archive, profiles, layouts, name, gameAssetTables);
        }
        catch (Exception failure) when (failure is InvalidDataException or EndOfStreamException or InvalidOperationException or ArgumentException or OverflowException)
        {
            // Data the readers did not expect also shows as an offset, count or lookup that makes no sense.
            error.WriteLine($"ARES-GameDataExtract: error: map {name} is left out, it cannot be read: {failure.Message}");
            return null;
        }
    }

    /// <summary>The maps of a comma-separated list, in the order of <see cref="GameNames.Maps.Extracted"/>.</summary>
    /// <exception cref="CommandLineException">The list names no map, or one that is not extracted.</exception>
    private static IReadOnlyList<string> MapList(string list)
    {
        string[] names = list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string? unknown = Array.Find(names, name => !GameNames.Maps.Extracted.Contains(name));
        return unknown is null && names.Length > 0
            ? [.. GameNames.Maps.Extracted.Where(names.Contains)]
            : throw new CommandLineException($"--maps: {(unknown is null ? "no map given" : $"unknown map {unknown}")}; maps: {string.Join(", ", GameNames.Maps.Extracted)}");
    }

    /// <summary>Whether <paramref name="directory"/> is <paramref name="parent"/> or inside it.</summary>
    internal static bool IsInside(string directory, string parent)
    {
        string relative = Path.GetRelativePath(parent, directory);
        return relative == "." || (relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) && !Path.IsPathRooted(relative));
    }

    private static string Required(CommandLineArguments arguments, string name)
    {
        return arguments.GetString(name) is { Length: > 0 } value ? value : throw new CommandLineException($"--{name} is required");
    }

    private ArchiveKeys? ReadKeys(TextWriter error)
    {
        try
        {
            LoadedArchiveKeys loaded = ArchiveKeysLoader.Load(KeySources, GameBuild.ArchiveKeysSha256, requireTocKey: TocKeyFile is null,
                ArchiveKeysLoader.DefaultCacheFile(GameBuild.SteamBuildId));
            _keysSource = loaded.Source;
            return loaded.Keys;
        }
        catch (ArchiveKeysException failure)
        {
            error.WriteLine($"ARES-GameDataExtract: error: archive keys for game build {GameBuild.GameDataBuildId}: {failure.Message}");
            return null;
        }
    }

    /// <summary>
    /// Reads <see cref="TocKeyFile"/>, or without one takes the keys' <c>toc-key</c>; writes why it cannot be used and returns
    /// <see langword="null"/>.
    /// </summary>
    internal TocKey? ReadTocKey(TextWriter error, ArchiveKeys? keys = null)
    {
        if (TocKeyFile is null)
        {
            if (keys?.TocKey is { } bytes)
            {
                return TocKey.FromBytes(bytes);
            }

            error.WriteLine("ARES-GameDataExtract: error: the archive keys have no toc-key line; add one or pass --toc-key");
            return null;
        }

        if (!File.Exists(TocKeyFile))
        {
            error.WriteLine($"ARES-GameDataExtract: error: TOC key file not found: {TocKeyFile}");
            return null;
        }

        try
        {
            return TocKey.Parse(File.ReadAllText(TocKeyFile));
        }
        catch (Exception failure) when (failure is IOException or FormatException or UnauthorizedAccessException)
        {
            error.WriteLine($"ARES-GameDataExtract: error: TOC key file {TocKeyFile}: {failure.Message}");
            return null;
        }
    }
}
