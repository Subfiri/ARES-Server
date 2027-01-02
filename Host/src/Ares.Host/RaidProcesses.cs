using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ares.Common.Control;
using Ares.Common.Game;
using Ares.Common.Game.Plugins;
using Ares.Common.Logging;
using Ares.Host.Services.Matchmaking;

namespace Ares.Host;

/// <summary>How Host starts ARES-Raid servers.</summary>
/// <param name="Executable">Absolute path of the ARES-Raid executable.</param>
/// <param name="TokenFile">Absolute path of the operator token file both servers read.</param>
/// <param name="OperatorToken">The operator token.</param>
/// <param name="Bind">Game listen address.</param>
/// <param name="AdvertiseHost">Host name or address players connect to.</param>
/// <param name="GamePort">UDP game port of slot 0; slot n uses the port plus n.</param>
/// <param name="ControlPort">Loopback allocation API port of slot 0; slot n uses the port plus n.</param>
/// <param name="Players">Most players in one raid, across every party; a private raid (<see cref="RaidQueue.IsPrivate"/>) has one.</param>
/// <param name="FillSeconds">Seconds after a raid's first party during which other parties may join.</param>
/// <param name="Lighting">Lighting of the raids on maps that have it; null, and the other maps, pick theirs by weight.</param>
/// <param name="Settings">The plain raid values every raid gets.</param>
/// <param name="GameDataDirectory">Absolute path of the game data folder, or null when none is configured.</param>
/// <param name="ContentDirectory">Absolute path of the ARES content folder.</param>
public sealed record RaidLaunch(
    string Executable,
    string TokenFile,
    string OperatorToken,
    IPAddress Bind,
    string AdvertiseHost,
    int GamePort,
    int ControlPort,
    int Players,
    int? FillSeconds,
    string? Lighting,
    RaidSettings Settings,
    string? GameDataDirectory,
    string ContentDirectory)
{
    /// <summary>Absolute path of the folder with the copies of the plugins, or null when none has code for raids.</summary>
    public string? PluginsDirectory { get; init; }

    /// <summary>Whether a plugin changes ARES's methods in raids (<see cref="HarmonyUse"/>).</summary>
    public bool HasPatches { get; init; }
}

