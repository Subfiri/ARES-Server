using System.Globalization;
using System.Net;
using Ares.Common.Archives;
using Ares.Common.CommandLine;
using Ares.Common.Endpoints;
using Ares.Common.Game;
using Ares.Common.Game.Content;
using Ares.Common.Game.Plugins;
using Ares.Common.Ipfs;
using Ares.Common.Security;
using Ares.Host.Services;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Persistence;
using Ares.Structs.Core;

namespace Ares.Host;

/// <summary>Everything Host needs to start, read from its configuration file and command-line overrides.</summary>
public sealed record HostConfiguration
{
    // The token file Host makes next to the configuration file when session-control-token-file names none.
    private const string OwnTokenFile = "operator-token";

    /// <summary>Command-line help.</summary>
    public static string Usage => HostOptions.Usage;

    /// <summary>Absolute path of the loaded configuration file.</summary>
    public string? ConfigurationFile { get; private init; }

    /// <summary>Validated service settings.</summary>
    public required HostSettings Settings { get; init; }

    /// <summary>Listen address.</summary>
    public required IPAddress Bind { get; init; }

    /// <summary>Listen port.</summary>
    public required int Port { get; init; }

    /// <summary>
    /// Loopback port of the operator command API (<see cref="HostAdminApi"/>), or 0 when it is off. It serves only with
    /// <see cref="Raids"/>, whose operator token it requires.
    /// </summary>
    public int AdminPort { get; private init; }

    /// <summary>Whether non-loopback clients were explicitly allowed.</summary>
    public bool AllowNetworkClients { get; private init; }

    /// <summary>How Host starts Raid servers, or null to keep matchmaking in MATCHING.</summary>
    public RaidLaunch? Raids { get; private init; }

    /// <summary>
    /// Absolute path of the game data folder (<c>game-data-dir</c>), or null when it is not set. Host loads it at
    /// startup and refuses to start without it; it also passes it to every Raid it starts.
    /// </summary>
    public string? GameDataDirectory { get; init; }

    /// <summary>The ARES content Host serves, from the content folder (<c>content-dir</c>) with the plugins' and the operator's changes (<c>my-changes-dir</c>) on top.</summary>
    public required AresContent Content { get; init; }

    /// <summary>How <see cref="Content"/> was merged, or null when it was loaded as it is.</summary>
    public ContentLayers? ContentLayers { get; init; }

    /// <summary>
    /// The operator's plugins (<c>plugins-dir</c>, <c>plugins-off</c>). Their content is part of <see cref="Content"/>. When one has code,
    /// these are the copies in the <see cref="RunFolder"/>.
    /// </summary>
    public InstalledPlugins Plugins { get; init; } = new([], []);

    /// <summary>The folder with the merged content and the copies of the plugins. Host keeps it for itself until it is disposed.</summary>
    public RunFolder? RunFolder { get; private init; }

    /// <summary>Optional structured log file, independent of terminal output.</summary>
    public string? LogFile { get; private init; }

    /// <summary>Settings the configuration file leaves out, which take their defaults.</summary>
    public IReadOnlyList<string> MissingSettings { get; private init; } = [];

    /// <summary>Operator console mode.</summary>
    public string ConsoleMode { get; private init; } = "auto";

    /// <summary>Loads configuration, applies command-line overrides, validates settings and reads key files.</summary>
    /// <exception cref="CommandLineException">Invalid usage, or missing or wrong archive keys.</exception>
    public static HostConfiguration Parse(IReadOnlyList<string> args)
    {
        return Parse(args, GameBuild.ArchiveKeysSha256);
    }

    /// <summary>Loads configuration and verifies archive keys against the supplied fingerprint.</summary>
    /// <param name="args">The command line.</param>
    /// <param name="archiveKeysSha256">The fingerprint of the keys.</param>
    /// <param name="workingDirectory">The working directory; null for the one of this process.</param>
    /// <param name="programDirectory">The folder ARES-Host is in; null for the one of this process.</param>
    internal static HostConfiguration Parse(IReadOnlyList<string> args, string archiveKeysSha256, string? workingDirectory = null, string? programDirectory = null)
    {
        programDirectory ??= AppContext.BaseDirectory;
        CommandLineArguments arguments = CommandLineArguments.Parse(args, HostOptions.Flags);
        if (arguments.HelpRequested)
        {
            throw new HelpRequestedException();
        }

        if (arguments.VersionRequested)
        {
            throw new VersionRequestedException();
        }

        HostConfigurationFile file = HostConfigurationFile.Load(arguments, workingDirectory ?? Environment.CurrentDirectory, programDirectory);
        RunFolder runFolder = new(file.Path);
        try
        {
            return Read(file, runFolder, archiveKeysSha256, programDirectory);
        }
        catch
        {
            runFolder.Dispose();
            throw;
        }
    }

