using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using Ares.Common;
using Ares.Common.CommandLine;
using Ares.Common.Control;
using Ares.Common.Control.Server;
using Ares.Common.Game.Content;
using Ares.Common.Game.Plugins;
using Ares.Common.GameData;
using Ares.Common.Logging;
using Ares.Common.Maps;
using Ares.Raid;
using Ares.Raid.Transport;
using Ares.Raid.World;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Onboarding;
using Ares.Raid.World.Players;
using Ares.Raid.World.Plugins;
using Ares.Structs.Core;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Session;

RaidConfiguration configuration;
try
{
    configuration = RaidConfiguration.Parse(args);
}
catch (HelpRequestedException)
{
    Console.WriteLine(RaidConfiguration.Usage);
    return 0;
}
catch (VersionRequestedException)
{
    Console.WriteLine($"ARES-Raid {AresVersion.Current} (commit {AresVersion.Commit}, Steam build {GameBuild.SteamBuildId})");
    return 0;
}
catch (CommandLineException error)
{
    Console.Error.WriteLine(RaidConfiguration.Usage);
    Console.Error.WriteLine($"ARES-Raid: error: {error.Message}");
    return 2;
}

GameDataSet gameData;
JsonObject gameDataLoaded;
RaidGameData raidData;
AresContent content;
try
{
    gameData = GameDataStartup.Load(configuration.GameDataDirectory, MapSelection.Only(configuration.Map), out gameDataLoaded);
    content = AresContent.Load(configuration.ContentDirectory);
    raidData = new RaidGameData(gameData, gameData.Map(configuration.Map), content, configuration.Settings,
        weights: walk => ArcTrainedWalks.ReadWeights(GameDataDirectory.Open(configuration.GameDataDirectory!), walk));
}
catch (Exception error) when (error is GameDataException or AresContentException)
{
    Console.Error.WriteLine($"ARES-Raid: cannot start: {error.Message}");
    return 2;
}

// The lightings a raid can use come from the map's data, so the option is checked once the data is loaded.
if (configuration.Lighting is { } lighting && !raidData.Map.SelectableLightings.Any(row => row.Tag == lighting))
{
    Console.Error.WriteLine(RaidConfiguration.Usage);
    Console.Error.WriteLine($"ARES-Raid: error: --lighting must be one of: {string.Join(", ", raidData.Map.SelectableLightings.Select(row => row.Tag))}");
    return 2;
}

RoundConfiguration? condition = null;
if (configuration.MapCondition is { } conditionKey && !gameData.MapConditions.TryGetValue(conditionKey, out condition))
{
    Console.Error.WriteLine(RaidConfiguration.Usage);
    Console.Error.WriteLine($"ARES-Raid: error: --map-condition must be one of: {string.Join(", ", gameData.MapConditions.Keys)}");
    return 2;
}

using RaidConsole console = new(configuration.ConsoleMode, logFile: configuration.LogFile);
JsonEventLog log = console.Log;
long started = Stopwatch.GetTimestamp();

RaidPlugins? plugins = null;
if (configuration.PluginsDirectory is { } pluginsDirectory)
{
    try
    {
        plugins = RaidPlugins.Load(InstalledPlugins.Load(pluginsDirectory, []), log);
        plugins.Start(raidData);
        log.Write(new JsonObject { ["plugins"] = string.Join(", ", plugins.Ids) });
    }
    catch (PluginException error)
    {
        // Host keeps the last error line where shared logs show it, so what a plugin wrote goes into the log only.
        log.Write(new JsonObject { ["level"] = "ERROR", ["plugin_exception"] = error.Message });
        Console.Error.WriteLine("ARES-Raid: cannot start: a plugin failed, plugin_exception in the log says which one and why");
        return 2;
    }
}

if (configuration.CheckPlugins)
{
    // Returning would wait for the threads the plugins started.
    Environment.Exit(0);
}

