using System.Text.Json.Nodes;
using Ares.Common.Terminal;
using Ares.Host.Services.SharedLogs;

namespace Ares.Host;

internal sealed partial class HostCommands
{
    /// <summary>The command that copies a log without personal data, and the option that does it without a running Host.</summary>
    internal const string ShareLog = "share-log";

    /// <summary>The log file Host writes; null without one.</summary>
    internal string? LogFile { get; init; }

    private ConsoleCommand SharedLogs => new(ShareLog,
    [
        "share-log [file]  Copy this Host's log file, or another log, without names, ids and addresses, to post it",
    ], (_, line, reply) => CopyLog(line[ShareLog.Length..].Trim(), reply));

    /// <summary>Copies the log <paramref name="file"/> without personal data.</summary>
    /// <param name="file">The log.</param>
    /// <returns>The event that tells where the copy is (<c>shared_log</c>), or why there is none.</returns>
    internal static JsonObject CopySharedLog(string file)
    {
        try
        {
            SharedLogCopy copy = SharedLog.Create(file);
            return new JsonObject
            {
                ["shared_log"] = copy.Path,
                ["lines"] = copy.Lines,
                ["hidden_lines"] = copy.HiddenLines,
                ["hidden_fields"] = copy.HiddenFields,
                ["players"] = copy.Players,
                ["addresses"] = copy.Addresses,
            };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException)
        {
            return new JsonObject { ["shared_log_failed"] = error.Message };
        }
    }

    // A long log takes a while, so the copy is made beside the console, and an event tells when it is ready.
    private void CopyLog(string named, Action<string> reply)
    {
        if ((named.Length > 0 ? named : LogFile) is not { } file)
        {
            reply("Host writes no log file: set log-file in ares-host.conf, or name a log: share-log <file>");
            return;
        }

        reply("Copying the log without personal data...");
        _ = Task.Run(() => log.Write(CopySharedLog(file)));
    }
}
