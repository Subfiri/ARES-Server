using System.Net;
using System.Text.Json.Nodes;
using Ares.Common.Control;
using Ares.Common.Control.Server;
using Ares.Common.Logging;

namespace Ares.Host;

/// <summary>
/// Host's operator command API: <c>POST /admin/command</c> with the operator token, on a loopback port. It runs any Host
/// console command line (accounts, inventory, social, voice, raid commands) through the console, and replies with the
/// lines the console would show, followed by the raid's reply for a forwarded raid command. Every call is logged as a
/// <c>host_admin</c> event, with passwords masked as the console masks them.
/// </summary>
/// <param name="console">The Host console whose commands run.</param>
/// <param name="stop">Stops Host, for the stop command.</param>
/// <param name="log">Event log.</param>
internal sealed class HostAdminApi(HostConsole console, Action stop, JsonEventLog log) : IAdminService
{
    // Longest command line, as on the console.
    private const int MaximumLineLength = 512;

    /// <summary>
    /// Runs a command: its name and arguments are joined with spaces into one console line, so the name may also hold a
    /// whole command line (<c>{"name": "account list", "arguments": []}</c>).
    /// </summary>
    /// <param name="command">The command.</param>
    /// <param name="cancellationToken">Stops waiting for a raid's reply.</param>
    /// <returns>The reply and its HTTP status.</returns>
    public async Task<AdminResult> RunAsync(AdminCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        string line = string.Join(' ', [command.Name, .. command.Arguments]).Trim();
        AdminResult result = line.Length is 0 or > MaximumLineLength || line.Any(char.IsControl)
            ? AdminResult.Failure(StatusCodes.Status400BadRequest, AdminApi.InvalidCommand,
                [$"Send one console command line of 1-{MaximumLineLength} characters without control characters."])
            : await console.RunRemoteAsync(line, stop, cancellationToken).ConfigureAwait(false);
        log.Write(new JsonObject
        {
            ["host_admin"] = HostCommands.Redact(line) ?? line,
            ["status"] = result.StatusCode,
            ["error"] = result.Reply.Error,
            ["result"] = HostCommands.RedactReply(line, string.Join(" | ", result.Reply.Lines)),
        });
        return result;
    }

    /// <summary>Builds the API's web application, listening on loopback <paramref name="port"/>; the caller starts it.</summary>
    /// <param name="service">Runs the commands.</param>
    /// <param name="operatorToken">The operator token every call must carry.</param>
    /// <param name="port">Loopback port.</param>
    /// <param name="configureBuilder">Optional builder customisation (tests use an in-memory server).</param>
    /// <returns>The application.</returns>
    internal static WebApplication Build(IAdminService service, string operatorToken, int port, Action<WebApplicationBuilder>? configureBuilder = null)
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = [] });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Listen(IPAddress.Loopback, port);
        });
        configureBuilder?.Invoke(builder);
        WebApplication app = builder.Build();
        app.MapAdminApi(service, operatorToken);
        return app;
    }
}
