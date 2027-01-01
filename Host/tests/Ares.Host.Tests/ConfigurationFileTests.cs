using System.Net;
using System.Text.Json;
using Ares.Common.CommandLine;
using Ares.Common.Game;
using Ares.Common.Game.Content;
using Ares.Common.Game.Plugins;
using Ares.Common.Testing;
using Ares.Host.Services;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend;
using Ares.Structs.Backend.Bootstrap;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Core;

namespace Ares.Host.Tests;

public sealed class ConfigurationFileTests : IDisposable
{
    private const string MongoConfiguration = "\nmongodb-uri = mongodb://127.0.0.1:27017/?directConnection=true\n";
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-host-config-" + Guid.NewGuid().ToString("N"));

    public ConfigurationFileTests()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(Path.Combine(_directory, "archive-keys.txt"), ArchiveKeysTests.DummyFile);
        ShippedContent.CopyTo(Path.Combine(_directory, "content"));
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Fact]
    public void MongoDB_connection_files_are_relative_and_cli_database_overrides_the_file()
    {
        File.WriteAllText(Path.Combine(_directory, "mongo-uri"), "mongodb://localhost:27017/?directConnection=true\n");
        File.WriteAllText(Path.Combine(_directory, HostConfigurationFile.DefaultName), "mongodb-uri = mongodb://198.51.100.2:27017\nmongodb-uri-file = mongo-uri\nmongodb-database = private_server\n");
        HostConfiguration configuration = Parse("--mongodb-database", "other_server");
        Assert.Equal("mongodb://localhost:27017/?directConnection=true", configuration.Settings.MongoDbUri);
        Assert.Equal("other_server", configuration.Settings.MongoDbDatabase);
    }

    [Fact]
    public void MongoDB_connection_comes_from_configuration_or_an_explicit_override()
    {
        File.WriteAllText(Path.Combine(_directory, HostConfigurationFile.DefaultName), "mongodb-uri = mongodb://database.internal:27018");
        Assert.Equal("mongodb://database.internal:27018", Parse().Settings.MongoDbUri);
        Assert.Equal("mongodb://another.internal:27019", Parse("--mongodb-uri", "mongodb://another.internal:27019").Settings.MongoDbUri);
        File.WriteAllText(Path.Combine(_directory, HostConfigurationFile.DefaultName), "");
        Assert.Contains("requires mongodb-uri or mongodb-uri-file", Assert.Throws<CommandLineException>(() => Parse()).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Invalid_MongoDB_uris_do_not_echo_credentials_in_errors()
    {
        File.WriteAllText(Path.Combine(_directory, "mongo-uri"), "not-mongodb://secret-user:secret-password@localhost");
        File.WriteAllText(Path.Combine(_directory, HostConfigurationFile.DefaultName), "mongodb-uri-file = mongo-uri\n");
        string message = Assert.Throws<CommandLineException>(() => Parse()).Message;
        Assert.DoesNotContain("secret", message, StringComparison.Ordinal);
        Assert.Contains("MongoDB", message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_copy_of_the_shipped_file_gives_the_existing_defaults()
    {
        string path = Path.Combine(_directory, HostConfigurationFile.DefaultName);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "ares-host.conf.dist"), path);
        HostConfiguration configuration = Parse();
        Assert.Equal(path, configuration.ConfigurationFile);
        Assert.Contains("# NETWORK", File.ReadAllText(path), StringComparison.Ordinal);
        Assert.Empty(configuration.MissingSettings);
        Assert.Equal("mongodb://127.0.0.1:27017/?directConnection=true", configuration.Settings.MongoDbUri);
        Assert.Equal(IPAddress.Loopback, configuration.Bind);
        Assert.Equal(18080, configuration.Port);
        Assert.False(configuration.AllowNetworkClients);
        Assert.Equal("http://127.0.0.1:18080", configuration.Settings.PublicOrigin);
        Assert.Equal(HostSettings.DefaultServerName, configuration.Settings.ServerName);
        Assert.Empty(configuration.Settings.Motd);
        Assert.Equal(GameBuild.SteamBuildId.ToString(System.Globalization.CultureInfo.InvariantCulture), configuration.Settings.GameBuild);
        Assert.Equal(HostSettings.DefaultRaidCapacity, configuration.Settings.RaidCapacity);
        Assert.Null(configuration.Raids);
        Assert.Null(configuration.Settings.IdentityKey);
        Assert.Null(configuration.LogFile);
        Assert.Equal("auto", configuration.ConsoleMode);
        Assert.Equal(ArchiveKeysTests.DummySha256, configuration.Settings.ArchiveKeys.Fingerprint());
        Assert.Equal(new Dictionary<string, bool> { [ClientFeatureFlagNames.PeriodicSyncOfInventory] = true, [ClientFeatureFlagNames.SuperOverEncumbered] = true },
            configuration.Settings.ClientFeatureFlags);
    }

    [Fact]
    public void Host_does_not_start_without_its_configuration_file_and_does_not_create_it()
    {
        Assert.Contains("ares-host.conf.dist", Assert.Throws<CommandLineException>(() => Parse()).Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(_directory, HostConfigurationFile.DefaultName)));
    }

    [Fact]
    public void An_unpacked_download_starts_raids_with_nothing_but_the_shipped_file_from_any_folder()
    {
        string host = Directory.CreateDirectory(Path.Combine(_directory, "ARES-Host")).FullName;
        string raid = Path.Combine(Directory.CreateDirectory(Path.Combine(_directory, "ARES-Raid")).FullName, OperatingSystem.IsWindows() ? "ARES-Raid.exe" : "ARES-Raid");
        File.WriteAllText(raid, "");
        File.Copy(Path.Combine(_directory, "archive-keys.txt"), Path.Combine(host, "archive-keys.txt"));
        Directory.Move(Path.Combine(_directory, "content"), Path.Combine(host, "content"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "ares-host.conf.dist"), Path.Combine(host, HostConfigurationFile.DefaultName));

        HostConfiguration configuration = HostConfiguration.Parse([], ArchiveKeysTests.DummySha256, _directory, host);
        Assert.Equal(Path.Combine(host, HostConfigurationFile.DefaultName), configuration.ConfigurationFile);
        Assert.Equal(Path.Combine(host, "gamedata"), configuration.GameDataDirectory);
        Assert.Equal(raid, configuration.Raids?.Executable);
        Assert.Equal(Path.Combine(host, "operator-token"), configuration.Raids?.TokenFile);
        Assert.Equal(configuration.Raids?.OperatorToken, HostConfiguration.Parse([], ArchiveKeysTests.DummySha256, _directory, host).Raids?.OperatorToken);

        string own = Path.Combine(_directory, "own-token");
        File.WriteAllText(own, new string('b', 64));
        Assert.Equal(new string('b', 64),
            HostConfiguration.Parse(["--session-control-token-file", own], ArchiveKeysTests.DummySha256, _directory, host).Raids?.OperatorToken);
    }

    [Fact]
    public void A_set_raid_executable_needs_no_token_file()
    {
        File.WriteAllText(Path.Combine(_directory, "my-raid"), "");
        Write("raid-executable = my-raid");
        HostConfiguration configuration = Parse();
        Assert.Equal(Path.Combine(_directory, "my-raid"), configuration.Raids?.Executable);
        Assert.Equal(Path.Combine(_directory, "operator-token"), configuration.Raids?.TokenFile);
    }

    [Fact]
    public void The_file_in_the_working_directory_comes_before_the_one_next_to_Host()
    {
        string host = Directory.CreateDirectory(Path.Combine(_directory, "ARES-Host")).FullName;
        File.WriteAllText(Path.Combine(host, HostConfigurationFile.DefaultName), "motd = next to Host" + MongoConfiguration);
        Write("motd = working directory");
        Assert.Equal("working directory", HostConfiguration.Parse([], ArchiveKeysTests.DummySha256, _directory, host).Settings.Motd);
    }

    [Fact]
    public void File_configures_all_settings_and_resolves_paths_from_its_own_directory()
    {
        File.WriteAllText(Path.Combine(_directory, "operator-token"), new string('a', 64));
        File.WriteAllText(Path.Combine(_directory, "ARES-Raid"), "");
        File.WriteAllBytes(Path.Combine(_directory, "identity-key"), new byte[32]);
        Directory.CreateDirectory(Path.Combine(_directory, "content"));
        Write("""
            # Full-line comment
            port = 19090
            bind = 0.0.0.0
            allow-network-clients = true
            public-origin = http://192.0.2.4:19090
            server-name = " My server "
            motd = "Dam #1 = ready"
            game-build = 12345
            raid-capacity = 2
            archive-keys-file = archive-keys.txt
            auth-key-file = identity-key
            raid-executable = ARES-Raid
            session-control-token-file = operator-token
            raid-players = 4
            raid-fill-seconds = 45
            raid-port = 7000
            raid-control-port = 17000
            raid-maps = TheDam, Spaceport
            map-conditions = NightRaid, HarvestSeason
            raid-lighting = Lighting.GreyMorning
            gear-wear-rate = 0.5
            game-data-dir = gamedata
            content-dir = content
            stash-upgrade-coins = 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 0
            bonus-stash-upgrade-value = 300000, 600000
            envoy-rotation-start = 2026-12-01T13:00Z
            envoy-rotation-days = 14
            skill-reset-coins = 0
            console = json
            log-file = logs/host.log
            """);

        HostConfiguration configuration = Parse("--config", Path.Combine(_directory, HostConfigurationFile.DefaultName));
        Assert.Equal(19090, configuration.Port);
        Assert.Equal(IPAddress.Any, configuration.Bind);
        Assert.True(configuration.AllowNetworkClients);
        Assert.Equal("http://192.0.2.4:19090", configuration.Settings.PublicOrigin);
        Assert.Equal(" My server ", configuration.Settings.ServerName);
        Assert.Equal("Dam #1 = ready", configuration.Settings.Motd);
        Assert.Equal("12345", configuration.Settings.GameBuild);
        Assert.Equal(2, configuration.Settings.RaidCapacity);
        Assert.Equal(["TheDam", "Spaceport"], configuration.Settings.RaidMaps);
        Assert.Equal(["NightRaid", "HarvestSeason"], configuration.Settings.MapConditions);
        Assert.Equal(new byte[32], configuration.Settings.IdentityKey);
        Assert.Equal(new RaidLaunch(Path.Combine(_directory, "ARES-Raid"), Path.Combine(_directory, "operator-token"), new string('a', 64), IPAddress.Any,
            "192.0.2.4", 7000, 17000, 4, 45, "Lighting.GreyMorning", RaidSettings.Default with { GearWearRate = 0.5 }, Path.Combine(_directory, "gamedata"), Path.Combine(_directory, "content")), configuration.Raids);
        Assert.Equal([1L, 2, 3, 4, 5, 6, 7, 8, 9, 10, 0], configuration.Settings.StashUpgrades.Coins);
        Assert.Equal([300000L, 600000], configuration.Settings.StashUpgrades.BonusValues);
        Assert.Equal(new EnvoyRotation(new DateTimeOffset(2026, 12, 1, 13, 0, 0, TimeSpan.Zero), TimeSpan.FromDays(14)), configuration.Settings.EnvoyRotation);
        Assert.Equal(0, configuration.Settings.SkillResetCoins);
        Assert.Equal("json", configuration.ConsoleMode);
        Assert.Equal(Path.Combine(_directory, "logs", "host.log"), configuration.LogFile);
    }

    [Fact]
    public void Existing_file_is_not_rewritten_and_cli_overrides_remain_relative_to_working_directory()
    {
        const string Content = "# Keep my comments\nport = 19090\nserver-name = Original\nlog-file = logs/original.log\n";
        Write(Content);
        HostConfiguration configuration = Parse("--port", "19091", "--server-name", "Override", "--log-file", "override.log");
        Assert.Equal(19091, configuration.Port);
        Assert.Equal("http://127.0.0.1:19091", configuration.Settings.PublicOrigin);
        Assert.Equal("Override", configuration.Settings.ServerName);
        Assert.Equal("override.log", configuration.LogFile);
        Assert.Equal(Content + MongoConfiguration, File.ReadAllText(configuration.ConfigurationFile!));
    }

    [Fact]
    public void Cli_flag_can_opt_into_network_clients()
    {
        Write("allow-network-clients = false\nbind = 0.0.0.0");
        Assert.Throws<CommandLineException>(() => Parse());
        Assert.True(Parse("--allow-network-clients").AllowNetworkClients);
    }

    [Fact]
    public void Explicit_missing_file_is_an_error_and_is_not_created()
    {
        string missing = Path.Combine(_directory, "missing.conf");
        Assert.Contains("Cannot load", Assert.Throws<CommandLineException>(() => Parse("--config", missing)).Message, StringComparison.Ordinal);
        Assert.False(File.Exists(missing));
        Assert.False(File.Exists(Path.Combine(_directory, HostConfigurationFile.DefaultName)));
    }

    [Theory]
    [InlineData("--help", typeof(HelpRequestedException))]
    [InlineData("--version", typeof(VersionRequestedException))]
    public void Informational_options_do_not_read_or_create_files(string option, Type exceptionType)
    {
        Assert.Throws(exceptionType, () => Parse("--config", "missing.conf", option));
        Assert.False(File.Exists(Path.Combine(_directory, HostConfigurationFile.DefaultName)));
    }

    [Theory]
    [InlineData("porrt = 18080", "unknown setting")]
    [InlineData("port = 18080\nport = 18081", ":2: repeated setting")]
    [InlineData("port 18080", ":1: expected key = value")]
    [InlineData("motd = \"oops", ":1: unclosed quoted value")]
    [InlineData("allow-network-clients = yes", "expects true or false")]
    [InlineData("port = abc", "expects an integer")]
    [InlineData("port = 65536", "1-65535")]
    [InlineData("bind = localhost", "must be an IP address")]
    [InlineData("bind = 0.0.0.0", "requires --allow-network-clients")]
    [InlineData("public-origin = http://192.0.2.4:18080", "requires --allow-network-clients")]
    [InlineData("public-origin = http://127.0.0.1:9999", "must be http://host")]
    [InlineData("raid-capacity = -1", "Invalid --raid-capacity")]
    [InlineData("game-build = abc", "Invalid --server-name/--motd/--game-build")]
    [InlineData("console = invalid", "must be auto")]
    [InlineData("session-control-token-file = operator-token", "raid-executable is not set")]
    [InlineData("raid-players = 0", "--raid-players must be at least 1")]
    [InlineData("raid-fill-seconds = 1801", "--raid-fill-seconds must be from 0 to 1800")]
    [InlineData("onboarding = true", "--onboarding must be on or off")]
    [InlineData("onboarding-raids = 0", "--onboarding-raids must be 1-1000")]
    [InlineData("raid-port = 65535", "--onboarding-raids")]
    [InlineData("raid-control-port = 18079", "must not include the Host --port")]
    [InlineData("raid-control-port = 19000\nadmin-port = 19001", "not in the --raid-control-port range")]
    [InlineData("raid-start-attempts = 0", "--raid-start-attempts must be 1-100")]
    [InlineData("loot-cull-distance = 0", "--loot-cull-distance must be at least 1")]
    [InlineData("extraction-ready-seconds = -1", "--extraction-seconds and --extraction-ready-seconds must be 0 or more")]
    [InlineData("hatch-open-seconds = 0", "--hatch-open-seconds must be at least 1")]
    [InlineData("overweight-slowdown-percent = 91", "--overweight-slowdown-percent must be from 0 to 90")]
    [InlineData("shield-skill-slowdown-percent = 101", "--shield-skill-slowdown-percent must be from 0 to 100")]
    [InlineData("gear-wear-rate = -1", "--gear-wear-rate must be from 0 to 100")]
    [InlineData("gear-wear-rate = 0,5", "expects a number such as 0.5")]
    [InlineData("raid-start-elapsed-seconds = 1801", "--raid-start-elapsed-seconds must be from 0 to 1800")]
    [InlineData("raid-control-port = 18079\nraid-capacity = 2", "must not include the Host --port")]
    [InlineData("raid-port = 65535\nraid-capacity = 2", "one port from 1 to 65535")]
    [InlineData("archive-keys-file =", "must not be empty")]
    [InlineData("stash-upgrade-coins = 1, 2, 3", "--stash-upgrade-coins expects 11 comma-separated coin prices")]
    [InlineData("stash-upgrade-coins = 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, -1", "--stash-upgrade-coins expects 11")]
    [InlineData("bonus-stash-upgrade-value = 1", "--bonus-stash-upgrade-value expects 2 comma-separated positive scrap values")]
    [InlineData("bonus-stash-upgrade-value = 1, 0", "--bonus-stash-upgrade-value expects 2")]
    [InlineData("envoy-rotation-start = Tuesday", "--envoy-rotation-start expects a UTC time")]
    [InlineData("envoy-rotation-days = 0", "--envoy-rotation-days must be 1 to 365")]
    [InlineData("skill-reset-coins = -1", "--skill-reset-coins must be 0-1000000")]
    [InlineData("skill-reset-coins = 1000001", "--skill-reset-coins must be 0-1000000")]
    [InlineData("client-feature-flags = Periodic", "--client-feature-flags expects flag names")]
    [InlineData("client-feature-flags = !", "--client-feature-flags expects flag names")]
    [InlineData("registration = enabled", "--registration must be off, invite or open")]
    [InlineData("config = another.conf", "unknown setting")]
    public void Bad_files_fail_explicitly(string content, string expected)
    {
        Write(content);
        Assert.Contains(expected, Assert.Throws<CommandLineException>(() => Parse()).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Client_feature_flags_turn_flags_on_and_off_or_keep_the_game_defaults()
    {
        Write("client-feature-flags = periodic_sync_of_inventory, !periodic_sync_of_manifest");
        Assert.Equal(new Dictionary<string, bool> { ["periodic_sync_of_inventory"] = true, ["periodic_sync_of_manifest"] = false },
            Parse().Settings.ClientFeatureFlags);
        Write("client-feature-flags =");
        Assert.Empty(Parse().Settings.ClientFeatureFlags);
    }

    [Theory]
    [InlineData("off", RegistrationMode.Off)]
    [InlineData("invite", RegistrationMode.Invite)]
    [InlineData("open", RegistrationMode.Open)]
    public void Registration_mode_accepts_off_invite_and_open(string value, RegistrationMode expected)
    {
        Write($"registration = {value}");
        Assert.Equal(expected, Parse().Settings.Registration);
    }

    [Fact]
    public void The_content_folder_is_the_content_and_its_stash_sets_the_upgrade_prices()
    {
        // A stash of the first two shipped tiers: one upgrade.
        StashContent defaults = ShippedContent.Value.Stash;
        long contentSlot = ((ItemSlotArray)defaults.Tiers[0].SlotConfig!).SlotAssetId;
        File.WriteAllText(Path.Combine(_directory, "content", AresContent.StashFile), JsonSerializer.Serialize(new
        {
            stashSlot = defaults.SlotAssetId,
            firstContainer = defaults.FirstContainerAssetId,
            bonusStashSlot = defaults.BonusSlotAssetId,
            firstBonusContainer = defaults.FirstBonusContainerAssetId,
            definitions = (ItemDescription[])
            [
                .. defaults.Definitions.Where(definition => definition.GameAssetId == defaults.SlotAssetId || definition.GameAssetId == contentSlot
                    || definition.GameAssetId == defaults.BonusSlotAssetId),
                defaults.Tiers[0], defaults.Tiers[1] with { Upgrade = null }, .. defaults.BonusTiers,
            ],
        }, BackendJson.Options));

        Write("content-dir = content");
        HostConfiguration configuration = Parse();
        Assert.Equal(Path.Combine(_directory, "content"), configuration.Content.Directory);
        Assert.Equal(2, configuration.Content.Stash.Tiers.Count);
        Assert.Equal([5000L], configuration.Settings.StashUpgrades.Coins);
        Write("content-dir = content\nstash-upgrade-coins = 7");
        Assert.Equal([7L], Parse().Settings.StashUpgrades.Coins);
        Write("content-dir = content\nstash-upgrade-coins = 1, 2");
        Assert.Contains("--stash-upgrade-coins expects 1 comma-separated", Assert.Throws<CommandLineException>(() => Parse()).Message, StringComparison.Ordinal);
        Write("content-dir = missing");
        Assert.Contains("does not exist", Assert.Throws<AresContentException>(() => Parse()).Message, StringComparison.Ordinal);
        File.Delete(Path.Combine(_directory, "content", AresContent.TraderOffersFile));
        Write("content-dir = content");
        Assert.Contains($"has no {AresContent.TraderOffersFile}", Assert.Throws<AresContentException>(() => Parse()).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Raids_get_the_content_with_the_operators_changes_merged_into_a_folder_of_its_own()
    {
        File.WriteAllText(Path.Combine(_directory, "operator-token"), new string('a', 64));
        File.WriteAllText(Path.Combine(_directory, "ARES-Raid"), "");
        string changes = Path.Combine(_directory, "my-changes");
        string file = Path.Combine(changes, AresContent.PlayerDamageFile);
        Write("raid-executable = ARES-Raid\nsession-control-token-file = operator-token");
        Directory.CreateDirectory(changes);

        Assert.Equal(Path.Combine(_directory, "content"), Parse().Raids!.ContentDirectory);

        File.WriteAllText(file, """{"healthFloor": 5}""");
        HostConfiguration configuration = Parse();
        string merged = Path.Combine(_directory, "ares-host.run", "content");
        Assert.Equal(merged, configuration.Raids!.ContentDirectory);
        Assert.Equal(5, AresContent.Load(merged).PlayerDamage.HealthFloor);
        Assert.Equal(1, ShippedContent.Value.PlayerDamage.HealthFloor);
        Assert.Equal([file], Directory.GetFiles(changes));

        File.Delete(file);
        Assert.Equal(Path.Combine(_directory, "content"), Parse().Raids!.ContentDirectory);
        Assert.False(Directory.Exists(merged));
    }

    [Fact]
    public void Plugins_come_between_the_content_and_the_operators_changes()
    {
        Plugin("one", """{"healthFloor": 2}""");
        Plugin("two", """{"healthFloor": 3}""");
        Write("");
        Assert.Equal(3, Parse().Content.PlayerDamage.HealthFloor);

        Write("plugins-off = two");
        HostConfiguration configuration = Parse();
        Assert.Equal(2, configuration.Content.PlayerDamage.HealthFloor);
        Assert.Equal(["two"], configuration.Plugins.Off);

        Directory.CreateDirectory(Path.Combine(_directory, "my-changes"));
        File.WriteAllText(Path.Combine(_directory, "my-changes", AresContent.PlayerDamageFile), """{"healthFloor": 5}""");
        Assert.Equal(5, Parse().Content.PlayerDamage.HealthFloor);
        return;

        void Plugin(string id, string playerDamage)
        {
            string folder = Path.Combine(_directory, "plugins", id);
            Directory.CreateDirectory(Path.Combine(folder, "content"));
            File.WriteAllText(Path.Combine(folder, PluginManifest.FileName), $$"""{"id": "{{id}}", "name": "Plugin {{id}}", "version": "1"}""");
            File.WriteAllText(Path.Combine(folder, "content", AresContent.PlayerDamageFile), playerDamage);
        }
    }

    [Theory]
    [InlineData("my-changes-dir")]
    [InlineData("plugins-dir")]
    public void A_folder_of_the_operators_that_somebody_named_must_be_there(string setting)
    {
        Write($"{setting} = mistyped");
        string message = Assert.Throws<AresContentException>(() => Parse()).Message;
        Assert.Contains(setting, message, StringComparison.Ordinal);
        Assert.Contains("mistyped", message, StringComparison.Ordinal);
        Write($"{setting} =");
        Assert.Equal(Path.Combine(_directory, "content"), Parse().Content.Directory);
    }

    [Fact]
    public void Settings_left_out_of_the_file_are_reported_unless_given_on_the_command_line()
    {
        File.WriteAllText(Path.Combine(_directory, HostConfigurationFile.DefaultName),
            string.Join('\n', File.ReadLines(Path.Combine(AppContext.BaseDirectory, "ares-host.conf.dist"))
                .Where(line => !line.StartsWith("stash-upgrade-coins", StringComparison.Ordinal) && !line.StartsWith("motd", StringComparison.Ordinal))));

        Assert.Equal(["motd", "stash-upgrade-coins"], Parse().MissingSettings);
        Assert.Equal(["stash-upgrade-coins"], Parse("--motd", "hello").MissingSettings);
    }

    [Fact]
    public void The_shipped_file_holds_exactly_the_settings_with_their_defaults()
    {
        Dictionary<string, string> shipped = File.ReadLines(Path.Combine(AppContext.BaseDirectory, "ares-host.conf.dist"))
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .Select(line => line.Split('=', 2, StringSplitOptions.TrimEntries))
            .ToDictionary(parts => parts[0], parts => parts[1].Trim('"'), StringComparer.Ordinal);

        Assert.Equal(HostOptions.Settings.Select(option => option.Key).Order(StringComparer.Ordinal), shipped.Keys.Order(StringComparer.Ordinal));
        foreach (HostOption option in HostOptions.Settings.Where(option => option.Default is not null && option != HostOptions.GameBuildId))
        {
            Assert.Equal(option.Default, shipped[option.Key]);
        }
    }

    [Theory]
    [InlineData("", true, 1)]
    [InlineData("onboarding = on\nonboarding-raids = 4", true, 4)]
    [InlineData("onboarding = off", false, 1)]
    public void New_accounts_start_with_the_onboarding_raid_unless_it_is_off_also_with_a_file_from_before_the_setting(string content, bool on, int raids)
    {
        Write(content);
        HostSettings settings = Parse().Settings;
        Assert.Equal((on, raids), (settings.Onboarding, settings.OnboardingRaids));
    }

    [Fact]
    public void The_voice_port_is_none_of_the_raids_ports()
    {
        File.WriteAllText(Path.Combine(_directory, "operator-token"), new string('a', 64));
        File.WriteAllText(Path.Combine(_directory, "ARES-Raid"), "");

        // One raid and one onboarding raid take the raid port and the one after it.
        Write("raid-executable = ARES-Raid\nsession-control-token-file = operator-token\nraid-port = 18079\nvoice-port = 18081");
        Assert.Equal(18081, Parse().Settings.VoicePort);
        Write("raid-executable = ARES-Raid\nsession-control-token-file = operator-token\nraid-port = 18080\nvoice-port = 18081");
        Assert.Contains("--voice-port must not be in the --raid-port range", Assert.Throws<CommandLineException>(() => Parse()).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Usage_lists_every_option()
    {
        foreach (HostOption option in HostOptions.Settings.Append(HostOptions.Config).Append(HostOptions.Help).Append(HostOptions.Version))
        {
            Assert.Contains(option.HelpLine, HostConfiguration.Usage, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Backslashes_and_environment_placeholders_are_literal()
    {
        Write("""
            motd = "C:\servers\new ${ARES_HOST} %USERNAME% #1"
            """);
        Assert.Equal(@"C:\servers\new ${ARES_HOST} %USERNAME% #1", Parse().Settings.Motd);
    }

    [Fact]
    public void Relative_config_selection_and_file_paths_use_the_selected_directory()
    {
        string folder = Path.Combine(_directory, "other");
        Directory.CreateDirectory(folder);
        File.Copy(Path.Combine(_directory, "archive-keys.txt"), Path.Combine(folder, "archive-keys.txt"));
        ShippedContent.CopyTo(Path.Combine(folder, "content"));
        File.WriteAllText(Path.Combine(folder, "custom.conf"), "log-file = host.log" + MongoConfiguration);
        HostConfiguration configuration = Parse("--config", "other/custom.conf");
        Assert.Equal(Path.Combine(folder, "host.log"), configuration.LogFile);
        Assert.False(File.Exists(Path.Combine(_directory, HostConfigurationFile.DefaultName)));
    }

    [Fact]
    public void Validation_uses_effective_values_after_overrides_but_still_rejects_unknown_keys()
    {
        Write("port = broken\nallow-network-clients = broken");
        Assert.Equal(18081, Parse("--port", "18081", "--allow-network-clients").Port);
        Write("port = broken\nporrt = 18080");
        Assert.Contains("unknown setting", Assert.Throws<CommandLineException>(() => Parse("--port", "18081")).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Raid_port_ranges_reject_values_that_would_overflow_int32()
    {
        Write("raid-capacity = 2\nraid-port = 2147483647");
        Assert.Contains("1 to 65535", Assert.Throws<CommandLineException>(() => Parse()).Message, StringComparison.Ordinal);
        Write("raid-capacity = 2\nraid-control-port = 2147483647");
        Assert.Contains("1 to 65535", Assert.Throws<CommandLineException>(() => Parse()).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_plugin_with_code_runs_from_a_copy_with_the_operators_settings()
    {
        string folder = Path.Combine(_directory, "plugins", "coded");
        string changes = Path.Combine(_directory, "my-changes", "plugins");
        Directory.CreateDirectory(folder);
        Directory.CreateDirectory(changes);
        File.WriteAllText(Path.Combine(folder, "Coded.dll"), "");
        File.WriteAllText(Path.Combine(folder, PluginManifest.FileName), """{"id": "coded", "name": "Coded", "version": "1", "hooks": 1, "host": "Coded.dll"}""");
        File.WriteAllText(Path.Combine(folder, InstalledPlugin.SettingsFile), """{"speed": 1}""");
        File.WriteAllText(Path.Combine(changes, "coded.json"), """{"speed": 2}""");
        File.WriteAllText(Path.Combine(_directory, "operator-token"), new string('a', 64));
        File.WriteAllText(Path.Combine(_directory, "ARES-Raid"), "");
        const string Raids = "raid-executable = ARES-Raid\nsession-control-token-file = operator-token\n";
        Write(Raids);

        HostConfiguration configuration = Parse();
        Assert.Null(configuration.Raids!.PluginsDirectory);

        string copy = Path.Combine(_directory, "ares-host.run", "plugins", "coded");
        Assert.Equal(copy, Assert.Single(configuration.Plugins.On).Directory);
        Assert.Equal("""{"speed":2}""", File.ReadAllText(Path.Combine(copy, InstalledPlugin.SettingsFile)));
        Assert.Equal(Path.Combine(_directory, "content"), configuration.Content.Directory);

        File.WriteAllText(Path.Combine(folder, PluginManifest.FileName), """{"id": "coded", "name": "Coded", "version": "1", "hooks": 1, "raid": "Coded.dll"}""");
        Assert.Equal(Path.GetDirectoryName(copy), Parse().Raids!.PluginsDirectory);

        Write(Raids + "plugins-off = coded");
        Assert.Empty(Parse().Plugins.On);
        Assert.False(Directory.Exists(copy));
    }

    [Fact]
    public void A_plugin_with_source_code_is_compiled_in_its_copy()
    {
        string folder = Path.Combine(_directory, "plugins", "source");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "Source.cs"), "class Source : Ares.Host.Services.Plugins.HostPlugin;");
        string manifest = Path.Combine(folder, PluginManifest.FileName);
        File.WriteAllText(manifest, """{"id": "source", "name": "Source", "version": "1", "hooks": 1, "host": "Source.cs"}""");
        Write("");

        InstalledPlugin plugin = Assert.Single(Parse().Plugins.On);

        Assert.Equal("AresHostPlugin.dll", plugin.Manifest.Host);
        Assert.True(File.Exists(Path.Combine(plugin.Directory, "AresHostPlugin.dll")));
        Assert.Equal(["Source.cs", PluginManifest.FileName], Directory.GetFiles(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal));

        // The half for raids needs an ARES-Raid.
        File.WriteAllText(manifest, """{"id": "source", "name": "Source", "version": "1", "hooks": 1, "raid": "Source.cs"}""");
        File.WriteAllText(Path.Combine(_directory, "operator-token"), new string('a', 64));
        File.WriteAllText(Path.Combine(_directory, "ARES-Raid"), "");
        Write("raid-executable = ARES-Raid\nsession-control-token-file = operator-token\n");
        Assert.Contains("needs the DLLs of ARES-Raid", Assert.Throws<PluginException>(() => Parse()).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_second_Host_with_the_same_configuration_file_is_refused_when_they_would_share_a_run_folder()
    {
        Write("");
        using (HostConfiguration.Parse([], ArchiveKeysTests.DummySha256, _directory).RunFolder)
        {
            Parse();
            Assert.False(Directory.Exists(Path.Combine(_directory, "ares-host.run")));
        }

        Directory.CreateDirectory(Path.Combine(_directory, "my-changes"));
        File.WriteAllText(Path.Combine(_directory, "my-changes", AresContent.PlayerDamageFile), """{"healthFloor": 5}""");
        using (HostConfiguration.Parse([], ArchiveKeysTests.DummySha256, _directory).RunFolder)
        {
            Assert.Contains("another Host", Assert.Throws<AresContentException>(() => Parse()).Message, StringComparison.Ordinal);
        }

        Assert.Equal(5, Parse().Content.PlayerDamage.HealthFloor);
    }

    // Lets go of the run folder, as a Host does when it stops.
    private HostConfiguration Parse(params string[] args)
    {
        HostConfiguration configuration = HostConfiguration.Parse(args, ArchiveKeysTests.DummySha256, _directory);
        configuration.RunFolder?.Dispose();
        return configuration;
    }

    private void Write(string text) => File.WriteAllText(Path.Combine(_directory, HostConfigurationFile.DefaultName), text + MongoConfiguration);
}
