using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Ares.Common.Game.Content;
using Ares.Common.GameData;
using Ares.Common.Logging;
using Ares.Host.Services;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Identity;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Matchmaking;
using Ares.Host.Services.Persistence;
using Ares.Host.Services.Players;
using Ares.Host.Services.Plugins;
using Ares.Host.Services.Routing;
using Ares.Host.Services.Social;
using Ares.Host.Services.Voice;
using Ares.Structs.Backend.Voice;
using Ares.Structs.Game;

namespace Ares.Host;

/// <summary>Composes the Host services and web server.</summary>
public static class HostApplication
{
    /// <summary>Builds the Host web application for <paramref name="configuration"/>.</summary>
    /// <param name="configuration">Validated configuration.</param>
    /// <param name="log">Structured event output.</param>
    /// <param name="gameData">
    /// The game data Host loaded at startup. The inventory catalogue is built from it and the configuration's content
    /// (<see cref="HostConfiguration.Content"/>); the three are registered as services.
    /// </param>
    /// <param name="time">Clock; the system clock by default.</param>
    /// <param name="raidStarter">Optional Raid server starter (tests); by default Host starts the configured ARES-Raid.</param>
    /// <param name="configureBuilder">Optional builder customisation (tests use an in-memory server).</param>
    /// <param name="loggerProvider">Optional framework log destination.</param>
    /// <exception cref="AresContentException">The content does not fit the game data or the stash upgrade prices.</exception>
    /// <exception cref="Ares.Common.Game.Plugins.PluginException">A plugin cannot be loaded, or threw while it started.</exception>
    public static WebApplication Build(HostConfiguration configuration, JsonEventLog log, GameDataSet gameData, TimeProvider? time = null,
        IRaidStarter? raidStarter = null, Action<WebApplicationBuilder>? configureBuilder = null, ILoggerProvider? loggerProvider = null)
    {
        ArgumentNullException.ThrowIfNull(gameData);
        time ??= TimeProvider.System;
        HostSettings settings = configuration.Settings;
        LegacyItemSkinCatalog itemSkins = configuration.GameDataDirectory is { } gameDataDir ? LegacyItemSkinCatalog.LoadFromDirectory(gameDataDir) : LegacyItemSkinCatalog.Empty;
        InventoryCatalog catalog;
        try
        {
            catalog = CheckContent(configuration.Content, gameData, settings, itemSkins);
        }
        catch (AresContentException error) when (configuration.ContentLayers is { } layers)
        {
            throw layers.Explain(error, content => CheckContent(content, gameData, settings, itemSkins));
        }

        if (configuration.Plugins is { On.Count: > 0 } or { Off.Count: > 0 })
        {
            // Only the ids: a name is its author's text, and a shared log holds this event.
            log.Write(new JsonObject
            {
                ["plugins"] = string.Join(", ", configuration.Plugins.On.Select(plugin => plugin.Manifest.Id)),
                ["plugins_off"] = string.Join(", ", configuration.Plugins.Off),
                ["plugins_with_code"] = string.Join(", ", configuration.Plugins.On.Where(plugin => plugin.Manifest.HasCode).Select(plugin => plugin.Manifest.Id)),
                ["plugin_settings"] = string.Join(", ", configuration.Plugins.On.Where(plugin => plugin.ChangedSettings > 0)
                    .Select(plugin => $"{plugin.Manifest.Id}: {plugin.ChangedSettings}")),
            });
        }

        HostPlugins plugins = HostPlugins.Load(configuration.Plugins, log);

        foreach (IGrouping<string, ContentLayerFile> layer in (configuration.ContentLayers?.Files ?? []).GroupBy(file => file.Layer))
        {
            log.Write(new JsonObject
            {
                ["content_layer"] = layer.Key,
                ["content_changes"] = string.Join(", ", layer.Select(file => $"{file.File}: {file.Changes}")),
            });
        }

        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = [] });
        builder.Logging.ClearProviders();
        if (loggerProvider is null)
        {
            builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
        }
        else
        {
            builder.Logging.AddProvider(loggerProvider);
        }

        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Limits.MaxRequestBodySize = RequestDispatcher.MaximumBodyBytes + 1;
            options.Listen(configuration.Bind, configuration.Port);
        });
        configureBuilder?.Invoke(builder);

        HostDatabase database = new(settings.MongoDbUri, settings.MongoDbDatabase);
        RaidScenarios scenarios = RaidScenarios.Of(gameData, MapConditionPlan.Of(gameData, configuration.Content.MapConditions, settings.MapConditions), settings.RaidMaps);
        if (configuration.Raids?.Lighting is { } lighting)
        {
            scenarios.RequireLighting(lighting);
        }

        if (scenarios.WithoutMap(settings.MapConditions ?? []) is { Count: > 0 } withoutMap)
        {
            log.Write(new JsonObject
            {
                ["level"] = "WARNING",
                ["map_conditions_without_map"] = string.Join(", ", withoutMap),
                ["action"] = "no map of raid-maps has them; offer one that does, or take them out of map-conditions",
            });
        }

        if (raidStarter is null && configuration.Raids is { } launch)
        {
            plugins.RaidPatches = RaidPluginCheck.Run(launch, scenarios, log);
            raidStarter = new RaidProcesses(launch, scenarios, log);
        }

        RaidFleet? raids = raidStarter is null ? null : new RaidFleet(raidStarter, settings.RaidCapacity, configuration.Raids?.Players ?? 1, time,
            settings.RaidStartAttempts, settings.OnboardingRaids);
        AccountDirectory accounts = new(database, time) { NewAccountsHaveFirstStart = settings.Onboarding && raids is not null && HasOnboardingMap(configuration, log) };
        InviteDirectory invites = new(database, time);
        FreeLoadoutConfig freeLoadout = new(configuration.Content.FreeLoadout, plugins);
        PlayerRegistry players = new(database, accounts, catalog, scenarios, raids, log, time, PartyMaxSize(settings, scenarios, log), settings.PartyConfirmSeconds, freeLoadout,
            plugins: plugins, offlineAfterSeconds: settings.OfflineAfterSeconds);
        SocialService social = new(database, accounts, players, log, time, settings.MaxBlockedPlayers);
        players.WentOffline += social.ReportOffline;
        raids?.Placed += social.RecordRaid;

        VoiceServer? voice = null;
        try
        {
            if (settings.VoicePort != 0 && settings.VoiceAddress is { } voiceAddress)
            {
                voice = new VoiceServer(configuration.Bind, settings.VoicePort, voiceAddress,
                    settings.VoiceUrl ?? string.Concat("ws", settings.PublicOrigin.AsSpan(settings.PublicOrigin.IndexOf(':', StringComparison.Ordinal)), VoiceServer.Path),
                    log, time);
            }

            database.Initialize();
            catalog.Events.Load(database);
            players.LoadReservationOwners();
        }
        catch
        {
            voice?.Dispose();
            players.Dispose();
            raids?.Dispose();
            database.Dispose();
            throw;
        }

        builder.Services.AddSingleton<HostDatabase>(_ => database);
        builder.Services.AddSingleton(gameData);
        builder.Services.AddSingleton(configuration.Content);
        builder.Services.AddSingleton(catalog);
        builder.Services.AddSingleton(itemSkins);
        builder.Services.AddSingleton(new ItemSkinRules(itemSkins));
        builder.Services.AddSingleton(catalog.Items);
        builder.Services.AddSingleton(plugins);

        builder.Services.AddSingleton(accounts);
        builder.Services.AddSingleton(invites);
        builder.Services.AddSingleton(scenarios);
        builder.Services.AddSingleton(players);
        builder.Services.AddSingleton(social);
        if (raids is not null)
        {
            builder.Services.AddSingleton(raids);
        }

        if (voice is not null)
        {
            builder.Services.AddSingleton(voice);
        }

        builder.Services.AddHostedService(_ => new InventoryReservationRecovery(players, time));
        IdentityService identity = new(settings, accounts, time);
        LauncherTokens launcherTokens = new(settings.IdentityKey ?? RandomNumberGenerator.GetBytes(32), settings.Issuer, accounts, time);
        RegistrationService registration = new(settings.Registration, accounts, new RegistrationRateLimiter(time), log);
        BackendRoutes routes = new(settings, identity, players, social, new SignInService(accounts, launcherTokens, log, time), launcherTokens, scenarios, log, time, voice, registration, database.PingAsync);
        RequestDispatcher dispatcher = new(settings, routes, identity, players, log, time);

        WebApplication app = builder.Build();
        _ = app.Services.GetRequiredService<HostDatabase>();
        app.Lifetime.ApplicationStopped.Register(() =>
        {
            voice?.Dispose();
            raids?.Dispose();
            players.Dispose();
        });
        if (voice is not null)
        {
            app.UseWebSockets();
            app.Map(VoiceServer.Path, branch => branch.Run(async context =>
            {
                if (!context.WebSockets.IsWebSocketRequest)
                {
                    context.Response.StatusCode = StatusCodes.Status400BadRequest;
                    return;
                }

                // The client asks for the "wss" subprotocol; echoing it is accepted.
                string? protocol = context.WebSockets.WebSocketRequestedProtocols.FirstOrDefault(name => name == RtcSignalling.SubProtocol);
                using WebSocket socket = await context.WebSockets.AcceptWebSocketAsync(new WebSocketAcceptContext
                {
                    SubProtocol = protocol,
                    KeepAliveInterval = TimeSpan.Zero,
                }).ConfigureAwait(false);
                await voice.ServeAsync(socket, context.Connection.RemoteIpAddress?.ToString() ?? "", context.RequestAborted).ConfigureAwait(false);
            }));
        }

        app.Run(dispatcher.HandleAsync);
        StartPlugins(plugins, app, database, voice, raids, players);
        return app;
    }

    // Starts the plugins. When one throws, Host does not start, and nothing else would dispose the application and what it only
    // disposes once it stopped.
    private static void StartPlugins(HostPlugins plugins, WebApplication app, HostDatabase database, params IDisposable?[] parts)
    {
        try
        {
            plugins.Start(app.Services, id => new PluginStore(id, database));
        }
        catch
        {
            foreach (IDisposable? part in parts)
            {
                part?.Dispose();
            }

            ((IDisposable)app).Dispose();
            throw;
        }
    }

    // Builds the item catalogue, and checks the files every Raid reads too, so a bad one stops Host before the first raid.
    private static InventoryCatalog CheckContent(AresContent content, GameDataSet gameData, HostSettings settings, LegacyItemSkinCatalog itemSkins)
    {
        InventoryCatalog catalog = new(gameData, content, settings.StashUpgrades, settings.EnvoyRotation, settings.SkillResetCoins, itemSkins);
        content.CheckItems(gameData, catalog.Items);
        _ = content.LootSpawn(gameData);
        _ = content.LootContents(gameData);
        _ = content.LootRules(gameData, catalog.Items);
        _ = content.ArcLoot(gameData, catalog.Items);
        _ = content.ArcSpawners(gameData);
        content.FieldCrafting.Check(catalog.Items);
        _ = content.VisibilityBlockers(gameData);
        content.CheckCarrying(gameData);
        _ = MapConditionPlan.Of(gameData, content.MapConditions, settings.MapConditions);
        return catalog;
    }

    // Whether the game data has the map of the onboarding raid. Without it that raid can't start, and a new account would never get past it.
    private static bool HasOnboardingMap(HostConfiguration configuration, JsonEventLog log)
    {
        if (configuration.GameDataDirectory is { } directory && GameDataDirectory.Open(directory).Contains(MapTables.Onboarding(GameNames.Maps.Onboarding)))
        {
            return true;
        }

        log.Write(new JsonObject
        {
            ["level"] = "WARNING",
            ["onboarding"] = "onboarding is on, but the game data has no map for it, so new accounts start without the onboarding raid",
            ["action"] = "extract the game data again with this version of ARES, or set onboarding to off",
        });
        return false;
    }

    // A raid refuses a party larger than its squads, so a larger setting is held to their size, and the log says so.
    private static int PartyMaxSize(HostSettings settings, RaidScenarios scenarios, JsonEventLog log)
    {
        int largest = scenarios.LargestSquad;
        if (settings.PartyMaxSize is not { } wanted)
        {
            return largest;
        }

        if (wanted > largest)
        {
            log.Write(new JsonObject
            {
                ["level"] = "WARNING",
                ["party_max_size"] = $"party-max-size is {wanted}, but a raid takes at most {largest} players as one squad",
                ["action"] = $"parties hold at most {largest}; leave party-max-size empty to follow the raids",
            });
        }

        return Math.Min(wanted, largest);
    }
}