    private static HostConfiguration Read(HostConfigurationFile file, RunFolder runFolder, string archiveKeysSha256, string programDirectory)
    {
        int port = file.GetInt32(HostOptions.Port);
        string bindText = file.GetString(HostOptions.Bind)!;
        bool allowNetwork = file.GetBoolean(HostOptions.AllowNetworkClients);
        string? publicOrigin = EmptyToNull(file.GetString(HostOptions.PublicOrigin));
        string serverName = file.GetString(HostOptions.ServerName)!;
        string motd = file.GetString(HostOptions.Motd)!;
        string gameBuild = EmptyToNull(file.GetString(HostOptions.GameBuildId)) ?? HostOptions.GameBuildId.Default!;
        int raidCapacity = file.GetInt32(HostOptions.RaidCapacity);
        string onboardingText = file.GetString(HostOptions.Onboarding)!;
        int onboardingRaids = file.GetInt32(HostOptions.OnboardingRaids);
        string? raidExecutable = file.GetPath(HostOptions.RaidExecutable) ?? RaidOfDownload(programDirectory);
        string? controlTokenFile = file.GetPath(HostOptions.SessionControlTokenFile);
        int raidPlayers = file.GetInt32(HostOptions.RaidPlayers);
        int? raidFillSeconds = EmptyToNull(file.GetString(HostOptions.RaidFillSeconds)) is null ? null : file.GetInt32(HostOptions.RaidFillSeconds);
        int raidStartAttempts = file.GetInt32(HostOptions.RaidStartAttempts);
        int raidPort = file.GetInt32(HostOptions.RaidPort);
        int raidControlPort = file.GetInt32(HostOptions.RaidControlPort);
        int adminPort = file.GetInt32(HostOptions.AdminPort);
        string[] raidMaps = (file.GetString(HostOptions.RaidMaps) ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        string[] mapConditions = (file.GetString(HostOptions.MapConditions) ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        string? raidLighting = EmptyToNull(file.GetString(HostOptions.RaidLighting));
        int lootCullDistance = file.GetInt32(HostOptions.LootCullDistance);
        int extractionSeconds = file.GetInt32(HostOptions.ExtractionSeconds);
        int extractionReadySeconds = file.GetInt32(HostOptions.ExtractionReadySeconds);
        int exploitTrapResetSeconds = file.GetInt32(HostOptions.ExploitTrapResetSeconds);
        int hatchOpenSeconds = file.GetInt32(HostOptions.HatchOpenSeconds);
        int overweightSlowdownPercent = file.GetInt32(HostOptions.OverweightSlowdownPercent);
        int shieldSkillSlowdownPercent = file.GetInt32(HostOptions.ShieldSkillSlowdownPercent);
        double gearWearRate = file.GetDouble(HostOptions.GearWearRate);
        int raidStartElapsedSeconds = file.GetInt32(HostOptions.RaidStartElapsedSeconds);
        string? gameDataDirectory = file.GetPath(HostOptions.GameDataDirectory);
        string? contentDirectory = file.GetPath(HostOptions.ContentDirectory);
        string? changesDirectory = OperatorFolder(file, HostOptions.ChangesDirectory);
        string? pluginsDirectory = OperatorFolder(file, HostOptions.PluginsDirectory);
        string[] pluginsOff = (file.GetString(HostOptions.PluginsOff) ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        string? authKeyFile = file.GetPath(HostOptions.AuthKeyFile);
        IReadOnlyList<string> archiveKeySources = file.GetSources(HostOptions.ArchiveKeysFile) is { Count: > 0 } sources
            ? sources
            : throw new CommandLineException("archive-keys-file must not be empty");
        string? mongoUriFile = file.GetPath(HostOptions.MongoDbUriFile);
        string mongoDatabase = file.GetString(HostOptions.MongoDbDatabase)!;
        string? mongoUri = EmptyToNull(file.GetString(HostOptions.MongoDbUri));
        if (mongoUriFile is not null)
        {
            try
            {
                mongoUri = File.ReadAllText(mongoUriFile).Trim();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                throw new CommandLineException("Cannot read mongodb-uri-file");
            }
        }

        if (string.IsNullOrEmpty(mongoUri))
        {
            throw new CommandLineException("MongoDB connection requires mongodb-uri or mongodb-uri-file");
        }

        try
        {
            HostDatabase.ValidateConfiguration(mongoUri, mongoDatabase);
        }
        catch (ArgumentException error)
        {
            throw new CommandLineException(error.Message);
        }

        string? stashUpgradeCoins = EmptyToNull(file.GetString(HostOptions.StashUpgradeCoins));
        string? bonusStashUpgradeValue = EmptyToNull(file.GetString(HostOptions.BonusStashUpgradeValue));
        string envoyRotationStart = EmptyToNull(file.GetString(HostOptions.EnvoyRotationStart)) ?? HostOptions.EnvoyRotationStart.Default!;
        int envoyRotationDays = file.GetInt32(HostOptions.EnvoyRotationDays);
        int skillResetCoins = file.GetInt32(HostOptions.SkillResetCoins);
        if (skillResetCoins is < 0 or > 1_000_000)
        {
            throw new CommandLineException("--skill-reset-coins must be 0-1000000");
        }

        IReadOnlyDictionary<string, bool> clientFeatureFlags = ReadClientFeatureFlags(file.GetString(HostOptions.ClientFeatureFlags) ?? "");
        int voicePort = file.GetInt32(HostOptions.VoicePort);
        if (voicePort is < 0 or > 65535)
        {
            throw new CommandLineException("--voice-port must be 0-65535");
        }

        string? voiceAddressText = EmptyToNull(file.GetString(HostOptions.VoiceAddress));
        string? voiceUrl = EmptyToNull(file.GetString(HostOptions.VoiceUrl));
        if (voiceUrl is not null && (!Uri.TryCreate(voiceUrl, UriKind.Absolute, out Uri? voiceUri) || voiceUri.Host.Length == 0))
        {
            throw new CommandLineException("--voice-url must be an absolute URL");
        }

        int? partyMaxSize = EmptyToNull(file.GetString(HostOptions.PartyMaxSize)) is null ? null : file.GetInt32(HostOptions.PartyMaxSize);
        if (partyMaxSize is < 1 or > 100)
        {
            throw new CommandLineException("--party-max-size must be 1-100");
        }

        int partyConfirmSeconds = file.GetInt32(HostOptions.PartyConfirmSeconds);
        if (partyConfirmSeconds is < 5 or > 600)
        {
            throw new CommandLineException("--party-confirm-seconds must be 5-600");
        }

        int offlineAfterSeconds = file.GetInt32(HostOptions.OfflineAfterSeconds);
        if (offlineAfterSeconds is < 15 or > 600)
        {
            throw new CommandLineException("--offline-after-seconds must be 15-600");
        }

        int maxBlockedPlayers = file.GetInt32(HostOptions.MaxBlockedPlayers);
        if (maxBlockedPlayers is < 0 or > 10000)
        {
            throw new CommandLineException("--max-blocked-players must be 0-10000");
        }

        string registrationText = file.GetString(HostOptions.Registration)!;
        if (!RegistrationModes.TryParse(registrationText, out RegistrationMode registration))
        {
            throw new CommandLineException("--registration must be off, invite or open");
        }

        string consoleMode = file.GetString(HostOptions.Console)!;
        string? logFile = file.GetPath(HostOptions.LogFile);
        file.RejectUnknown();
        if (consoleMode is not ("auto" or "interactive" or "plain" or "json"))
        {
            throw new CommandLineException("--console must be auto, interactive, plain or json");
        }

        if (port is < 1 or > 65535)
        {
            throw new CommandLineException("--port must be 1-65535");
        }

        if (adminPort is < 0 or > 65535 || adminPort == port || adminPort >= raidControlPort && adminPort < (long)raidControlPort + raidCapacity + onboardingRaids)
        {
            throw new CommandLineException("--admin-port must be 0-65535, not --port and not in the --raid-control-port range, which has one port for each raid of --raid-capacity and --onboarding-raids");
        }

        if (serverName.Length > 64 || motd.Length > 200 || gameBuild.Length == 0 || !gameBuild.All(char.IsAsciiDigit))
        {
            throw new CommandLineException("Invalid --server-name/--motd/--game-build");
        }

        if (raidCapacity is < 0 or > 10000)
        {
            throw new CommandLineException("Invalid --raid-capacity");
        }

        if (onboardingRaids is < 1 or > 1000)
        {
            throw new CommandLineException("--onboarding-raids must be 1-1000");
        }

        bool onboarding = onboardingText switch
        {
            "on" => true,
            "off" => false,
            _ => throw new CommandLineException("--onboarding must be on or off"),
        };
        if (raidStartAttempts is < 1 or > 100)
        {
            throw new CommandLineException("--raid-start-attempts must be 1-100");
        }

        if (!IPAddress.TryParse(bindText, out IPAddress? bind))
        {
            throw new CommandLineException("--bind must be an IP address");
        }

        if (!IPAddress.IsLoopback(bind) && !allowNetwork)
        {
            throw new CommandLineException("Non-loopback --bind requires --allow-network-clients");
        }

        string origin = publicOrigin ?? $"http://127.0.0.1:{port.ToString(CultureInfo.InvariantCulture)}";
        if (!Uri.TryCreate(origin, UriKind.Absolute, out Uri? originUri) || originUri.Scheme != "http" || originUri.Host.Length == 0
            || originUri.Port != port || originUri.AbsolutePath is not ("" or "/") || originUri.Query.Length > 0
            || originUri.Fragment.Length > 0 || originUri.UserInfo.Length > 0 || !originUri.Authority.Contains(':', StringComparison.Ordinal))
        {
            throw new CommandLineException("--public-origin must be http://host:<--port> with no path");
        }

        if (!Loopback.IsLoopbackHost(originUri.Host) && !allowNetwork)
        {
            throw new CommandLineException("A non-loopback --public-origin requires --allow-network-clients");
        }

        (InstalledPlugins plugins, ContentLayers layers) = ReadLayers(contentDirectory, pluginsDirectory, pluginsOff, changesDirectory, runFolder);
        AresContent content = layers.Load();
        RaidSettings raidSettings = ReadRaidSettings(lootCullDistance, extractionSeconds, extractionReadySeconds, exploitTrapResetSeconds, hatchOpenSeconds,
            overweightSlowdownPercent, shieldSkillSlowdownPercent, gearWearRate, raidStartElapsedSeconds);
        RaidLaunch? raids = ReadRaidLaunch(raidExecutable, controlTokenFile, Path.Combine(Path.GetDirectoryName(file.Path)!, OwnTokenFile), raidCapacity + onboardingRaids, raidPlayers, raidFillSeconds, raidPort, raidControlPort, raidLighting,
            raidSettings, gameDataDirectory, content.Directory, bind, originUri.Host, port);
        if (raids is not null && voicePort >= raidPort && voicePort < raidPort + raidCapacity + onboardingRaids)
        {
            throw new CommandLineException("--voice-port must not be in the --raid-port range, which has one port for each raid of --raid-capacity and --onboarding-raids");
        }

        if (plugins.On.Any(plugin => plugin.Manifest.HasSource))
        {
            plugins = PluginCompiler.Compile(plugins, Path.GetDirectoryName(raids?.Executable));
        }

        if (raids is not null && plugins.On.Any(plugin => plugin.Manifest.Raid is not null))
        {
            raids = raids with { PluginsDirectory = runFolder.Plugins, HasPatches = plugins.On.Any(HarmonyUse.InRaids) };
        }

        StashUpgradePrices stashUpgrades = ReadStashUpgrades(content.Stash, stashUpgradeCoins, bonusStashUpgradeValue);
        EnvoyRotation envoyRotation = ReadEnvoyRotation(envoyRotationStart, envoyRotationDays);
        byte[]? identityKey = authKeyFile is null ? null : ReadIdentityKey(authKeyFile);
        ArchiveKeys archiveKeys = ReadArchiveKeys(archiveKeySources, archiveKeysSha256);

        return new HostConfiguration
        {
            ConfigurationFile = file.Path,
            MissingSettings = file.Missing(),
            Settings = new HostSettings
            {
                ServerName = serverName,
                Motd = motd,
                GameBuild = gameBuild,
                RaidCapacity = raidCapacity,
                Onboarding = onboarding,
                OnboardingRaids = onboardingRaids,
                RaidStartAttempts = raidStartAttempts,
                PublicOrigin = origin.TrimEnd('/'),
                IdentityKey = identityKey,
                ArchiveKeys = archiveKeys,
                MongoDbUri = mongoUri,
                MongoDbDatabase = mongoDatabase,
                StashUpgrades = stashUpgrades,
                EnvoyRotation = envoyRotation,
                SkillResetCoins = skillResetCoins,
                ClientFeatureFlags = clientFeatureFlags,
                VoicePort = voicePort,
                VoiceAddress = voicePort == 0 ? null : ReadVoiceAddress(voiceAddressText ?? originUri.Host),
                VoiceUrl = voiceUrl,
                RaidMaps = raidMaps,
                MapConditions = mapConditions switch
                {
                    [] => null,
                    [var only] when only.Equals("none", StringComparison.OrdinalIgnoreCase) => [],
                    _ => mapConditions,
                },
                PartyMaxSize = partyMaxSize,
                PartyConfirmSeconds = partyConfirmSeconds,
                OfflineAfterSeconds = offlineAfterSeconds,
                MaxBlockedPlayers = maxBlockedPlayers,
                Registration = registration,
            },
            ConsoleMode = consoleMode,
            LogFile = logFile,
            Bind = bind,
            Port = port,
            AdminPort = adminPort,
            AllowNetworkClients = allowNetwork,
            Raids = raids,
            GameDataDirectory = gameDataDirectory is null ? null : Path.GetFullPath(gameDataDirectory),
            Content = content,
            ContentLayers = layers,
            Plugins = plugins,
            RunFolder = runFolder,
        };
    }

    // Finds the plugins and copies those to run, and lists what is merged into the content. Takes the run folder if one of the two writes to it.
    private static (InstalledPlugins Plugins, ContentLayers Layers) ReadLayers(string? contentDirectory, string? pluginsDirectory, string[] pluginsOff,
        string? changesDirectory, RunFolder runFolder)
    {
        InstalledPlugins installed = InstalledPlugins.Load(pluginsDirectory, pluginsOff);
        ContentLayer? own = changesDirectory is null ? null : new ContentLayer("my-changes", changesDirectory) { OtherFolder = PluginCopies.ChangesFolder };
        List<ContentLayer> changes = [.. installed.On.Select(plugin => plugin.Content)];
        if (own is not null)
        {
            changes.Add(own);
        }

        runFolder.Take(installed.On.Any(plugin => plugin.Manifest.HasCode)
            || changes.Any(layer => Directory.Exists(layer.Directory) && Directory.EnumerateFiles(layer.Directory, "*.json", SearchOption.AllDirectories).Any()));
        return (PluginCopies.Write(installed, own, runFolder.Plugins), new ContentLayers(contentDirectory, changes, runFolder.Content));
    }

    private static string? EmptyToNull(string? value) => value == "" ? null : value;

    // A folder of the operator's. At its default place it may be missing, but one somebody named and that is not there is a mistake.
    private static string? OperatorFolder(HostConfigurationFile file, HostOption option)
    {
        if (file.GetPath(option) is not { } path)
        {
            return null;
        }

        string folder = Path.GetFullPath(path);
        return Directory.Exists(folder) || file.GetString(option) == option.Default ? folder
            : throw new AresContentException($"The folder {folder} ({option.Key}) does not exist.");
    }

    // An IPv4 literal, or a name resolved once at startup.
    private static IPAddress ReadVoiceAddress(string host)
    {
        if (IPAddress.TryParse(host, out IPAddress? literal))
        {
            return literal.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? literal
                : throw new CommandLineException("--voice-address must be an IPv4 address or a name with one");
        }

        try
        {
            return Dns.GetHostAddresses(host).FirstOrDefault(address => address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                ?? throw new CommandLineException($"--voice-address: {host} has no IPv4 address");
        }
        catch (System.Net.Sockets.SocketException)
        {
            throw new CommandLineException($"--voice-address: cannot resolve {host}");
        }
    }

    // "name, !other": name on, other off; the game's flag names are lowercase snake case.
    private static Dictionary<string, bool> ReadClientFeatureFlags(string text)
    {
        Dictionary<string, bool> flags = new(StringComparer.Ordinal);
        foreach (string part in text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            bool enabled = !part.StartsWith('!');
            string name = enabled ? part : part[1..];
            if (name.Length is 0 or > 128 || !name.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '_'))
            {
                throw new CommandLineException("--client-feature-flags expects flag names of lowercase letters, digits and _, each optionally prefixed with !");
            }

            flags[name] = enabled;
        }

        return flags;
    }

    // The stash upgrade prices: the content's own where a setting is empty.
    private static StashUpgradePrices ReadStashUpgrades(StashContent stash, string? coinsText, string? bonusText)
    {
        IReadOnlyList<long> coins = coinsText is null ? StashUpgradePrices.Of(stash).Coins : ReadCoins(coinsText, stash.Tiers.Count - 1);
        return new StashUpgradePrices(stash, coins, bonusText is null ? null : ReadBonus(bonusText, stash.BonusTiers.Count - 1));

        static long[] ReadCoins(string text, int expected)
        {
            long[] coins = ReadPrices(text);
            return coins.Length == expected && coins.All(price => price >= 0)
                ? coins
                : throw new CommandLineException($"--stash-upgrade-coins expects {expected} comma-separated coin prices of zero or more");
        }

        static long[] ReadBonus(string text, int expected)
        {
            long[] bonus = ReadPrices(text);
            return bonus.Length == expected && bonus.All(value => value > 0)
                ? bonus
                : throw new CommandLineException($"--bonus-stash-upgrade-value expects {expected} comma-separated positive scrap values");
        }

        static long[] ReadPrices(string text) =>
            [.. text.Split(',', StringSplitOptions.TrimEntries).Select(part => long.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out long price) ? price : -1)];
    }

    private static EnvoyRotation ReadEnvoyRotation(string start, int days)
    {
        if (!DateTimeOffset.TryParse(start, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTimeOffset anchor))
        {
            throw new CommandLineException("--envoy-rotation-start expects a UTC time such as 2026-05-19T13:00Z");
        }

        return days is >= 1 and <= 365 ? new EnvoyRotation(anchor, TimeSpan.FromDays(days))
            : throw new CommandLineException("--envoy-rotation-days must be 1 to 365");
    }

    private static RaidSettings ReadRaidSettings(int lootCullDistance, int extractionSeconds, int extractionReadySeconds, int exploitTrapResetSeconds,
        int hatchOpenSeconds, int overweightSlowdownPercent, int shieldSkillSlowdownPercent, double gearWearRate, int startElapsedSeconds)
    {
        if (gearWearRate is < 0 or > RaidSettings.MaxGearWearRate)
        {
            throw new CommandLineException($"--{HostOptions.GearWearRate.Key} must be from 0 to {RaidSettings.MaxGearWearRate}");
        }

        if (startElapsedSeconds is < 0 or > RaidSettings.MaxStartElapsedSeconds)
        {
            throw new CommandLineException($"--{HostOptions.RaidStartElapsedSeconds.Key} must be from 0 to {RaidSettings.MaxStartElapsedSeconds}");
        }

        if (lootCullDistance < 1)
        {
            throw new CommandLineException("--loot-cull-distance must be at least 1");
        }

        if (exploitTrapResetSeconds < 0)
        {
            throw new CommandLineException("--exploit-trap-reset-seconds must be 0 or more");
        }

        if (hatchOpenSeconds < 1)
        {
            throw new CommandLineException("--hatch-open-seconds must be at least 1");
        }

        if (overweightSlowdownPercent is < 0 or > 90)
        {
            throw new CommandLineException("--overweight-slowdown-percent must be from 0 to 90");
        }

        if (shieldSkillSlowdownPercent is < 0 or > 100)
        {
            throw new CommandLineException("--shield-skill-slowdown-percent must be from 0 to 100");
        }

        return extractionSeconds >= 0 && extractionReadySeconds >= 0
            ? new RaidSettings(lootCullDistance, extractionSeconds, extractionReadySeconds, exploitTrapResetSeconds, hatchOpenSeconds)
            {
                OverweightSlowdownPercent = overweightSlowdownPercent,
                ShieldSkillSlowdownPercent = shieldSkillSlowdownPercent,
                GearWearRate = gearWearRate,
                StartElapsedSeconds = startElapsedSeconds,
            }
            : throw new CommandLineException("--extraction-seconds and --extraction-ready-seconds must be 0 or more");
    }

    // A download of ARES holds the programs in folders next to each other. Null when ARES-Raid is not there.
    private static string? RaidOfDownload(string programDirectory)
    {
        string path = Path.GetFullPath(Path.Combine("..", "ARES-Raid", OperatingSystem.IsWindows() ? "ARES-Raid.exe" : "ARES-Raid"), programDirectory);
        return File.Exists(path) ? path : null;
    }

    private static RaidLaunch? ReadRaidLaunch(string? executable, string? tokenFile, string ownTokenFile, int capacity, int players, int? fillSeconds, int gamePort,
        int controlPort, string? lighting, RaidSettings settings, string? gameDataDirectory, string contentDirectory, IPAddress bind, string advertiseHost, int hostPort)
    {
        if (players < 1)
        {
            throw new CommandLineException("--raid-players must be at least 1");
        }

        if (fillSeconds is < 0 or > RaidSettings.MaxStartElapsedSeconds)
        {
            throw new CommandLineException($"--raid-fill-seconds must be from 0 to {RaidSettings.MaxStartElapsedSeconds}");
        }

        int last = capacity - 1;
        if (gamePort < 1 || (long)gamePort + last > 65535 || controlPort < 1 || (long)controlPort + last > 65535)
        {
            throw new CommandLineException("--raid-port and --raid-control-port must leave one port from 1 to 65535 for each raid of --raid-capacity and --onboarding-raids");
        }

        if (hostPort >= controlPort && hostPort <= (long)controlPort + last)
        {
            throw new CommandLineException("--raid-control-port range must not include the Host --port; it has one port for each raid of --raid-capacity and --onboarding-raids");
        }

        if (executable is null)
        {
            return tokenFile is null ? null
                : throw new CommandLineException("session-control-token-file is for raids, and raid-executable is not set");
        }

        string fullExecutable = Path.GetFullPath(executable);
        if (!File.Exists(fullExecutable))
        {
            throw new CommandLineException($"raid-executable not found: {fullExecutable}");
        }

        try
        {
            string fullTokenFile = Path.GetFullPath(tokenFile ?? ownTokenFile);
            string token = tokenFile is null ? SecretFiles.ReadOrMakeOperatorToken(fullTokenFile) : SecretFiles.ReadOperatorToken(fullTokenFile);
            return new RaidLaunch(fullExecutable, fullTokenFile, token, bind,
                ConnectionHost.Validate(advertiseHost), gamePort, controlPort, players, fillSeconds, lighting, settings,
                gameDataDirectory is null ? null : Path.GetFullPath(gameDataDirectory), contentDirectory);
        }
        catch (Exception error) when (error is IOException or ArgumentException or UnauthorizedAccessException)
        {
            throw new CommandLineException(error.Message);
        }
    }

    private static ArchiveKeys ReadArchiveKeys(IReadOnlyList<string> sources, string expectedSha256)
    {
        try
        {
            return ArchiveKeysLoader.Load(sources, expectedSha256, requireTocKey: false, ArchiveKeysLoader.DefaultCacheFile(GameBuild.SteamBuildId)).Keys;
        }
        catch (ArchiveKeysException error)
        {
            throw new CommandLineException(
                $"ARES-Host needs the game's archive keys for Steam build {GameBuild.SteamBuildId}. Set archive-keys-file to the ipfs:// address posted for this build: {error.Message}");
        }
    }

    private static byte[] ReadIdentityKey(string path)
    {
        try
        {
            return SecretFiles.ReadKey(path);
        }
        catch (Exception error) when (error is IOException or ArgumentException or UnauthorizedAccessException)
        {
            throw new CommandLineException(error.Message);
        }
    }
}
