using System.Text.Json.Nodes;
using Ares.Common;
using Ares.Common.CommandLine;
using Ares.Common.Game.Content;
using Ares.Common.Game.Enemies;
using Ares.Common.Game.Plugins;
using Ares.Common.GameData;
using Ares.Common.Logging;
using Ares.Host;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Matchmaking;
using Ares.Host.Services.Persistence;
using Ares.Host.Services.Players;
using Ares.Host.Services.Plugins;
using Ares.Host.Services.Social;
using Ares.Host.Services.Voice;
using Ares.Structs.Backend.Bootstrap;
using Ares.Structs.Core;

// Needs neither a configuration nor a running Host.
if (args is [$"--{HostCommands.ShareLog}", var ownLog])
{
    JsonObject shared = HostCommands.CopySharedLog(ownLog);
    JsonEventLog.StandardOutput.Write(shared);
    return shared.ContainsKey("shared_log") ? 0 : 1;
}

HostConfiguration configuration;
try
{
    configuration = HostConfiguration.Parse(args);
}
catch (Exception error) when (error is AresContentException or PluginException)
{
    Console.Error.WriteLine($"ARES-Host: cannot start: {error.Message}");
    return 2;
}
catch (HelpRequestedException)
{
    Console.WriteLine(HostConfiguration.Usage);
    return 0;
}
catch (VersionRequestedException)
{
    Console.WriteLine($"ARES-Host {AresVersion.Current} (Steam build {GameBuild.SteamBuildId})");
    return 0;
}
catch (CommandLineException error)
{
    Console.Error.WriteLine(HostConfiguration.Usage);
    Console.Error.WriteLine($"ARES-Host: error: {error.Message}");
    return 2;
}

using RunFolder? runFolder = configuration.RunFolder;
GameDataSet gameData;
JsonObject gameDataLoaded;
try
{
    gameData = GameDataStartup.Load(configuration.GameDataDirectory, MapSelection.Offered(configuration.Settings.RaidMaps), out gameDataLoaded);
}
catch (GameDataException error)
{
    Console.Error.WriteLine($"ARES-Host: cannot start: {error.Message}");
    return 2;
}

using HostConsole console = new(configuration.ConsoleMode, logFile: configuration.LogFile);
JsonEventLog log = console.Log;
log.Write(gameDataLoaded);
WebApplication application;
try
{
    application = HostApplication.Build(configuration, log, gameData, loggerProvider: console);
}
catch (CommandLineException error)
{
    Console.Error.WriteLine($"ARES-Host: error: {error.Message}");
    return 2;
}
catch (Exception error) when (error is AresContentException or PluginException or PersistenceException)
{
    Console.Error.WriteLine($"ARES-Host: cannot start: {error.Message}");
    return 2;
}
catch (Exception error) when (error is InvalidDataException or System.Text.Json.JsonException)
{
    Console.Error.WriteLine($"ARES-Host: cannot load player data: {error.Message}. Check MongoDB and the player document structure.");
    return 2;
}

await using WebApplication app = application;
IReadOnlyDictionary<string, IReadOnlyList<ArcSpawner>> arcSpawners = configuration.Content.ArcSpawners(gameData);
HostServices services = new(app.Services.GetRequiredService<AccountDirectory>(), app.Services.GetRequiredService<PlayerRegistry>(),
    app.Services.GetService<RaidFleet>(), configuration.Settings.ClientFeatureFlags.GetValueOrDefault(ClientFeatureFlagNames.PeriodicSyncOfInventory),
    app.Services.GetRequiredService<RaidScenarios>().All.ToDictionary(scenario => scenario.Name, scenario => arcSpawners.GetValueOrDefault(scenario.Map, [])),
    [.. gameData.ArcDamage.All.SelectMany(model => model.Parts.Select(part => part.Bone)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)],
    app.Services.GetRequiredService<SocialService>(), app.Services.GetService<VoiceServer>(), app.Services.GetRequiredService<InviteDirectory>(),
    configuration.Plugins, app.Services.GetRequiredService<HostPlugins>().Commands, app.Services.GetRequiredService<HostPlugins>().RaidPatches);
try
{
    console.Attach(services);
}
catch (PluginException error)
{
    Console.Error.WriteLine($"ARES-Host: cannot start: {error.Message}");
    return 2;
}

await app.StartAsync().ConfigureAwait(false);
await using WebApplication? adminApi = configuration is { AdminPort: > 0, Raids: { } launch }
    ? HostAdminApi.Build(new HostAdminApi(console, app.Lifetime.StopApplication, log), launch.OperatorToken, configuration.AdminPort)
    : null;
if (adminApi is not null)
{
    await adminApi.StartAsync().ConfigureAwait(false);
}

log.Write(new JsonObject
{
    ["service"] = "ARES-Host",
    ["version"] = AresVersion.Current,
    ["configuration_file"] = configuration.ConfigurationFile,
    ["listening"] = $"{configuration.Bind}:{configuration.Port}",
    ["admin_api"] = adminApi is null ? null : $"127.0.0.1:{configuration.AdminPort}",
    ["public_origin"] = configuration.Settings.PublicOrigin,
    ["network_clients"] = configuration.AllowNetworkClients,
    ["matchmaking"] = configuration.Raids is not null,
    ["raid_capacity"] = configuration.Settings.RaidCapacity,
    ["raid_players"] = configuration.Raids?.Players,
    ["mongodb_database"] = configuration.Settings.MongoDbDatabase,
    ["content"] = configuration.Content.Directory,
    ["identity_tokens"] = configuration.Settings.IdentityKey is not null ? "operator-key" : "per-run-key",
});
if (configuration.MissingSettings.Count > 0)
{
    log.Write(new JsonObject
    {
        ["level"] = "WARNING",
        ["missing_settings"] = string.Join(", ", configuration.MissingSettings),
        ["action"] = "using their defaults; copy them from ares-host.conf.dist",
    });
}
using CancellationTokenSource consoleStopping = CancellationTokenSource.CreateLinkedTokenSource(app.Lifetime.ApplicationStopping);
Task consoleTask = console.RunAsync(app.Lifetime.StopApplication, consoleStopping.Token);
try
{
    await app.WaitForShutdownAsync().ConfigureAwait(false);
}
finally
{
    await consoleStopping.CancelAsync().ConfigureAwait(false);
    await consoleTask.ConfigureAwait(false);
}
return 0;
