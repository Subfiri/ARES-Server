using System.Diagnostics;
using System.Text.Json.Nodes;

namespace Ares.Common.GameData;

/// <summary>How Host and Raid load the operator's game data when they start: they refuse to start without it.</summary>
public static class GameDataStartup
{
    /// <summary>Loads the configured game data directory.</summary>
    /// <param name="directory">The <c>game-data-dir</c> setting, or null when it is not set.</param>
    /// <param name="maps">The maps the server needs.</param>
    /// <param name="loaded">What was loaded, as fields of the server's startup event.</param>
    /// <exception cref="GameDataException">
    /// <c>game-data-dir</c> is not set, or the data cannot be used; the message tells the operator why and what to do.
    /// </exception>
    public static GameDataSet Load(string? directory, MapSelection maps, out JsonObject loaded)
    {
        if (directory is null)
        {
            throw new GameDataException("game-data-dir is not set. ARES needs the game data that ARES-GameDataExtract writes from an installed copy of "
                + "the supported game build: run ARES-GameDataExtract extract --game <game folder> --keys <archive keys file or URL> "
                + "--out <folder>, then set game-data-dir to that folder.");
        }

        long started = Stopwatch.GetTimestamp();
        GameDataDirectory opened = GameDataDirectory.Open(directory);
        GameDataSet data = GameDataSet.Load(opened, maps);
        loaded = new JsonObject
        {
            ["game_data"] = "loaded",
            ["directory"] = opened.FullPath,
            ["game_build"] = opened.Manifest.GameBuildId,
            ["extractor_version"] = opened.Manifest.ExtractorVersion,
            ["items"] = data.Items.Count,
            ["maps"] = string.Join(", ", data.Maps.Select(map => map.WorldName)),
            ["load_ms"] = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds,
        };
        if (MissingTables(opened.Manifest) is { } missing)
        {
            loaded["warning"] = missing;
        }

        return data;
    }

    /// <summary>
    /// Says which tables for all maps the game data lacks, as data from an earlier version of ARES does. A server that can do
    /// without them starts all the same, and what needs them does not work.
    /// </summary>
    /// <param name="manifest">The game data's manifest.</param>
    /// <returns>The warning; null when nothing is missing.</returns>
    public static string? MissingTables(GameDataManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        string[] missing = [.. GameTables.All.Except(manifest.Files.Select(file => file.Name)).Order(StringComparer.Ordinal)];
        return missing.Length == 0 ? null
            : $"an earlier version of ARES wrote the game data, and what needs {string.Join(", ", missing)} does not work; extract the game data again";
    }
}
