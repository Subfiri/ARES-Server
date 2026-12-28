using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ares.Common.Game.Plugins;
using Ares.Common.Logging;
using Ares.Host.Services.Matchmaking;

namespace Ares.Host;

/// <summary>
/// Finds plugins that don't work in raids when Host starts. Only ARES-Raid has what their code uses, so Host runs it once, exactly as for a
/// raid but only to load and start the plugins.
/// </summary>
internal sealed class RaidPluginCheck
{
    // A raid starts within seconds; a slow computer gets more time than it can need.
    private static readonly TimeSpan s_limit = TimeSpan.FromMinutes(2);

    private readonly JsonEventLog _log;
    private readonly Lock _lock = new();
    private readonly Dictionary<string, string> _patches = new(StringComparer.Ordinal);
    private string? _problem;
    private string? _stuck;
    private string? _lastError;

    private RaidPluginCheck(JsonEventLog log) => _log = log;

    /// <summary>Checks the plugins with code for raids. Does nothing when there are none.</summary>
    /// <param name="launch">How Host starts raids.</param>
    /// <param name="scenarios">What it offers. The plugins are tried on the map of the first one.</param>
    /// <param name="log">Host's log.</param>
    /// <param name="limit">The longest it may take; null for the usual time.</param>
    /// <returns>The methods of ARES each plugin patches, by the plugin's id.</returns>
    /// <exception cref="PluginException">A plugin does not work, or ARES-Raid could not try.</exception>
    public static IReadOnlyDictionary<string, string> Run(RaidLaunch launch, RaidScenarios scenarios, JsonEventLog log, TimeSpan? limit = null)
    {
        RaidPluginCheck check = new(log);
        if (launch.PluginsDirectory is null || scenarios.All is not [var scenario, ..])
        {
            return check._patches;
        }

        long started = Stopwatch.GetTimestamp();
        ProcessStartInfo info = RaidProcesses.StartInfo(launch, [.. RaidProcesses.Arguments(launch, scenario, null, launch.GamePort, launch.ControlPort), "--check-plugins"]);
        check.Run(info, limit ?? s_limit);
        log.Write(new JsonObject { ["plugin_check"] = "passed", ["milliseconds"] = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds });
        return check._patches;
    }

    private void Run(ProcessStartInfo info, TimeSpan limit)
    {
        using Process process = new();
        process.StartInfo = info;
        process.OutputDataReceived += (_, line) => Read(line.Data);
        process.ErrorDataReceived += (_, line) => ReadError(line.Data);
        try
        {
            process.Start();
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException)
        {
            throw new PluginException($"ARES-Raid, which checks the plugins with code for raids, could not be started: {error.Message}", error);
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        using CancellationTokenSource timeout = new(limit);
        try
        {
            process.WaitForExitAsync(timeout.Token).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
            // It exited, or it is stopped here. What a plugin started may still hold its output open, and is not waited for.
        }

        bool exited = process.HasExited;
        if (!exited)
        {
            process.Kill(entireProcessTree: true);
        }

        lock (_lock)
        {
            if (_problem is not null)
            {
                throw new PluginException(_problem);
            }

            if (!exited)
            {
                throw new PluginException($"{_stuck ?? "the check of the plugins with code for raids"} did not finish within {limit.TotalSeconds:0} seconds");
            }

            if (process.ExitCode != 0)
            {
                throw new PluginException($"ARES-Raid could not check the plugins with code for raids: {_lastError ?? $"it ended with code {process.ExitCode}"}");
            }
        }
    }

    // An event of ARES-Raid. The others say nothing about plugins.
    private void Read(string? line)
    {
        JsonObject? raidEvent;
        try
        {
            raidEvent = line is null ? null : JsonNode.Parse(line) as JsonObject;
        }
        catch (JsonException)
        {
            return;
        }

        if (raidEvent is null)
        {
            return;
        }

        lock (_lock)
        {
            if (raidEvent["plugin"] is not { } plugin)
            {
                _problem ??= raidEvent["plugin_exception"]?.ToString();
                return;
            }

            if (raidEvent["stuck_seconds"] is not null)
            {
                _stuck = $"plugin {plugin}: {raidEvent["hook"]}";
            }

            if (raidEvent["patched_methods"] is { } methods)
            {
                _patches[plugin.ToString()] = methods.ToString();
            }
        }

        _log.Write(new JsonObject { ["plugin_check"] = "raid", ["event"] = raidEvent });
    }

    private void ReadError(string? line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return;
        }

        lock (_lock)
        {
            _lastError = line;
        }
    }
}