using Socket socket = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
socket.Bind(new IPEndPoint(configuration.Bind, configuration.Port));
int port = ((IPEndPoint)socket.LocalEndPoint!).Port;

log.Write(gameDataLoaded);
long collisionStarted = Stopwatch.GetTimestamp();
MapCollision? collision;
MapCollision? arrivals = null;
string? collisionProblem;
try
{
    collision = MapCollisionLoader.Load(configuration.GameDataDirectory, raidData.Map.WorldName, out collisionProblem);
    if (collision is not null)
    {
        arrivals = MapCollisionLoader.LoadArrivals(configuration.GameDataDirectory!, out collisionProblem);
    }
}
catch (GameDataException error)
{
    Console.Error.WriteLine($"ARES-Raid: cannot start: {error.Message}");
    return 2;
}

log.Write(collision is null
    ? new JsonObject { ["map_collision"] = "unavailable", ["warning"] = collisionProblem }
    : new JsonObject
    {
        ["map_collision"] = "loaded",
        ["placements"] = collision.Placements.Length,
        ["height_fields"] = collision.HeightFields.Length,
        ["load_ms"] = (long)Stopwatch.GetElapsedTime(collisionStarted).TotalMilliseconds,
    });
if (collision is not null && arrivals is null)
{
    log.Write(new JsonObject { ["arrival_collision"] = "unavailable", ["warning"] = collisionProblem });
}

if (arrivals is not null && MapCollisionLoader.MissingShip(arrivals, raidData.Map.FrigatePoses.IsEmpty ? null : condition?.Frigate?.Level) is { } missingShip)
{
    log.Write(new JsonObject { ["arrival_collision"] = "incomplete", ["warning"] = missingShip });
}

LoopProfile profile = new();
RaidWorlds worlds = new(raidData, Clock, configuration.Lighting, collision: collision, profile: profile, condition: condition, arrivals: arrivals,
    plugins: plugins);
double lateJoinSeconds = condition?.LateJoinSeconds ?? RoundSessionDefaults.LateJoinSeconds;

// A new player's first raid is theirs alone, whatever the options say.
bool isOnboarding = raidData.Map.Onboarding is not null;
int maxPlayers = isOnboarding ? OnboardingMap.Players : configuration.MaxPlayers;
double fillSeconds = isOnboarding ? 0 : Math.Min(configuration.FillSeconds ?? lateJoinSeconds, lateJoinSeconds);
RaidAllocations allocations = new(new GameServerEndpoint("", configuration.AdvertiseHost, port, "", false, "LOCAL"), configuration.Scenario, worlds, Clock,
    maxPlayers, fillWindow: fillSeconds, log: log, mapCondition: condition?.Key);
HandshakeServer handshake = new(GameBuild.NetworkChecksum, 0, clock: Clock);
RaidConnections connections = new(handshake, new RoutingAuthenticator(allocations), worlds, packet => UdpPadding.Remove(packet), Clock, profile: profile);

WebApplicationBuilder builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = [] });
builder.Logging.ClearProviders();
builder.Logging.AddProvider(console);
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
    options.Listen(IPAddress.Loopback, configuration.ControlPort);
});
await using WebApplication app = builder.Build();
app.MapAllocationApi(allocations, configuration.OperatorToken);
RaidAdmin admin = new(gameData.Loot, () => connections.Players.Select(entry => entry.Player).OfType<PlayerChannels>(), () => worlds.Current, log);
app.MapAdminApi(admin, configuration.OperatorToken);
await app.StartAsync().ConfigureAwait(false);