/// <summary>Starts ARES-Raid as child processes and forwards their events to the Host log.</summary>
internal sealed class RaidProcesses(RaidLaunch launch, RaidScenarios scenarios, JsonEventLog log) : IRaidStarter
{
    /// <inheritdoc />
    public IRaidServer Start(int slot, RaidQueue queue)
    {
        // A ticket saved before Host restarted can name a scenario it no longer offers.
        RaidScenario offered = scenarios.Find(queue.Scenario) ?? throw new AllocationUnavailableException($"Host does not offer the scenario {queue.Scenario}");
        int gamePort = launch.GamePort + slot;
        int controlPort = launch.ControlPort + slot;
        ProcessStartInfo info = StartInfo(launch, Arguments(launch, offered, queue.MapCondition, gamePort, controlPort));
        Process process = new() { StartInfo = info, EnableRaisingEvents = true };
        string? lastError = null;
        process.OutputDataReceived += (_, line) => Forward(slot, line.Data);
        process.ErrorDataReceived += (_, line) =>
        {
            if (!string.IsNullOrWhiteSpace(line.Data))
            {
                Volatile.Write(ref lastError, line.Data);
            }

            Forward(slot, line.Data);
        };
        process.Exited += (_, _) => log.Write(new JsonObject { ["raid_server"] = "exited", ["slot"] = slot });
        try
        {
            process.Start();
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException)
        {
            process.Dispose();
            log.Write(new JsonObject { ["raid_server"] = "start_failed", ["slot"] = slot, ["error"] = error.Message });
            throw new AllocationUnavailableException($"ARES-Raid could not be started: {error.Message}");
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        log.Write(new JsonObject { ["raid_server"] = "started", ["slot"] = slot, ["pid"] = process.Id, ["game_port"] = gamePort });
        return new RaidProcess(process, new SessionAllocatorClient(new Uri($"http://127.0.0.1:{Text(controlPort)}"), launch.OperatorToken),
            () => Volatile.Read(ref lastError));
    }

    /// <summary>What starts an ARES-Raid, with its input and output in Host's hands.</summary>
    /// <param name="launch">How Host starts them.</param>
    /// <param name="arguments">Its command line.</param>
    internal static ProcessStartInfo StartInfo(RaidLaunch launch, IEnumerable<string> arguments)
    {
        ProcessStartInfo info = new(launch.Executable, arguments)
        {
            UseShellExecute = false,
            // Kept open for the Raid's lifetime: it stops once the Host is gone.
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        if (!launch.HasPatches)
        {
            return info;
        }

        // A patch reaches neither the methods compiled ahead that have the old one inside them, nor always the one .NET makes when
        // it optimizes a method again. So everything is compiled once, when it is first used: the raid starts later.
        info.Environment["DOTNET_ReadyToRun"] = "0";
        info.Environment["DOTNET_TieredCompilation"] = "0";
        return info;
    }

    /// <summary>The command line of an ARES-Raid.</summary>
    /// <param name="launch">How Host starts them.</param>
    /// <param name="scenario">The scenario of its raids.</param>
    /// <param name="mapCondition">Name of the map condition of its raids, or null for none.</param>
    /// <param name="gamePort">Its UDP game port.</param>
    /// <param name="controlPort">Its loopback allocation API port.</param>
    /// <returns>The arguments.</returns>
    internal static IReadOnlyList<string> Arguments(RaidLaunch launch, RaidScenario scenario, string? mapCondition, int gamePort, int controlPort) =>
    [
        "--map", scenario.Map, "--scenario", scenario.Name, "--port", Text(gamePort), "--bind", launch.Bind.ToString(), "--advertise-host", launch.AdvertiseHost,
        "--control-port", Text(controlPort), "--control-token-file", launch.TokenFile,
        "--max-players", Text(new RaidQueue(scenario.Name, mapCondition).IsPrivate ? 1 : launch.Players),
        .. launch.FillSeconds is { } fillSeconds ? ["--fill-seconds", Text(fillSeconds)] : Array.Empty<string>(),
        "--loot-cull-distance", Text(launch.Settings.LootCullDistance), "--extraction-seconds", Text(launch.Settings.ExtractionSeconds),
        "--extraction-ready-seconds", Text(launch.Settings.ExtractionReadySeconds),
        "--exploit-trap-reset-seconds", Text(launch.Settings.ExploitTrapResetSeconds),
        "--hatch-open-seconds", Text(launch.Settings.HatchOpenSeconds),
        "--overweight-slowdown-percent", Text(launch.Settings.OverweightSlowdownPercent),
        "--shield-skill-slowdown-percent", Text(launch.Settings.ShieldSkillSlowdownPercent),
        "--gear-wear-rate", Text(launch.Settings.GearWearRate),
        "--start-elapsed-seconds", Text(launch.Settings.StartElapsedSeconds),
        "--console", "json", "--stop-on-input-close",
        .. mapCondition is not null ? ["--map-condition", mapCondition] : Array.Empty<string>(),
        // Maps differ in their lightings: a map without this one keeps its own pick.
        .. launch.Lighting is not null && scenario.Lightings.Contains(launch.Lighting) ? ["--lighting", launch.Lighting] : Array.Empty<string>(),
        .. launch.GameDataDirectory is not null ? ["--game-data-dir", launch.GameDataDirectory] : Array.Empty<string>(),
        "--content-dir", launch.ContentDirectory,
        .. launch.PluginsDirectory is { } plugins ? ["--plugins-dir", plugins] : Array.Empty<string>(),
    ];

    private static string Text(double value) => value.ToString(CultureInfo.InvariantCulture);

    private void Forward(int slot, string? line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return;
        }

        JsonNode? parsed;
        try
        {
            parsed = JsonNode.Parse(line);
        }
        catch (JsonException)
        {
            parsed = null;
        }

        log.Write(new JsonObject { ["raid"] = slot, ["event"] = parsed is JsonObject ? parsed : line });
    }

    private sealed class RaidProcess(Process process, SessionAllocatorClient allocator, Func<string?> lastError) : IRaidServer
    {
        public SessionAllocatorClient Allocator => allocator;

        public bool HasExited => process.HasExited;

        public string? LastError => lastError();

        public void Dispose()
        {
            try
            {
                if (!process.HasExited)
                {
                    try
                    {
                        process.StandardInput.Close();
                    }
                    catch (Exception error) when (error is InvalidOperationException or IOException)
                    {
                    }

                    if (!process.WaitForExit(TimeSpan.FromSeconds(5)) && !process.HasExited)
                    {
                        process.Kill(entireProcessTree: true);
                        process.WaitForExit(TimeSpan.FromSeconds(5));
                    }
                }
            }
            catch (Exception error) when (error is InvalidOperationException or Win32Exception)
            {
            }

            allocator.Dispose();
            process.Dispose();
        }
    }
}
