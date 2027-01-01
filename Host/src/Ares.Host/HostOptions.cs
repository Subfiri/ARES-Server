using System.Globalization;
using Ares.Common.Game;
using Ares.Host.Services;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Bootstrap;
using Ares.Structs.Core;

namespace Ares.Host;

/// <summary>One Host option: its key (in ares-host.conf and as <c>--key</c>), its argument and its help.</summary>
/// <param name="Key">Setting key.</param>
/// <param name="Argument">Argument placeholder shown in the help; empty for a flag.</param>
/// <param name="Help">One-line description.</param>
/// <param name="Default">Value used when neither the file nor the command line sets it.</param>
/// <param name="DefaultNote">Shown in the help instead of a value when the default is not a plain value.</param>
internal sealed record HostOption(string Key, string Argument, string Help, string? Default = null, string? DefaultNote = null)
{
    /// <summary>Whether the option takes no argument.</summary>
    internal bool IsFlag => Argument.Length == 0;

    /// <summary>The option's help line.</summary>
    internal string HelpLine
    {
        get
        {
            string name = IsFlag ? $"--{Key}" : $"--{Key} {Argument}";
            string suffix = DefaultNote is not null ? $" (default: {DefaultNote})"
                : string.IsNullOrEmpty(Default) ? ""
                : $" (default {Default})";
            return $"  {name,-33} {Help}{suffix}";
        }
    }
}