log.Write(new JsonObject
{
    ["service"] = "ARES-Raid",
    ["version"] = AresVersion.Current,
    ["commit"] = AresVersion.Commit,
    ["listening"] = $"{configuration.Bind}:{port}",
    ["advertised"] = $"{configuration.AdvertiseHost}:{port}",
    ["allocation_api"] = $"127.0.0.1:{configuration.ControlPort}",
    ["network_version"] = GameBuild.NetworkChecksum,
    ["map"] = configuration.Map,
    ["scenario"] = configuration.Scenario,
    ["map_condition"] = condition?.Key,
    ["lighting"] = configuration.Lighting ?? (raidData.Map.SelectableLightings.Length == 0 ? null : "weighted"),
    ["max_players"] = maxPlayers,
    ["fill_seconds"] = fillSeconds,
    ["content"] = content.Directory,
});
foreach ((ArcClass arc, ArcBuild build) in raidData.ArcBuilds)
{
    if (build.UnknownWeapon is { } weapon)
    {
        log.Write(new JsonObject
        {
            ["warning"] = "ARC does not fire: the states of its weapon's state machine, the bounce of its grenades or the launch of its homing missiles are not known",
            ["arc"] = arc.Name,
            ["state_machine"] = weapon.StateMachineClass,
        });
    }

    if (build.LacksGait(arc))
    {
        log.Write(new JsonObject
        {
            ["warning"] = "ARC walks in a simpler way and never stomps: the game data does not tell how it walks; extract the game data again",
            ["arc"] = arc.Name,
        });
    }

    if (build.LacksAttacks)
    {
        log.Write(new JsonObject
        {
            ["warning"] = "ARC does not use all its attacks: the game data has no weapon, stomp, shockwave or lasers for it; extract the game data again",
            ["arc"] = arc.Name,
        });
    }
}

foreach (ArcClass arc in raidData.UntrainedWalkers)
{
    log.Write(new JsonObject
    {
        ["warning"] = "ARC walks by the numbers in its file: the game data does not hold how it learned to walk",
        ["arc"] = arc.Name,
    });
}

foreach (ArcClass arc in raidData.MissingWalkers)
{
    log.Write(new JsonObject
    {
        ["warning"] = "ARC does not spawn: the game data has no body for it, or the map no ground for its size; extract the game data again",
        ["arc"] = arc.Name,
    });
}

if (raidData.Data.Movement.KnockbackLevels.IsEmpty)
{
    log.Write(new JsonObject { ["warning"] = "nothing pushes players: the game data holds no knockback levels", ["file"] = GameTables.KnockbackLevels });
}

if (raidData.LacksDescenderThrust)
{
    log.Write(new JsonObject
    {
        ["warning"] = "Powered Descenders can be carried but not used: the game data does not hold their thrust; extract the game data again",
        ["file"] = GameTables.GadgetItems,
    });
}

if (raidData.Data.Items.DeployableZiplines.IsEmpty)
{
    log.Write(new JsonObject
    {
        ["warning"] = "Ziplines can be carried but not put up: the game data does not hold them; extract the game data again",
        ["file"] = GameTables.DeployableZiplines,
    });
}

if (raidData.LacksFrigateWind(condition))
{
    log.Write(new JsonObject
    {
        ["warning"] = "no wind blows on the Frigate: the game data does not hold it; extract the game data again",
        ["file"] = GameTables.MapConditions,
    });
}

if (raidData.LacksFrigateContainers(condition))
{
    log.Write(new JsonObject
    {
        ["warning"] = "nobody can search the containers aboard the Frigate: the game data does not hold them; extract the game data again",
        ["file"] = GameTables.MapConditions,
    });
}

if (raidData.LacksFrigateCloudHole(condition))
{
    log.Write(new JsonObject
    {
        ["warning"] = "the Frigate leaves no hole in the clouds: the game data does not hold it; extract the game data again",
        ["file"] = GameTables.MapConditions,
    });
}

if (raidData.LacksStormHuts(condition))
{
    log.Write(new JsonObject
    {
        ["warning"] = "nobody can enter the Storm Huts: the game data does not hold all of them; extract the game data again",
        ["file"] = MapTables.Doors(raidData.Map.WorldName),
    });
}

if (raidData.LacksTowerBoxes(condition))
{
    log.Write(new JsonObject
    {
        ["warning"] = "the launch towers have no box on their roofs: the game data does not hold them; extract the game data again",
        ["file"] = MapTables.LaunchTowerBoxes(raidData.Map.WorldName),
    });
}

