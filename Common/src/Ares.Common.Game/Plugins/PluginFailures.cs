using System.Diagnostics;
using System.Text.Json.Nodes;
using Ares.Common.Logging;

namespace Ares.Common.Game.Plugins;

/// <summary>
/// Logs what the code of plugins throws while the server runs, and where two plugins do not agree. A hook can be called many times a second, so
/// one that keeps throwing is logged once a minute, with how often it threw since.
/// </summary>
/// <param name="log">The server's log.</param>
public sealed class PluginFailures(JsonEventLog log)
{
    private static readonly TimeSpan s_quiet = TimeSpan.FromMinutes(1);

    private readonly Lock _lock = new();
    private readonly Dictionary<(string Plugin, string Hook), (long LoggedAt, int Since)> _failures = [];
    private readonly HashSet<(string Overruled, string Plugin, string Hook)> _overruled = [];

    /// <summary>Logs a failure.</summary>
    /// <param name="plugin">The plugin.</param>
    /// <param name="hook">The hook or command that threw.</param>
    /// <param name="error">What it threw.</param>
    public void Add(AresPlugin plugin, string hook, Exception error)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        ArgumentNullException.ThrowIfNull(error);
        string id = plugin.Plugin.Id;
        int times;
        lock (_lock)
        {
            bool before = _failures.TryGetValue((id, hook), out (long LoggedAt, int Since) last);
            times = last.Since + 1;
            if (before && Stopwatch.GetElapsedTime(last.LoggedAt) < s_quiet)
            {
                _failures[(id, hook)] = last with { Since = times };
                return;
            }

            _failures[(id, hook)] = (Stopwatch.GetTimestamp(), 0);
        }

        // The exception may hold the plugin's data, so it has a field of its own, which a shared log leaves out.
        log.Write(new JsonObject { ["level"] = "ERROR", ["plugin"] = id, ["hook"] = hook, ["times"] = times, ["plugin_exception"] = error.ToString() });
    }

    /// <summary>Logs, once for the two, that two plugins gave different answers to the same question.</summary>
    /// <param name="overruled">The plugin whose answer does not count.</param>
    /// <param name="plugin">The one that loads later, whose answer does.</param>
    /// <param name="hook">The hook that asked.</param>
    internal void AddOverruled(AresPlugin overruled, AresPlugin plugin, string hook)
    {
        lock (_lock)
        {
            if (!_overruled.Add((overruled.Plugin.Id, plugin.Plugin.Id, hook)))
            {
                return;
            }
        }

        log.Write(new JsonObject { ["level"] = "WARNING", ["plugin"] = plugin.Plugin.Id, ["hook"] = hook, ["overruled_plugin"] = overruled.Plugin.Id });
    }
}
