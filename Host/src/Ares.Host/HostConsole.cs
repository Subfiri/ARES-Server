using System.Globalization;
using System.Text.Json.Nodes;
using Ares.Common.Control;
using Ares.Common.Control.Server;
using Ares.Common.Game.Plugins;
using Ares.Common.Logging;
using Ares.Common.Terminal;
using Ares.Structs.Core;

namespace Ares.Host;

/// <summary>The Host operator console: Host's status header and its account, inventory and raid commands.</summary>
internal sealed class HostConsole : OperatorConsole, ILoggerProvider
{
    private readonly HostCommands _commands;

    public HostConsole(string mode, TextWriter? output = null, string? logFile = null)
        : base("ARES-Host", GameBuild.SteamBuildId.ToString(CultureInfo.InvariantCulture), mode, output, logFile)
    {
        _commands = new HostCommands(Log) { LogFile = logFile };
    }

    protected override string ActivityLine => $"Listen {Status("listening", "starting")}   |   Matchmaking {Status("local_matchmaking", "idle")}";

    protected override IReadOnlyList<ConsoleCommand> Commands => _commands.All;

    protected override IReadOnlyList<string> HelpNotes => HostCommands.Notes;

    /// <summary>Gives the commands the services they act on, once Host is built.</summary>
    /// <param name="services">The services.</param>
    /// <exception cref="PluginException">A plugin's command has a name that does not work or is taken.</exception>
    public void Attach(HostServices services)
    {
        _commands.Services = services;
        string[] names = [.. CommandNames];
        foreach ((string plugin, ConsoleCommand command) in services.PluginCommands ?? [])
        {
            if (string.IsNullOrEmpty(command.Name) || command.Name.Any(char.IsWhiteSpace))
            {
                throw new PluginException($"plugin {plugin}: \"{command.Name}\" cannot be the name of a console command. It must be one word.");
            }

            if (names.Count(name => name.Equals(command.Name, StringComparison.OrdinalIgnoreCase)) != 1)
            {
                throw new PluginException($"plugin {plugin}: the console command {command.Name} exists already, in ARES or in another plugin.");
            }
        }
    }

    public ILogger CreateLogger(string categoryName) => new ServiceLogger(Log, categoryName);

    /// <summary>
    /// Runs one command line from the operator API as the console runs typed input, then waits for the replies of the
    /// raids it forwarded a command to. Refusals: an unknown command, and a raid's own refusal with its status.
    /// </summary>
    /// <param name="line">The command line.</param>
    /// <param name="stop">Called by the stop command.</param>
    /// <param name="cancellationToken">Stops waiting for a raid's reply.</param>
    /// <returns>The reply lines (the raids' after Host's own) and the outcome.</returns>
    internal async Task<AdminResult> RunRemoteAsync(string line, Action stop, CancellationToken cancellationToken)
    {
        List<string> lines = [];
        bool known = false;
        IReadOnlyList<Task<RaidAnswer?>> forwards = _commands.CollectForwards(() => known = ExecuteRemoteCommand(line, stop, lines.Add));
        if (!known)
        {
            return AdminResult.Failure(StatusCodes.Status400BadRequest, AdminApi.InvalidCommand, lines);
        }

        int status = StatusCodes.Status200OK;
        string? error = null;
        foreach (Task<RaidAnswer?> forward in forwards)
        {
            if (await forward.WaitAsync(cancellationToken).ConfigureAwait(false) is not { } answer)
            {
                return AdminResult.Failure(StatusCodes.Status503ServiceUnavailable, AdminApi.Busy, [.. lines, "Host is stopping its raids."]);
            }

            lines.AddRange(answer.Reply.Lines);
            (status, error) = (answer.StatusCode, answer.Reply.Error);
        }

        return new AdminResult(status, new AdminReply(lines, error));
    }

    protected override string? Redact(string line) => HostCommands.Redact(line);

    // Forwards framework warnings and errors to the console's event log.
    private sealed class ServiceLogger(JsonEventLog log, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                log.Write(new JsonObject
                {
                    ["level"] = logLevel.ToString().ToUpperInvariant(),
                    ["source"] = category,
                    ["message"] = formatter(state, exception),
                    ["exception"] = exception?.ToString(),
                });
            }
        }
    }
}
