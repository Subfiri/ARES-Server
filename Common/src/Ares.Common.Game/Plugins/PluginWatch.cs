using System.Diagnostics;
using System.Text.Json.Nodes;
using Ares.Common.Logging;

namespace Ares.Common.Game.Plugins;

/// <summary>
/// Logs which plugin the server waits for when a call into its code does not come back. That is all it does: .NET cannot stop the call. A
/// thread of its own looks after the calls, since the one that is stuck cannot write a line. It starts with the first call, so a server without
/// plugins has none.
/// </summary>
/// <param name="log">The server's log.</param>
/// <param name="stuckAfter">How long a call may take before it is logged; null for the usual time.</param>
public sealed class PluginWatch(JsonEventLog log, TimeSpan? stuckAfter = null)
{
    // Calls at the same time. Of more, the last ones are not watched.
    private const int Places = 64;

    private static readonly TimeSpan s_usual = TimeSpan.FromSeconds(5);

    private readonly Place[] _places = [.. Enumerable.Range(0, Places).Select(_ => new Place())];
    private int _started;

    /// <summary>A call into a plugin begins.</summary>
    /// <param name="plugin">The plugin's id.</param>
    /// <param name="hook">What is called.</param>
    /// <returns>What <see cref="Exit"/> takes.</returns>
    public int Enter(string plugin, string hook)
    {
        if (Volatile.Read(ref _started) == 0 && Interlocked.Exchange(ref _started, 1) == 0)
        {
            WeakReference<PluginWatch> watch = new(this);
            TimeSpan pause = Limit / 5;
            new Thread(() => Watch(watch, pause)) { IsBackground = true, Name = "plugin watch" }.Start();
        }

        for (int index = 0; index < _places.Length; index++)
        {
            Place place = _places[index];
            if (Volatile.Read(ref place.Taken) != 0 || Interlocked.CompareExchange(ref place.Taken, 1, 0) != 0)
            {
                continue;
            }

            place.Plugin = plugin;
            place.Hook = hook;
            Volatile.Write(ref place.Since, Stopwatch.GetTimestamp());
            return index;
        }

        return -1;
    }

    /// <summary>The call came back.</summary>
    /// <param name="call">What <see cref="Enter"/> returned.</param>
    public void Exit(int call)
    {
        if (call < 0)
        {
            return;
        }

        Volatile.Write(ref _places[call].Since, 0);
        Volatile.Write(ref _places[call].Taken, 0);
    }

    private TimeSpan Limit => stuckAfter ?? s_usual;

    // Ends with the server's plugins, which nothing else tells it about.
    private static void Watch(WeakReference<PluginWatch> watch, TimeSpan pause)
    {
        do
        {
            Thread.Sleep(pause);
        }
        while (Look(watch));
    }

    private static bool Look(WeakReference<PluginWatch> watch)
    {
        if (!watch.TryGetTarget(out PluginWatch? target))
        {
            return false;
        }

        foreach (Place place in target._places)
        {
            target.Look(place);
        }

        return true;
    }

    private void Look(Place place)
    {
        long since = Volatile.Read(ref place.Since);
        if (since == 0 || since == place.Logged || Stopwatch.GetElapsedTime(since) < Limit)
        {
            return;
        }

        (string plugin, string hook) = (place.Plugin, place.Hook);

        // When it came back meanwhile, the names may be those of the next call.
        Interlocked.MemoryBarrier();
        if (Volatile.Read(ref place.Since) != since)
        {
            return;
        }

        place.Logged = since;
        log.Write(new JsonObject
        {
            ["level"] = "WARNING",
            ["plugin"] = plugin,
            ["hook"] = hook,
            ["stuck_seconds"] = Math.Round(Stopwatch.GetElapsedTime(since).TotalSeconds, 1),
        });
    }

    private sealed class Place
    {
        public int Taken;
        public long Since;
        public string Plugin = "";
        public string Hook = "";

        // The call that was logged. Only the watching thread uses it.
        public long Logged { get; set; }
    }
}