if (raidData.LacksFrigateCannon(condition))
{
    log.Write(new JsonObject
    {
        ["warning"] = "the Frigate has no cannon: the game data does not hold it; extract the game data again",
        ["file"] = GameTables.MapConditions,
    });
}

if (raidData.LacksReclaimers(condition))
{
    log.Write(new JsonObject
    {
        ["warning"] = "no Reclaimers come to the Frigate: the game data does not hold them; extract the game data again",
        ["file"] = GameTables.MapConditions,
    });
}

if (raidData.LacksFrigateDevices(condition))
{
    log.Write(new JsonObject
    {
        ["warning"] = "nothing reacts aboard the Frigate: the game data does not hold its power cores; extract the game data again",
        ["file"] = GameTables.MapConditions,
    });
}

if (raidData.LacksFrigateWeakPoints(condition))
{
    log.Write(new JsonObject
    {
        ["warning"] = "the panels and sealed doors aboard the Frigate stay shut: the game data does not hold their weak points; extract the game data again",
        ["file"] = GameTables.MapConditions,
    });
}

if (raidData.LacksFruitPlaces)
{
    log.Write(new JsonObject
    {
        ["warning"] = "the fruit trees bear nothing: the game data does not hold where their fruit falls from; extract the game data again",
        ["file"] = GameTables.LootContainerClasses,
    });
}

if (raidData.LacksFlashFreezes)
{
    log.Write(new JsonObject
    {
        ["warning"] = "the map has no flash freezes: the game data does not hold them; extract the game data again",
        ["file"] = MapTables.FlashFreezes(raidData.Map.WorldName),
    });
}

if (raidData.LacksSpawnedHusks)
{
    log.Write(new JsonObject
    {
        ["warning"] = "raids have only the wrecks of Rocketeers and Wasps the map itself places: the game data does not hold those of the spawners; extract the game data again",
        ["file"] = GameTables.CrashedArcs,
    });
}

RaidServer server = new(socket, connections, log, Clock, admin, () => worlds.Current, profile);
CancellationToken stopping = app.Lifetime.ApplicationStopping;
Task closingTask = StopWhenClosedAsync(app.Lifetime.StopApplication, stopping);
Task parentTask = configuration.StopOnInputClose ? StopWhenInputClosesAsync(app.Lifetime.StopApplication, stopping) : Task.CompletedTask;
try
{
    await Task.Factory.StartNew(() => server.Run(stopping), stopping, TaskCreationOptions.LongRunning, TaskScheduler.Default).ConfigureAwait(false);
}
finally
{
    await closingTask.ConfigureAwait(false);

    // A pending read of standard input cannot be cancelled; when the raid stopped for another reason, don't wait for it.
    if (parentTask.IsCompleted)
    {
        await parentTask.ConfigureAwait(false);
    }
    await app.StopAsync().ConfigureAwait(false);
}
return 0;

// One raid per process: stop once it is over, so the Host can start a fresh one.
async Task StopWhenClosedAsync(Action stop, CancellationToken cancellationToken)
{
    using PeriodicTimer timer = new(TimeSpan.FromSeconds(1));
    try
    {
        while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
        {
            if (!allocations.Closed)
            {
                continue;
            }

            log.Write("raid", "closed");
            stop();
            return;
        }
    }
    catch (OperationCanceledException)
    {
    }
}

// The Host keeps standard input open while it runs; end of input means it is gone.
async Task StopWhenInputClosesAsync(Action stop, CancellationToken cancellationToken)
{
    await using Stream input = Console.OpenStandardInput();
    byte[] buffer = new byte[256];
    try
    {
        while (await input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false) > 0)
        {
        }

        log.Write("raid", "host_gone");
        stop();
    }
    catch (OperationCanceledException)
    {
    }
}

double Clock() => 1 + Stopwatch.GetElapsedTime(started).TotalSeconds;