/// <summary>Every Host option, in help order: the single definition of keys, defaults and help.</summary>
internal static class HostOptions
{
    internal static HostOption Config { get; } = new("config", "<path>", "Configuration file, which must exist (default ares-host.conf in the working directory or next to ARES-Host; copy it from ares-host.conf.dist)");
    internal static HostOption Port { get; } = new("port", "<n>", "Listen port", "18080");
    internal static HostOption Bind { get; } = new("bind", "<ip>", "Listen address; non-loopback requires --allow-network-clients", "127.0.0.1");
    internal static HostOption PublicOrigin { get; } = new("public-origin", "<http://host:port>", "Origin players configure; also the token issuer",
        DefaultNote: "http://127.0.0.1:<port>");
    internal static HostOption AllowNetworkClients { get; } = new("allow-network-clients", "", "Serve players beyond this machine (plain HTTP; trust unverified)");
    internal static HostOption MongoDbUri { get; } = new("mongodb-uri", "<uri>", "MongoDB connection URI");
    internal static HostOption MongoDbUriFile { get; } = new("mongodb-uri-file", "<path>", "Private URI file; takes precedence over mongodb-uri");
    internal static HostOption MongoDbDatabase { get; } = new("mongodb-database", "<name>", "Database for this Host/private server", "ares_host");
    internal static HostOption RaidExecutable { get; } = new("raid-executable", "<path>", "ARES-Raid executable Host starts for matchmaking",
        DefaultNote: "the one in ../ARES-Raid, seen from ARES-Host; without it tickets stay MATCHING");
    internal static HostOption SessionControlTokenFile { get; } = new("session-control-token-file", "<f>", "Operator token Host shares with the Raid servers it starts",
        DefaultNote: "operator-token next to the configuration file, which Host makes");
    internal static HostOption RaidPlayers { get; } = new("raid-players", "<n>", "Most players in one raid, across every party", "16");
    internal static HostOption RaidFillSeconds { get; } = new("raid-fill-seconds", "<n>",
        "Seconds after a raid's first party during which other parties may join, 0 to 1800; never longer than the game lets them",
        DefaultNote: "as long as the game lets them");
    internal static HostOption RaidStartAttempts { get; } = new("raid-start-attempts", "<n>",
        "Failed starts in a row of a ticket's raid after which its matchmaking fails, 1 to 100", Text(HostSettings.DefaultRaidStartAttempts));
    internal static HostOption RaidPort { get; } = new("raid-port", "<n>", "UDP game port of the first raid; each further raid uses the next port", "7777");
    internal static HostOption RaidControlPort { get; } = new("raid-control-port", "<n>", "Loopback allocation API port of the first raid, counted the same way", "17778");
    internal static HostOption AdminPort { get; } = new("admin-port", "<n>",
        "Loopback port of the operator command API (runs any console command; needs the operator token); 0 turns it off", "18082");
    internal static HostOption RaidMaps { get; } = new("raid-maps", "<list>", "Maps players can choose, comma-separated", DefaultNote: "every raid map in the game data");
    internal static HostOption MapConditions { get; } = new("map-conditions", "<list>", "Map conditions to offer, comma-separated, or none",
        DefaultNote: "the schedule of map-conditions.json");
    internal static HostOption RaidLighting { get; } = new("raid-lighting", "<tag>", "Lighting of every raid whose map has it, except under a map condition with its own",
        DefaultNote: "picked by the map's weights");
    internal static HostOption LootCullDistance { get; } = new("loot-cull-distance", "<cm>", "Distance within which a loot container is relevant to a player",
        Text(RaidSettings.DefaultLootCullDistance));
    internal static HostOption ExtractionSeconds { get; } = new("extraction-seconds", "<n>", "Seconds an elevator, metro or airshaft stays ready before it leaves on its own",
        Text(RaidSettings.DefaultExtractionSeconds));
    internal static HostOption ExtractionReadySeconds { get; } = new("extraction-ready-seconds", "<n>",
        "Seconds from the end of the call of an elevator, metro or airshaft to its doors opening, at least its arrival time",
        Text(RaidSettings.DefaultExtractionReadySeconds));
    internal static HostOption ExploitTrapResetSeconds { get; } = new("exploit-trap-reset-seconds", "<n>",
        "Seconds a locked room's anti-exploit jets keep firing after the last player left, 0 to turn the trap off", Text(RaidSettings.DefaultExploitTrapResetSeconds));
    internal static HostOption HatchOpenSeconds { get; } = new("hatch-open-seconds", "<n>", "Seconds an unlocked raider hatch stays open",
        Text(RaidSettings.DefaultHatchOpenSeconds));
    internal static HostOption OverweightSlowdownPercent { get; } = new("overweight-slowdown-percent", "<n>",
        "Speed lost from the carrying limit on, in percent; the slower stamina recharge there is the same from 1 to 90, 0 turns all effects of carrying too much off", Text(RaidSettings.DefaultOverweightSlowdownPercent));
    internal static HostOption ShieldSkillSlowdownPercent { get; } = new("shield-skill-slowdown-percent", "<n>",
        "Share of a shield's slowdown left with the skill Used To The Weight, in percent", Text(RaidSettings.DefaultShieldSkillSlowdownPercent));
    internal static HostOption GearWearRate { get; } = new("gear-wear-rate", "<n>",
        "How fast weapons, shields and tools wear in raids, 0 to 100: 1 is official, 0 never, 2 twice as fast",
        RaidSettings.DefaultGearWearRate.ToString(CultureInfo.InvariantCulture));
    internal static HostOption RaidStartElapsedSeconds { get; } = new("raid-start-elapsed-seconds", "<n>",
        "Seconds every raid has already run when it starts, its sky and elevators included, 0 to 1800; for trying out the end of a raid", "0");
    internal static HostOption GameDataDirectory { get; } = new("game-data-dir", "<dir>",
        "Folder with the game data written by ARES-GameDataExtract; required, Host and every raid load it", "gamedata");
    internal static HostOption ContentDirectory { get; } = new("content-dir", "<dir>",
        "Folder with the ARES content files (ARES ships content/), passed to every raid", "content");
    internal static HostOption ChangesDirectory { get; } = new("my-changes-dir", "<dir>",
        "Folder with your changes to the content files; ARES never writes to it", "my-changes");
    internal static HostOption PluginsDirectory { get; } = new("plugins-dir", "<dir>",
        "Folder with the plugins, each in a folder of its own; ARES never writes to it", "plugins");
    internal static HostOption PluginsOff { get; } = new("plugins-off", "<list>", "Ids of the plugins to leave out, comma-separated", DefaultNote: "none");
    internal static HostOption StashUpgradeCoins { get; } = new("stash-upgrade-coins", "<list>", "Coin price of each stash upgrade, comma-separated from the first",
        DefaultNote: "the game's prices");
    internal static HostOption BonusStashUpgradeValue { get; } = new("bonus-stash-upgrade-value", "<list>",
        "Scrap value of each Bonus stash upgrade at the Nomadic Envoys, comma-separated from the first", DefaultNote: "the content's values");
    internal static HostOption EnvoyRotationStart { get; } = new("envoy-rotation-start", "<time>",
        "UTC start of the Nomadic Envoys window that sells the first week of envoy-offers.json", EnvoyRotation.DefaultStart.ToString("yyyy-MM-ddTHH:mmZ", CultureInfo.InvariantCulture));
    internal static HostOption EnvoyRotationDays { get; } = new("envoy-rotation-days", "<n>", "Days each Nomadic Envoys week is on sale",
        Text((int)EnvoyRotation.DefaultPeriod.TotalDays));
    internal static HostOption SkillResetCoins { get; } = new("skill-reset-coins", "<n>", "Coins a skill tree reset costs per point spent, 0 for free",
        HostSettings.DefaultSkillResetCoins.ToString(CultureInfo.InvariantCulture));
    internal static HostOption ClientFeatureFlags { get; } = new("client-feature-flags", "<list>",
        "Client feature flags turned on, comma-separated; !name turns one off", $"{ClientFeatureFlagNames.PeriodicSyncOfInventory}, {ClientFeatureFlagNames.SuperOverEncumbered}");
    internal static HostOption VoicePort { get; } = new("voice-port", "<n>", "UDP port of Host's voice server (voice audio); 0 turns voice chat off",
        Text(HostSettings.DefaultVoicePort));
    internal static HostOption VoiceAddress { get; } = new("voice-address", "<host>", "IPv4 address or name players send voice audio to",
        DefaultNote: "the public-origin host");
    internal static HostOption VoiceUrl { get; } = new("voice-url", "<url>", "Voice signalling URL handed to players",
        DefaultNote: "Host's own, ws://<public-origin host:port>/ares/v1/voice");
    internal static HostOption PartyMaxSize { get; } = new("party-max-size", "<n>", "Most players in one party, at most a raid's largest squad",
        DefaultNote: "a raid's largest squad");
    internal static HostOption PartyConfirmSeconds { get; } = new("party-confirm-seconds", "<n>",
        "Seconds party members have to confirm the ticket their leader started", Text(HostSettings.DefaultPartyConfirmSeconds));
    internal static HostOption OfflineAfterSeconds { get; } = new("offline-after-seconds", "<n>",
        "Seconds without a sign of a player's game until they are offline and leave their party", Text(HostSettings.DefaultOfflineAfterSeconds));
    internal static HostOption MaxBlockedPlayers { get; } = new("max-blocked-players", "<n>", "Most players one player can block",
        Text(HostSettings.DefaultMaxBlockedPlayers));
    internal static HostOption Registration { get; } = new("registration", "<mode>", "Self-registration mode: off, invite or open", "off");
    internal static HostOption AuthKeyFile { get; } = new("auth-key-file", "<f>", "Identity signing key, 32-4096 bytes", DefaultNote: "none; a new random key at each start");
    internal static HostOption ArchiveKeysFile { get; } = new("archive-keys-file", "<list>",
        "Game archive keys for ARES-Launcher, required: keys files, URLs or ipfs://<cid>, comma-separated, first usable wins", "archive-keys.txt");
    internal static HostOption ServerName { get; } = new("server-name", "<text>", "Shown in launcher server lists", HostSettings.DefaultServerName);
    internal static HostOption Motd { get; } = new("motd", "<text>", "Message of the day for launcher server lists", "");
    internal static HostOption GameBuildId { get; } = new("game-build", "<digits>", "Steam build id this server supports",
        GameBuild.SteamBuildId.ToString(CultureInfo.InvariantCulture));
    internal static HostOption RaidCapacity { get; } = new("raid-capacity", "<n>", "Most raids Host runs at once",
        HostSettings.DefaultRaidCapacity.ToString(CultureInfo.InvariantCulture));
    internal static HostOption Onboarding { get; } = new("onboarding", "<mode>", "Whether new accounts start with the onboarding raid: on or off", "on");
    internal static HostOption OnboardingRaids { get; } = new("onboarding-raids", "<n>",
        "Most onboarding raids at once, on top of --raid-capacity; they use the ports after those raids'", Text(HostSettings.DefaultOnboardingRaids));
    internal static HostOption LogFile { get; } = new("log-file", "<path>", "Append JSON events to a file while keeping the console interactive");
    internal static HostOption Console { get; } = new("console", "<mode>", "Console: auto, interactive, plain or json", "auto");
    private static HostOption ShareLog { get; } = new(HostCommands.ShareLog, "<file>", "Alone: copy a log without names, ids and addresses, to post it, and exit");
    internal static HostOption Help { get; } = new("help", "", "Show this help");
    internal static HostOption Version { get; } = new("version", "", "Show the ARES version and supported game build");

    /// <summary>The settings ares-host.conf holds, in help order.</summary>
    internal static IReadOnlyList<HostOption> Settings { get; } =
    [
        Port, Bind, PublicOrigin, AllowNetworkClients, MongoDbUri, MongoDbUriFile, MongoDbDatabase, RaidExecutable, SessionControlTokenFile,
        RaidPlayers, RaidFillSeconds, RaidStartAttempts, RaidPort, RaidControlPort, AdminPort, RaidMaps, MapConditions, RaidLighting, LootCullDistance, ExtractionSeconds, ExtractionReadySeconds, ExploitTrapResetSeconds, HatchOpenSeconds, OverweightSlowdownPercent, ShieldSkillSlowdownPercent, GearWearRate, RaidStartElapsedSeconds, GameDataDirectory, ContentDirectory, ChangesDirectory, PluginsDirectory, PluginsOff, StashUpgradeCoins, BonusStashUpgradeValue, EnvoyRotationStart, EnvoyRotationDays, SkillResetCoins, ClientFeatureFlags, VoicePort, VoiceAddress, VoiceUrl, PartyMaxSize, PartyConfirmSeconds, OfflineAfterSeconds, MaxBlockedPlayers, Registration, AuthKeyFile,
        ArchiveKeysFile, ServerName, Motd, GameBuildId, RaidCapacity, Onboarding, OnboardingRaids, LogFile, Console,
    ];

    /// <summary>Options that take no argument.</summary>
    internal static IReadOnlySet<string> Flags { get; } = new HashSet<string>([.. Settings.Append(Help).Append(Version).Where(option => option.IsFlag).Select(option => option.Key)]);

    private static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>Command-line help.</summary>
    internal static string Usage { get; } = $"""
        Usage: ARES-Host [options]

        ARES backend: synthetic identity, accounts, party and matchmaking. Unknown routes fail explicitly.

        {Config.HelpLine}

        Settings below override the file. File paths are relative to the configuration file;
        command-line paths are relative to the working directory. Restart Host to apply edits.

        {string.Join('\n', Settings.Select(option => option.HelpLine))}
        {ShareLog.HelpLine}
        {Help.HelpLine}
        {Version.HelpLine}
        """;
}
